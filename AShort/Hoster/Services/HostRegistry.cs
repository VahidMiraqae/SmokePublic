using System;
using System.Collections.Generic;
using System.IO;
using AShort.Hoster.Models;
using Newtonsoft.Json;

namespace AShort.Hoster.Services
{
    public class HostRegistry : IHostRegistry
    {
        private static string Directory_ => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AShort", "Hoster");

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
