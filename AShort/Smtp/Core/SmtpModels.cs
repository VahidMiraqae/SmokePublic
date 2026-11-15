namespace AShort.Smtp.Core;

/// <summary>
/// All the options the user can set for an SMTP test. Everything that is not
/// passed falls back to a sensible default so the web UI can send a partial form.
/// </summary>
public class SmtpTestRequest
{
    /// <summary>SMTP host name or IP.</summary>
    public string Host { get; set; } = "";

    public int Port { get; set; } = 587;

    /// <summary>"none", "starttls" or "tls" (implicit TLS on connect).</summary>
    public string Security { get; set; } = "starttls";

    /// <summary>"1.3", "1.2" or "any" — the lowest TLS version offered.</summary>
    public string MinTls { get; set; } = "1.2";

    public bool Authenticate { get; set; }

    public string Username { get; set; } = "";

    public string Password { get; set; } = "";

    /// <summary>When false, stop after connect/TLS/auth/EHLO without sending mail.</summary>
    public bool Send { get; set; } = true;

    public string From { get; set; } = "";

    public string To { get; set; } = "";

    public string Subject { get; set; } = "AShort SMTP test";

    public string Body { get; set; } = "";

    public bool HtmlBody { get; set; }

    public int TimeoutSeconds { get; set; } = 20;

    /// <summary>When false, TLS still happens but certificate problems are reported, not fatal.</summary>
    public bool ValidateCertificate { get; set; } = true;
}

public class SmtpTestResult
{
    public bool Success { get; set; }

    /// <summary>"sent" (full message delivered), "connected" (probe only) or "failed".</summary>
    public string Status { get; set; } = "failed";

    /// <summary>One-line human summary of what happened.</summary>
    public string Summary { get; set; } = "";

    /// <summary>Plain-language hint about the most likely cause when the test failed.</summary>
    public string? Diagnosis { get; set; }

    public long DurationMs { get; set; }

    public SmtpServerInfo? Server { get; set; }

    /// <summary>Every step of the conversation, in order, with codes and timings.</summary>
    public List<SmtpStep> Steps { get; set; } = new();
}

public class SmtpStep
{
    public string Name { get; set; } = "";

    public bool Ok { get; set; }

    /// <summary>SMTP numeric reply code for this step, when the server sent one.</summary>
    public int? Code { get; set; }

    /// <summary>Raw server reply or exception text — the material to diagnose from.</summary>
    public string Detail { get; set; } = "";

    public long DurationMs { get; set; }
}

public class SmtpServerInfo
{
    public string Host { get; set; } = "";

    public int Port { get; set; }

    public string? ResolvedIp { get; set; }

    /// <summary>The 220 greeting line(s) from the server.</summary>
    public string? Greeting { get; set; }

    /// <summary>EHLO capabilities, e.g. "8BITMIME", "STARTTLS", "AUTH=PLAIN LOGIN".</summary>
    public List<string> Esmtp { get; set; } = new();

    public SmtpTlsInfo? Tls { get; set; }
}

public class SmtpTlsInfo
{
    /// <summary>Negotiated protocol, e.g. "TLS 1.2".</summary>
    public string Protocol { get; set; } = "";

    /// <summary>Negotiated cipher, e.g. "AES_256_SHA384".</summary>
    public string Cipher { get; set; } = "";

    public SmtpCertificateInfo? Certificate { get; set; }
}

public class SmtpCertificateInfo
{
    public string Subject { get; set; } = "";

    public string Issuer { get; set; } = "";

    /// <summary>ISO 8601 UTC.</summary>
    public string NotBefore { get; set; } = "";

    /// <summary>ISO 8601 UTC.</summary>
    public string NotAfter { get; set; } = "";

    public string Thumbprint { get; set; } = "";

    /// <summary>DNS names and IPs from the SAN extension.</summary>
    public List<string> San { get; set; } = new();

    public bool ValidAtTestTime { get; set; }

    /// <summary>"OK" or the chain-validation error text.</summary>
    public string ChainStatus { get; set; } = "";
}
