using System;
using System.IO;
using AShort.Git.Models;
using Newtonsoft.Json;

namespace AShort.Git.Services;

/// <summary>Loads/saves GitSettings under %AppData%\AShort\Git\settings.json.</summary>
public class GitSettingsStore
{
    private static string Directory_ => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AShort", "Git");

    private static string FilePath => Path.Combine(Directory_, "settings.json");

    private readonly object _lock = new object();

    public GitSettings Load()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<GitSettings>(File.ReadAllText(FilePath)) ?? new GitSettings();
            }
            catch
            {
            }

            return new GitSettings();
        }
    }

    public void Save(GitSettings settings)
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
}
