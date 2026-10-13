using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyHoster.Models;
using Newtonsoft.Json;

namespace MyHoster.Services
{
    /// <summary>File-backed <see cref="IPortMetadataStore"/> at <c>%APPDATA%\MyHoster\ports.json</c>.</summary>
    public class PortMetadataStore : IPortMetadataStore
    {
        private static string Directory_ => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyHoster");

        private static string FilePath => Path.Combine(Directory_, "ports.json");

        private readonly object _lock = new object();

        public IReadOnlyList<PortMetadata> GetAll()
        {
            lock (_lock) return LoadUnlocked();
        }

        public PortMetadata? Get(int port)
        {
            lock (_lock) return LoadUnlocked().FirstOrDefault(m => m.Port == port);
        }

        public void Upsert(PortMetadata metadata)
        {
            lock (_lock)
            {
                var list = LoadUnlocked();
                list.RemoveAll(m => m.Port == metadata.Port);
                list.Add(metadata);
                SaveUnlocked(list);
            }
        }

        public void Remove(int port)
        {
            lock (_lock)
            {
                var list = LoadUnlocked();
                if (list.RemoveAll(m => m.Port == port) > 0)
                    SaveUnlocked(list);
            }
        }

        private static List<PortMetadata> LoadUnlocked()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<List<PortMetadata>>(File.ReadAllText(FilePath)) ?? new List<PortMetadata>();
            }
            catch
            {
                // Ignore a corrupt file and start clean.
            }

            return new List<PortMetadata>();
        }

        private static void SaveUnlocked(List<PortMetadata> list)
        {
            System.IO.Directory.CreateDirectory(Directory_);
            File.WriteAllText(FilePath, JsonConvert.SerializeObject(list, Formatting.Indented));
        }
    }
}
