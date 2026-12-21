using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Smoke.Handover.Models;

namespace Smoke.Handover.Services
{
    /// <summary>JSON persistence for the Handover section, mirroring the Hoster stores (settings.json + hosts.json).</summary>
    public class HandoverStore
    {
        private static string Directory_ => Path.Combine(
            Smoke.Data.DataWorkspaces.RoamingRoot, "Handover");

        private static string SettingsPath => Path.Combine(Directory_, "settings.json");
        private static string HostsPath => Path.Combine(Directory_, "hosts.json");

        public HandoverSettings LoadSettings() =>
            Smoke.Data.JsonFile.LoadOrDefault(SettingsPath, s => JsonConvert.DeserializeObject<HandoverSettings>(s) ?? new HandoverSettings(), () => new HandoverSettings());

        public void SaveSettings(HandoverSettings settings)
        {
            Directory.CreateDirectory(Directory_);
            File.WriteAllText(SettingsPath, JsonConvert.SerializeObject(settings, Formatting.Indented));
        }

        public List<HandoverHost> LoadHosts() =>
            Smoke.Data.JsonFile.LoadOrDefault(HostsPath, s => JsonConvert.DeserializeObject<List<HandoverHost>>(s) ?? new List<HandoverHost>(), () => new List<HandoverHost>());

        public void SaveHosts(List<HandoverHost> hosts)
        {
            Directory.CreateDirectory(Directory_);
            File.WriteAllText(HostsPath, JsonConvert.SerializeObject(hosts, Formatting.Indented));
        }
    }
}