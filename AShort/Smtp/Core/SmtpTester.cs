using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AShort.Services;

namespace AShort.Smtp.Core;

/// <summary>
/// Runs a real SMTP conversation over a raw socket, capturing every step —
/// DNS, connect, greeting, TLS, EHLO, AUTH, MAIL/RCPT/DATA — with the exact
/// server replies and per-step timings, so the web UI can show what exactly
/// worked and what failed.
/// </summary>
public static class SmtpTester
{
    public static Task<SmtpTestResult> RunAsync(SmtpTestRequest request, CancellationToken cancellationToken = default)
        => new Session(request, cancellationToken).RunAsync();
}

internal sealed class Session
{
    private const string EhloName = "localhost";

    private readonly SmtpTestRequest _request;
    private readonly CancellationToken _ct;
    private readonly CancellationTokenSource _cts;

    private readonly SmtpTestResult _result = new();
    private readonly SmtpServerInfo _server = new();
    private readonly List<SmtpStep> _steps = new();
    private readonly Stopwatch _overall = Stopwatch.StartNew();

    private TcpClient? _tcp;
    private Stream? _stream;
    private StreamReader? _reader;
    private SslStream? _ssl;
    private IPAddress[] _addresses = Array.Empty<IPAddress>();

    public Session(SmtpTestRequest request, CancellationToken cancellationToken)
    {
        _request = request;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(request.TimeoutSeconds, 1, 120)));
        _ct = _cts.Token;

        _server.Host = request.Host;
        _server.Port = request.Port;
        _result.Server = _server;
    }

    public async Task<SmtpTestResult> RunAsync()
    {
        try
        {
            if (!await StepAsync("Resolve host", ResolveAsync)) return Fail();
            if (!await StepAsync("Connect", ConnectAsync)) return Fail();
            if (_request.Security == "tls")
            {
                // Implicit TLS: handshake first, then the server greets inside the tunnel.
                if (!await StepAsync(TlsStepName, StartTlsAsync)) return Fail();
                if (!await StepAsync("Greeting", GreetingAsync)) return Fail();
            }
            else
            {
                if (!await StepAsync("Greeting", GreetingAsync)) return Fail();
                if (!await StepAsync(TlsStepName, StartTlsAsync)) return Fail();
            }
            if (!await StepAsync(EhloName, EhloAsync)) return Fail();

            if (_request.Authenticate)
            {
                if (!await StepAsync("AUTH", AuthAsync)) return Fail();
            }

            if (_request.Send)
            {
                if (!await StepAsync("MAIL FROM", MailFromAsync)) return Fail();
                if (!await StepAsync("RCPT TO", RcptToAsync)) return Fail();
                if (!await StepAsync("DATA", DataAsync)) return Fail();
            }

            await StepAsync("QUIT", QuitAsync);

            _result.Success = true;
            _result.Status = _request.Send ? "sent" : "connected";
            _result.Summary = _request.Send
                ? $"Message sent to {_request.To} via {_request.Host}:{_request.Port} ({TlsLabel()})."
                : $"Connected to {_request.Host}:{_request.Port} ({TlsLabel()})"
                  + (_request.Authenticate ? $", authenticated as {_request.Username}" : "") + ".";
        }
        catch (Exception ex)
        {
            // A step should have caught its own exception; this is the safety net.
            var step = _steps[^1];
            if (step.Ok)
            {
                step.Ok = false;
                step.Detail = ServiceCli.Flatten(ex);
            }
            else if (string.IsNullOrEmpty(step.Detail))
            {
                step.Detail = ServiceCli.Flatten(ex);
            }
            Fail();
        }
        finally
        {
            _result.DurationMs = _overall.ElapsedMilliseconds;
            _result.Steps = _steps;
            _reader?.Dispose();
            _ssl?.Dispose();
            _tcp?.Dispose();
        }

        return _result;
    }

    // ------------------------------------------------------------------
    // Steps
    // ------------------------------------------------------------------

    private async Task<string> ResolveAsync()
    {
        var addresses = await Dns.GetHostAddressesAsync(_request.Host, _ct);
        if (addresses.Length == 0)
        {
            throw new SmtpStepException($"No IP address found for '{_request.Host}'.");
        }

        _addresses = addresses;
        _server.ResolvedIp = addresses[0].ToString();
        return $"{_request.Host} → {addresses[0]}";
    }

    private async Task<string> ConnectAsync()
    {
        // Try every resolved address (e.g. "localhost" -> ::1 then 127.0.0.1), like a real client.
        var errors = new List<string>();
        foreach (var address in _addresses)
        {
            var tcp = new TcpClient(address.AddressFamily);
            try
            {
                await tcp.ConnectAsync(address, _request.Port, _ct);
            }
            catch (SocketException ex)
            {
                tcp.Dispose();
                errors.Add($"{address}: {ex.Message}");
                continue;
            }

            _tcp = tcp;
            _tcp.NoDelay = true;
            _stream = _tcp.GetStream();
            _reader = new StreamReader(_stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
            _server.ResolvedIp = address.ToString();
            return $"Connected to {address}:{_request.Port}"
                   + (errors.Count > 0 ? $" (after failing: {string.Join("; ", errors)})" : "");
        }

        throw new SmtpStepException(string.Join(" | ", errors));
    }

    private async Task<string> GreetingAsync()
    {
        var (code, raw) = await ReadResponseAsync();
        _server.Greeting = raw;
        if (code != 220 && code != 200)
        {
            throw new SmtpStepException($"Unexpected greeting: {FirstLine(raw)}");
        }

        return raw;
    }

    private string TlsStepName =>
        _request.Security == "tls" ? "TLS (implicit)" :
        _request.Security == "starttls" ? "STARTTLS" : "TLS";

    private async Task<string> StartTlsAsync()
    {
        if (_request.Security == "none")
        {
            throw new StepSkippedException();
        }

        if (_request.Security == "starttls")
        {
            await SendAsync("STARTTLS");
            var (code, raw) = await ReadResponseAsync();
            if (code != 220)
            {
                throw new SmtpStepException($"Server refused STARTTLS: {FirstLine(raw)}");
            }
        }

        var validate = _request.ValidateCertificate;
        _ssl = new SslStream(_stream, true);
        var options = new SslClientAuthenticationOptions
        {
            TargetHost = _request.Host,
            EnabledSslProtocols = TlsProtocolsFor(_request.MinTls),
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            RemoteCertificateValidationCallback = (_, _, _, errors) => !validate || errors == SslPolicyErrors.None,
        };
        try
        {
            await _ssl.AuthenticateAsClientAsync(options, _ct);
        }
        catch (AuthenticationException ex)
        {
            // Keep the certificate details even when the handshake failed — they
            // are exactly what the user needs to diagnose a broken TLS setup.
            DescribeTls();
            throw new SmtpStepException($"TLS handshake failed: {ex.Message}");
        }

        DescribeTls();

        // From here on everything must go through the encrypted stream.
        _stream = _ssl;
        _reader = new StreamReader(_ssl, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);

        var tls = _server.Tls!;
        return $"{tls.Protocol} / {tls.Cipher}"
               + (tls.Certificate is { } c ? $", certificate '{FirstLine(c.Subject)}'" : "");
    }

    private void DescribeTls()
    {
        var tls = new SmtpTlsInfo
        {
            Protocol = ProtocolName(_ssl!.SslProtocol),
            Cipher = _ssl.NegotiatedCipherSuite.ToString()
        };
        _server.Tls = tls;

        // RemoteCertificate is the immutable X509Certificate in .NET 10; wrap the
        // DER in X509Certificate2 to reach the detail APIs (validity, SAN, chain).
        if (_ssl.RemoteCertificate is { } remote)
        {
            var cert = new X509Certificate2(remote.Export(X509ContentType.Cert));
            var now = DateTime.UtcNow;
            var info = new SmtpCertificateInfo
            {
                Subject = cert.Subject,
                Issuer = cert.Issuer,
                NotBefore = cert.NotBefore.ToUniversalTime().ToString("o"),
                NotAfter = cert.NotAfter.ToUniversalTime().ToString("o"),
                Thumbprint = cert.Thumbprint,
                ValidAtTestTime = cert.NotBefore <= now && cert.NotAfter >= now
            };

            foreach (var ext in cert.Extensions)
            {
                if (ext.Oid?.Value != "2.5.29.17") continue;
                try
                {
                    var seq = new System.Formats.Asn1.AsnReader(ext.RawData, System.Formats.Asn1.AsnEncodingRules.DER).ReadSequence();
                    while (seq.HasData)
                    {
                        var tag = seq.PeekTag();
                        if (tag.TagClass == System.Formats.Asn1.TagClass.ContextSpecific && tag.TagValue == 2)
                            info.San.Add(seq.ReadCharacterString(System.Formats.Asn1.UniversalTagNumber.IA5String, tag));
                        else if (tag.TagClass == System.Formats.Asn1.TagClass.ContextSpecific && tag.TagValue == 7)
                            info.San.Add(new IPAddress(seq.ReadOctetString(tag)).ToString());
                        else
                            seq.ReadEncodedValue();
                    }
                }
                catch (Exception) { }
            }

            try
            {
                using var chain = new X509Chain();
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                var ok = chain.Build(cert);
                info.ChainStatus = ok
                    ? "OK"
                    : string.Join("; ", chain.ChainStatus.Select(s => s.StatusInformation));
            }
            catch (Exception ex)
            {
                info.ChainStatus = $"Chain check failed: {ex.Message}";
            }

            tls.Certificate = info;
        }
    }

    private async Task<string> EhloAsync()
    {
        await SendAsync($"EHLO {EhloName}");
        var (code, raw) = await ReadResponseAsync();
        if (code != 250)
        {
            // Some very old/broken servers refuse EHLO; HELO is the fallback.
            await SendAsync($"HELO {EhloName}");
            var (code2, raw2) = await ReadResponseAsync();
            if (code2 != 250)
            {
                throw new SmtpStepException($"EHLO refused ({FirstLine(raw)}), HELO refused ({FirstLine(raw2)})");
            }

            _steps[^1].Name = "HELO";
            return raw2;
        }

        // First line is the server name; the rest are capabilities.
        var lines = raw.Split('\n');
        for (var i = 1; i < lines.Length; i++)
        {
            var cap = lines[i].Trim();
            // Strip the reply code prefix ("250-" or "250 ").
            if (cap.Length >= 4 && char.IsDigit(cap[0]) && char.IsDigit(cap[1]) && char.IsDigit(cap[2]))
            {
                cap = cap[4..].Trim();
            }

            if (cap.Length > 0)
            {
                _server.Esmtp.Add(cap.ToUpperInvariant());
            }
        }

        return raw;
    }

    private async Task<string> AuthAsync()
    {
        if (string.IsNullOrWhiteSpace(_request.Username))
        {
            throw new SmtpStepException("Authentication is enabled but no username was given.");
        }

        // Servers advertise either "AUTH PLAIN LOGIN" or the legacy "AUTH=PLAIN LOGIN"; accept both.
        var authCaps = _server.Esmtp.Where(c => c.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase)
                                                && (c.Length == 4 || c[4] == ' ' || c[4] == '=')).ToList();
        var mechanisms = authCaps
            .SelectMany(c => c.Length > 5 ? c[5..].Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>())
            .ToArray();

        if (mechanisms.Contains("PLAIN", StringComparer.OrdinalIgnoreCase))
        {
            var token = Convert.ToBase64String(
                Encoding.UTF8.GetBytes($"\0{_request.Username}\0{_request.Password}"));
            await SendAsync($"AUTH PLAIN {token}");
            var (code, raw) = await ReadResponseAsync();
            if (code == 235) return raw;
            throw new SmtpStepException(raw, code);
        }

        if (mechanisms.Contains("LOGIN", StringComparer.OrdinalIgnoreCase))
        {
            await SendAsync("AUTH LOGIN");
            var (c1, r1) = await ReadResponseAsync();
            if (c1 != 334) throw new SmtpStepException(r1, c1);

            await SendAsync(Convert.ToBase64String(Encoding.UTF8.GetBytes(_request.Username)));
            var (c2, r2) = await ReadResponseAsync();
            if (c2 != 334) throw new SmtpStepException(r2, c2);

            await SendAsync(Convert.ToBase64String(Encoding.UTF8.GetBytes(_request.Password)));
            var (c3, r3) = await ReadResponseAsync();
            if (c3 == 235) return r3;
            throw new SmtpStepException(r3, c3);
        }

        throw new SmtpStepException(
            authCaps.Count == 0
                ? "Server does not advertise AUTH — it does not accept (or not allow) logins."
                : $"Server only advertises: {string.Join(", ", mechanisms)}");
    }

    private async Task<string> MailFromAsync()
    {
        if (string.IsNullOrWhiteSpace(_request.From))
        {
            throw new SmtpStepException("No sender address (From) was given.");
        }

        await SendAsync($"MAIL FROM:<{_request.From}>");
        var (code, raw) = await ReadResponseAsync();
        if (code == 250 || code == 251) return raw;
        throw new SmtpStepException(raw, code);
    }

    private async Task<string> RcptToAsync()
    {
        if (string.IsNullOrWhiteSpace(_request.To))
        {
            throw new SmtpStepException("No recipient address (To) was given.");
        }

        await SendAsync($"RCPT TO:<{_request.To}>");
        var (code, raw) = await ReadResponseAsync();
        if (code == 250 || code == 251 || code == 252) return raw;
        throw new SmtpStepException(raw, code);
    }

    private async Task<string> DataAsync()
    {
        await SendAsync("DATA");
        var (code, raw) = await ReadResponseAsync();
        if (code != 354)
        {
            throw new SmtpStepException(raw, code);
        }

        await SendRawAsync(BuildMessage());
        var (done, doneRaw) = await ReadResponseAsync();
        if (done == 250 || done == 251) return doneRaw;
        throw new SmtpStepException(doneRaw, done);
    }

    private async Task<string> QuitAsync()
    {
        // QUIT failing never fails the test — the mail is already done.
        await SendAsync("QUIT");
        try
        {
            var (code, raw) = await ReadResponseAsync();
            return raw;
        }
        catch (Exception)
        {
            return "Server closed the connection.";
        }
    }

    // ------------------------------------------------------------------
    // Protocol plumbing
    // ------------------------------------------------------------------

    /// <summary>
    /// Runs one step: times it, records it in <see cref="_steps"/>, and returns
    /// false (recording the failure) when it does not succeed.
    /// </summary>
    private async Task<bool> StepAsync(string name, Func<Task<string>> action)
    {
        var sw = Stopwatch.StartNew();
        var step = new SmtpStep { Name = name };
        _steps.Add(step);
        try
        {
            step.Detail = await action();
            step.Ok = true;
        }
        catch (StepSkippedException)
        {
            _steps.Remove(step);
            return true;
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            step.Detail = $"Timed out after {_request.TimeoutSeconds} s.";
        }
        catch (SmtpStepException ex)
        {
            step.Code = ex.Code;
            step.Detail = ex.Message;
        }
        catch (Exception ex)
        {
            step.Detail = ServiceCli.Flatten(ex);
        }

        step.DurationMs = sw.ElapsedMilliseconds;
        return step.Ok;
    }

    /// <summary>
    /// Reads one (possibly multi-line) SMTP reply: "250-continues" until the
    /// final "250 done" line.
    /// </summary>
    private async Task<(int Code, string Raw)> ReadResponseAsync()
    {
        var sb = new StringBuilder();
        string? line;
        while ((line = await _reader!.ReadLineAsync(_ct)) is not null)
        {
            sb.AppendLine(line);
            if (line.Length >= 3 && char.IsDigit(line[0]) && char.IsDigit(line[1]) && char.IsDigit(line[2]))
            {
                if (line.Length < 4 || line[3] == ' ')
                {
                    return (int.Parse(line[..3]), sb.ToString().TrimEnd('\r', '\n'));
                }
            }
        }

        throw new SmtpStepException(sb.Length > 0
            ? $"Server closed the connection. Last reply: {FirstLine(sb.ToString().TrimEnd('\r', '\n'))}"
            : "Server closed the connection without replying.");
    }

    private async Task SendAsync(string command)
    {
        await SendRawAsync(command + "\r\n");
    }

    private async Task SendRawAsync(string data)
    {
        var bytes = Encoding.UTF8.GetBytes(data);
        await _stream!.WriteAsync(bytes, _ct);
        await _stream.FlushAsync(_ct);
    }

    /// <summary>
    /// The test message: proper headers (RFC 1123 Date, encoded Subject,
    /// Message-ID), CRLF line endings and dot-stuffed body per RFC 5321.
    /// </summary>
    private string BuildMessage()
    {
        var body = (_request.Body ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
        var subject = string.IsNullOrWhiteSpace(_request.Subject) ? "AShort SMTP test" : _request.Subject!;
        var sb = new StringBuilder();
        sb.AppendLine("Date: " + DateTime.UtcNow.ToString("R"));
        sb.AppendLine("From: " + _request.From);
        sb.AppendLine("To: " + _request.To);
        sb.AppendLine("Subject: =?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(subject)) + "?=");
        sb.AppendLine("Message-ID: <" + Guid.NewGuid().ToString("N") + "@ashort.local>");
        sb.AppendLine("MIME-Version: 1.0");
        sb.AppendLine("Content-Type: " + (_request.HtmlBody ? "text/html" : "text/plain") + "; charset=utf-8");
        sb.AppendLine();
        foreach (var line in body.Split('\r', '\n'))
        {
            sb.AppendLine(line.StartsWith('.') ? "." + line : line);
        }

        sb.AppendLine(".");
        return sb.ToString().Replace("\r\n", "\r\n"); // no-op: keep CRLF on every platform
    }

    // ------------------------------------------------------------------
    // Failure handling
    // ------------------------------------------------------------------

    private SmtpTestResult Fail()
    {
        _result.Success = false;
        _result.Status = "failed";

        var failed = _steps.LastOrDefault(s => !s.Ok);
        _result.Summary = failed is null
            ? $"Test of {_request.Host}:{_request.Port} failed."
            : $"Test failed at '{failed.Name}' after {_overall.ElapsedMilliseconds:N0} ms.";

        if (failed is not null)
        {
            _result.Diagnosis = Diagnose(failed);
        }

        return _result;
    }

    /// <summary>Maps the failed step to a plain-language cause.</summary>
    private string Diagnose(SmtpStep step)
    {
        var code = step.Code;

        if (step.Name == "Resolve host")
        {
            return "DNS failure — the host name does not resolve. Check the spelling, or try an IP address to rule out DNS out.";
        }

        if (step.Name == "Connect")
        {
            if (step.Detail.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            {
                return "The connection timed out — a firewall is probably dropping the connection, or the host is unreachable from here.";
            }

            if (step.Detail.Contains("refused", StringComparison.OrdinalIgnoreCase))
            {
                return "Connection refused — nothing is listening on that port. Check the port (25/465/587) and that the mail service is running.";
            }

            return "Could not open a TCP connection — check host, port, and network reachability.";
        }

        switch (code)
        {
            case 421:
                return "The server closed the session (421) — usually temporary overload or a policy block of your IP.";
            case 450:
            case 451:
                return "Temporary server problem (4xx) — retry later; if it persists, contact the mail provider.";
            case 452:
                return "The server is out of resources (452) — retry later.";
            case 501:
                return "Syntax error (501) — check that the addresses are in the expected format.";
            case 502:
            case 504:
                return "The server does not implement that command (502/504) — unusual; check the server configuration.";
            case 530:
                return "The server requires authentication before sending (530) — enable Authentication in the form.";
            case 535:
                return "Authentication failed (535) — wrong username or password, locked account, or the provider blocks logins from this IP/app.";
            case 550 when step.Name == "MAIL FROM":
                return "The sender address was rejected (550) — often SPF/DKIM policy, a banned domain, or a disabled mailbox.";
            case 550 when step.Name == "RCPT TO":
                return "The recipient address was rejected (550) — check the address or ask the provider what it expects.";
            case 550:
                return "Rejected by the server (550) — see the raw reply above for the server's reason.";
            case 552:
                return "The message exceeds the server's size limit (552).";
            case 553:
                return "Address syntax not accepted (553) — check the From/To formatting.";
            case 554:
                return "The transaction was rejected (554) — usually relay restrictions or a content filter: the server will not let this account send to this recipient from here.";
        }

        if (step.Name.StartsWith("TLS") || step.Name == "STARTTLS")
        {
            if (!string.IsNullOrEmpty(step.Detail)
                && (step.Detail.Contains("certificate", StringComparison.OrdinalIgnoreCase)
                    || step.Detail.Contains("handshake", StringComparison.OrdinalIgnoreCase)))
            {
                return "TLS problem — look at the certificate details below (expired? wrong host name? missing root?). You can retry with 'Validate certificate' off to see how far the rest of the test gets.";
            }
        }

        if (step.Detail.Contains("timed out", StringComparison.OrdinalIgnoreCase))
        {
            return "The server stopped responding — it may be filtering connections that do not behave as it expects.";
        }

        if (step.Detail.Contains("closed the connection", StringComparison.OrdinalIgnoreCase))
        {
            return "The server dropped the connection at this point — often an IP block or an expected-protocol mismatch.";
        }

        return "See the raw reply of the failed step for the server's own explanation.";
    }

    private static SslProtocols TlsProtocolsFor(string minTls) => minTls switch
    {
        "1.3" => SslProtocols.Tls13,
        "1.2" => SslProtocols.Tls12 | SslProtocols.Tls13,
        _ => SslProtocols.Tls | SslProtocols.Tls11 | SslProtocols.Tls12 | SslProtocols.Tls13,
    };

    private static string ProtocolName(SslProtocols p) => p switch
    {
        SslProtocols.Tls13 => "TLS 1.3",
        SslProtocols.Tls12 => "TLS 1.2",
        SslProtocols.Tls11 => "TLS 1.1",
        SslProtocols.Tls => "TLS 1.0",
        _ => p.ToString(),
    };

    private string TlsLabel()
    {
        var proto = _server.Tls?.Protocol;
        if (proto is null) return _request.Security == "none" ? "no TLS" : "TLS unavailable";
        return _request.Security == "starttls" ? $"STARTTLS / {proto}" : $"{proto}";
    }

    private static string FirstLine(string? s)
    {
        s ??= "";
        var i = s.IndexOf('\n');
        return i < 0 ? s.Trim() : s[..i].Trim();
    }

    /// <summary>Step failure carrying the SMTP reply code, when one was received.</summary>
    private sealed class SmtpStepException : Exception
    {
        public int? Code { get; }

        public SmtpStepException(string message, int? code = null) : base(message)
        {
            Code = code;
        }
    }

    /// <summary>Internal: the step does not apply to this test configuration.</summary>
    private sealed class StepSkippedException : Exception;
}
