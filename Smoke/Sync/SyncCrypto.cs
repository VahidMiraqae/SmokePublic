using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Smoke.Sync;

/// <summary>
/// Encrypts the data Smoke keeps in the GitHub repository. The key comes from a passphrase (PBKDF2) and is never stored in the
/// repository. The repository keeps only a record with the salt and a check value, so a PC can tell whether its passphrase is right.
/// The passphrase itself is kept on this PC only, protected by Windows (DPAPI), so it is never synced.
/// </summary>
public static class SyncCrypto
{
    public enum Mode { Off, Locked, Unlocked }

    /// <summary>The file in the repository root that holds the salt and the check value.</summary>
    public const string RecordFile = "crypto.json";

    private const string Marker = "smokeEncrypted";
    private const string CheckText = "smoke-check";
    private const int Iterations = 600_000;
    private static readonly object Lock = new();
    private static byte[]? _key;
    // The record that failed to open with the stored passphrase. Not retried until the record or the passphrase changes.
    private static string? _failedRecord;

    /// <summary>Off: the repository has no record, data is plain. Locked: encrypted, but this PC has no working passphrase. Unlocked: data is encrypted.</summary>
    public static Mode Current { get; private set; } = Mode.Off;

    /// <summary>False until this PC has read the repository's encryption record at least once.</summary>
    public static bool Known { get { lock (Lock) return _known; } }
    private static bool _known;

    /// <summary>True when this PC has seen the record before and GitHub no longer has it. Sync stays locked until the user resets.</summary>
    public static bool RecordMissing { get; private set; }

    /// <summary>What to tell the user while sync is locked.</summary>
    public static string LockedMessage => RecordMissing
        ? "The encryption record is missing on GitHub. If you recreated the repository, reset encryption in Backup."
        : "Enter your passphrase in Backup to unlock sync.";

    /// <summary>The folder on this PC that holds the passphrase and the seen markers. Tests point it at a temporary folder.</summary>
    public static string StateFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Smoke");

    private sealed record Envelope(
        [property: JsonPropertyName(Marker)] int Version,
        [property: JsonPropertyName("nonce")] string Nonce,
        [property: JsonPropertyName("tag")] string Tag,
        [property: JsonPropertyName("data")] string Data);

    private sealed record Record(
        [property: JsonPropertyName("salt")] string Salt,
        [property: JsonPropertyName("check")] Envelope Check);

    /// <summary>The file on this PC that holds the passphrase, protected for this Windows user. It is not inside any workspace, so it is not synced.</summary>
    private static string PassphraseFile => Path.Combine(StateFolder, "sync-passphrase.bin");

    /// <summary>Sets the mode for a repository from its record (null when GitHub has none). Keeps the key if it still opens the record.</summary>
    public static void Use(string repoKey, string? recordJson)
    {
        lock (Lock)
        {
            _known = true;
            if (recordJson is null)
            {
                _key = null;
                // A record this PC has seen is gone: stay locked rather than write plain data over the encrypted copy.
                RecordMissing = WasSeen(repoKey);
                Current = RecordMissing ? Mode.Locked : Mode.Off;
                return;
            }
            RecordMissing = false;
            MarkSeen(repoKey);
            if (_key is not null && Opens(_key, recordJson))
            {
                Current = Mode.Unlocked;
                return;
            }
            _key = null;
            Current = Mode.Locked;
            if (recordJson == _failedRecord) return;
            var stored = ReadStoredPassphrase();
            if (stored is not null && TryDerive(stored, recordJson, out var key))
            {
                _key = key;
                _failedRecord = null;
                Current = Mode.Unlocked;
            }
            else _failedRecord = recordJson;
        }
    }

    /// <summary>Forgets the mode read from GitHub (account changed or disconnected). The next read sets it again.</summary>
    public static void Unknown()
    {
        lock (Lock)
        {
            _known = false;
            _key = null;
            _failedRecord = null;
            RecordMissing = false;
            Current = Mode.Off;
        }
    }

    /// <summary>Clears the record marker for a repository after the user resets encryption on this PC. Only for a record that GitHub no longer has.</summary>
    public static void Forget(string repoKey)
    {
        lock (Lock)
        {
            if (File.Exists(SeenFile))
                File.WriteAllLines(SeenFile, File.ReadAllLines(SeenFile).Where(l => l != repoKey));
            _key = null;
            _failedRecord = null;
            RecordMissing = false;
            Current = Mode.Off;
        }
    }

    /// <summary>True when this PC has seen the repository's encryption record before. One line per repository.</summary>
    public static bool WasSeen(string repoKey) =>
        File.Exists(SeenFile) && File.ReadAllLines(SeenFile).Contains(repoKey);

    private static string SeenFile => Path.Combine(StateFolder, "sync-encryption-seen.txt");

    private static void MarkSeen(string repoKey)
    {
        if (WasSeen(repoKey)) return;
        Directory.CreateDirectory(StateFolder);
        File.AppendAllText(SeenFile, repoKey + Environment.NewLine);
    }

    /// <summary>Creates the record for a repository that has none, using this passphrase. The data is encrypted from then on.</summary>
    public static string CreateRecord(string passphrase)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Derive(passphrase, salt);
        var record = new Record(Convert.ToBase64String(salt), SealWith(key, CheckText));
        lock (Lock)
        {
            _key = key;
            _failedRecord = null;
            Current = Mode.Unlocked;
        }
        Remember(passphrase);
        return JsonSerializer.Serialize(record);
    }

    /// <summary>Checks the passphrase against the repository's record. On success this PC keeps it for later runs.</summary>
    public static bool Unlock(string passphrase, string recordJson)
    {
        if (!TryDerive(passphrase, recordJson, out var key)) return false;
        lock (Lock)
        {
            _key = key;
            _failedRecord = null;
            Current = Mode.Unlocked;
        }
        Remember(passphrase);
        return true;
    }

    /// <summary>True when the text is an encrypted envelope rather than plain data.</summary>
    public static bool IsSealed(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(Marker, out _);
        }
        catch (JsonException) { return false; }
    }

    /// <summary>The text to store in the repository. Plain while encryption is off; refused while locked, so plain data is never written then.</summary>
    public static string Wrap(string text)
    {
        lock (Lock)
        {
            if (Current == Mode.Off) return text;
            if (_key is null) throw new InvalidOperationException(LockedMessage);
            return JsonSerializer.Serialize(SealWith(_key, text));
        }
    }

    /// <summary>The plain text of a stored file. Plain files are returned as they are.</summary>
    public static string Open(string stored)
    {
        if (!IsSealed(stored)) return stored;
        byte[]? key;
        lock (Lock) key = _key;
        if (key is null) throw new InvalidOperationException(LockedMessage);
        try
        {
            return OpenWith(key, JsonSerializer.Deserialize<Envelope>(stored)!);
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("The passphrase does not open the synced data on GitHub.");
        }
    }

    private static Envelope SealWith(byte[] key, string text)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var data = Encoding.UTF8.GetBytes(text);
        var cipher = new byte[data.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, data, cipher, tag);
        return new Envelope(1, Convert.ToBase64String(nonce), Convert.ToBase64String(tag), Convert.ToBase64String(cipher));
    }

    private static string OpenWith(byte[] key, Envelope envelope)
    {
        var cipher = Convert.FromBase64String(envelope.Data);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(Convert.FromBase64String(envelope.Nonce), cipher, Convert.FromBase64String(envelope.Tag), plain);
        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] Derive(string passphrase, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, Iterations, HashAlgorithmName.SHA256, 32);

    private static bool TryDerive(string passphrase, string recordJson, out byte[] key)
    {
        key = Array.Empty<byte>();
        var record = ParseRecord(recordJson);
        if (record is null) return false;
        key = Derive(passphrase, Convert.FromBase64String(record.Salt));
        return Opens(key, recordJson);
    }

    private static bool Opens(byte[] key, string recordJson)
    {
        var record = ParseRecord(recordJson);
        if (record is null) return false;
        try
        {
            return OpenWith(key, record.Check) == CheckText;
        }
        catch (CryptographicException) { return false; }
    }

    private static Record? ParseRecord(string recordJson)
    {
        try { return JsonSerializer.Deserialize<Record>(recordJson); }
        catch (JsonException) { return null; }
    }

    private static void Remember(string passphrase)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PassphraseFile)!);
        var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(passphrase), null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(PassphraseFile, protectedBytes);
    }

    private static string? ReadStoredPassphrase()
    {
        if (!File.Exists(PassphraseFile)) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(PassphraseFile), null, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException) { return null; }
    }
}
