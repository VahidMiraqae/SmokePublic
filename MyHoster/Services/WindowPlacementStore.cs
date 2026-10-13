using System;
using System.IO;
using MyHoster.Models;
using Newtonsoft.Json;

namespace MyHoster.Services
{
    /// <summary>Persists placement to <c>%APPDATA%\MyHoster\window.json</c>. <see cref="Load"/> never throws.</summary>
    public class WindowPlacementStore : IWindowPlacementStore
    {
        private static string Directory_ => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyHoster");

        private static string FilePath => Path.Combine(Directory_, "window.json");

        public WindowPlacement? Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<WindowPlacement>(File.ReadAllText(FilePath));
            }
            catch
            {
                // Ignore a corrupt file and fall back to defaults.
            }

            return null;
        }

        public void Save(WindowPlacement placement)
        {
            System.IO.Directory.CreateDirectory(Directory_);
            File.WriteAllText(FilePath, JsonConvert.SerializeObject(placement, Formatting.Indented));
        }
    }
}
