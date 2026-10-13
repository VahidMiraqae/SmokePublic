using System;
using System.Collections.Generic;
using System.IO;
using MyHoster.Models;
using Newtonsoft.Json;

namespace MyHoster.Services
{
    /// <summary>File-backed <see cref="IHostRegistry"/> at <c>%APPDATA%\MyHoster\hosts.json</c>.</summary>
    public class HostRegistry : IHostRegistry
    {
        private static string Directory_ => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyHoster");

        private static string FilePath => Path.Combine(Directory_, "hosts.json");

        private readonly object _lock = new object();

        public IReadOnlyList<HostRecord> GetAll()
        {
            lock (_lock) return LoadUnlocked();
        }

        public void Upsert(HostRecord record)
        {
            lock (_lock)
            {
                var list = LoadUnlocked();
                list.RemoveAll(r => r.Port == record.Port);
                list.Add(record);
                SaveUnlocked(list);
            }
        }

        public void Remove(int port)
        {
            lock (_lock)
            {
                var list = LoadUnlocked();
                if (list.RemoveAll(r => r.Port == port) > 0)
                    SaveUnlocked(list);
            }
        }

        private static List<HostRecord> LoadUnlocked()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<List<HostRecord>>(File.ReadAllText(FilePath)) ?? new List<HostRecord>();
            }
            catch
            {
                // Ignore a corrupt registry and start clean.
            }

            return new List<HostRecord>();
        }

        private static void SaveUnlocked(List<HostRecord> list)
        {
            System.IO.Directory.CreateDirectory(Directory_);
            File.WriteAllText(FilePath, JsonConvert.SerializeObject(list, Formatting.Indented));
        }
    }
}
