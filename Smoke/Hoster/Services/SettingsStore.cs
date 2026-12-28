using System;
using System.IO;
using Smoke.Hoster.Models;
using Newtonsoft.Json;

namespace Smoke.Hoster.Services
{
    public class SettingsStore : ISettingsStore
    {
        private static string Directory_ => Path.Combine(
            Smoke.Data.DataWorkspaces.RoamingRoot, "Hoster");

        private static string FilePath => Path.Combine(Directory_, "settings.json");

        public AppSettings Load() =>
            Smoke.Data.JsonFile.LoadOrDefault(FilePath, s => JsonConvert.DeserializeObject<AppSettings>(s), () => new AppSettings());

        public void Save(AppSettings settings)
        {
            Smoke.Data.JsonFile.WriteAtomic(FilePath, JsonConvert.SerializeObject(settings, Formatting.Indented));
        }
    }
}
