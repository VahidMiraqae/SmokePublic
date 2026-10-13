using System;
using System.IO;
using MyHoster.Models;
using Newtonsoft.Json;

namespace MyHoster.Services
{
    /// <summary>Persists settings to <c>%APPDATA%\MyHoster\settings.json</c>. <see cref="Load"/> never throws.</summary>
    public class SettingsStore : ISettingsStore
    {
        private static string Directory_ => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyHoster");

        private static string FilePath => Path.Combine(Directory_, "settings.json");

        public AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
            catch
            {
                // Fall back to defaults on any read/parse error.
            }

            return new AppSettings();
        }

        public void Save(AppSettings settings)
        {
            System.IO.Directory.CreateDirectory(Directory_);
            File.WriteAllText(FilePath, JsonConvert.SerializeObject(settings, Formatting.Indented));
        }
    }
}
