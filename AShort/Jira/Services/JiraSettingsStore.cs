using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using AShort.Jira.Models;
using Newtonsoft.Json;

namespace AShort.Jira.Services;

/// <summary>
/// Loads/saves JiraSettings under %AppData%\AShort\Jira\settings.json. Password is protected
/// with DPAPI (CurrentUser), so it is unreadable to other users and never written in plaintext.
/// </summary>
public class JiraSettingsStore
{
    private static string Directory_ => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AShort", "Jira");

    private static string FilePath => Path.Combine(Directory_, "settings.json");

    private readonly object _lock = new object();

    public JiraSettings Load()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<JiraSettings>(File.ReadAllText(FilePath)) ?? new JiraSettings();
            }
            catch
            {
            }

            return new JiraSettings();
        }
    }

    public void Save(JiraSettings settings)
    {
        lock (_lock)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Directory_);
                // Write-then-move so a crash mid-write cannot leave a truncated settings file.
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(settings, Formatting.Indented));
                File.Move(tmp, FilePath, overwrite: true);
            }
            catch
            {
                // Best effort; the manager keeps its in-memory copy authoritative for the session.
            }
        }
    }

    public static string? Encrypt(string? plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return null;
        try
        {
            var bytes = ProtectedData.Protect(
                Encoding.UTF8.GetBytes(plaintext), null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(bytes);
        }
        catch
        {
            return null;
        }
    }

    public static string? Decrypt(string? encrypted)
    {
        if (string.IsNullOrEmpty(encrypted)) return null;
        try
        {
            var bytes = ProtectedData.Unprotect(
                Convert.FromBase64String(encrypted), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return null;
        }
    }
}
