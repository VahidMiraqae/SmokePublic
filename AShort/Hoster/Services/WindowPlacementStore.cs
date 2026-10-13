using System;
using System.IO;
using AShort.Hoster.Models;
using Newtonsoft.Json;

namespace AShort.Hoster.Services
{
    public class WindowPlacementStore : IWindowPlacementStore
    {
        private static string Directory_ => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AShort", "Hoster");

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
