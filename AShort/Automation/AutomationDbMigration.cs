using System.IO;
using AShort.Services;

namespace AShort.Automation;

/// <summary>
/// Resolves the automation database path inside the AShort process and copies the
/// database left behind by the old AutomationService on first run. Best effort: never throws.
/// </summary>
public static class AutomationDbMigration
{
    private const string LegacyDbPath = @"C:\ProgramData\AShort\AutomationService\automation.db";

    /// <summary>User-writable data folder for automation (database and logs). Not AppContext.BaseDirectory: a single-file publish extracts there.</summary>
    public static string GetDataDir()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AShort", "Automation");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string GetDbPath() => Path.Combine(GetDataDir(), "automation.db");

    public static void CopyLegacyDbIfNeeded(string newDbPath)
    {
        try
        {
            if (File.Exists(newDbPath) || !File.Exists(LegacyDbPath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(newDbPath)!);
            File.Copy(LegacyDbPath, newDbPath, overwrite: false);
        }
        catch (Exception ex)
        {
            try { ErrorLog.Write("AutomationDbMigration", ex); } catch { }
        }
    }
}
