using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Smoke.Machine;

/// <summary>One column of a report section: the key its rows use and the label the page and the report show.</summary>
public sealed record InventoryColumn(string Key, string Label);

/// <summary>
/// One section of the system report. Rows are dictionaries keyed by the column keys, so a section is its columns
/// plus its rows and nothing downstream has to know its shape. A section that could not be read keeps its columns
/// and carries the error instead of rows, so one dead provider cannot take the report down with it.
/// </summary>
public sealed record InventorySection(
    string Id,
    string Label,
    IReadOnlyList<InventoryColumn> Columns,
    IReadOnlyList<Dictionary<string, string>> Rows,
    long TookMs,
    string? Error);

/// <summary>
/// What this PC reports about itself: the hardware, its drivers, services and startup items, and the software
/// installed on it. The System info page shows it and the system_info MCP tool hands the same snapshot to an AI.
/// </summary>
public sealed record Inventory(DateTime GeneratedAt, bool Cached, IReadOnlyList<InventorySection> Sections)
{
    public InventorySection? Find(string id) =>
        Sections.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Reads the machine. WMI answers the hardware, its drivers and its services; the registry answers the installed
/// software and the machine id; .NET answers what Smoke itself runs on. Every section is read on its own, so a
/// namespace that does not exist or a key that needs rights leaves the rest of the report intact.
/// </summary>
public static partial class SystemInventory
{
    private const string Cimv2 = @"root\cimv2";

    // The device tree is the slow part of the report, so one snapshot is kept and every reader (the page, the MCP
    // tool) is handed the same one instead of each starting its own walk over the device manager.
    private static readonly long CacheLifetimeMs = (long)TimeSpan.FromMinutes(10).TotalMilliseconds;
    private static readonly object Gate = new();
    private static Inventory? _cache;
    private static long _cachedAt;
    private static bool _building;

    public static Inventory Get(bool refresh = false)
    {
        // The age is measured with TickCount64, not with a wall clock: a clock that steps backwards (an NTP
        // resync) would otherwise keep a stale snapshot looking fresh forever.
        if (!refresh && _cache is { } cached && Environment.TickCount64 - _cachedAt < CacheLifetimeMs)
            return cached with { Cached = true };

        lock (Gate)
        {
            // The walk over the device tree takes seconds and is the only slow thing here. A caller that arrives
            // while one is running is handed the snapshot that is there instead of starting a second walk.
            if (_building && _cache is { } waiting) return waiting with { Cached = true };
            _building = true;
        }

        try
        {
            var built = Build();
            lock (Gate)
            {
                _cache = built;
                _cachedAt = Environment.TickCount64;
            }
            return built;
        }
        finally
        {
            lock (Gate) _building = false;
        }
    }

    private static Inventory Build()
    {
        var sections = new List<InventorySection>
        {
            Collect("overview", "Overview",
                [new("key", "Key"), new("value", "Value")],
                Overview),

            Collect("processors", "Processors",
                [new("name", "Name"), new("device", "Device"), new("manufacturer", "Manufacturer"), new("cores", "Cores"),
                 new("logical", "Logical processors"), new("maxClock", "Max clock (MHz)"), new("currentClock", "Current clock (MHz)"),
                 new("socket", "Socket"), new("l1", "L1 cache (KB)"), new("l2", "L2 cache (KB)"), new("l3", "L3 cache (KB)"),
                 new("architecture", "Architecture"), new("dataWidth", "Data width"), new("revision", "Revision"), new("status", "Status")],
                () => Query("SELECT * FROM Win32_Processor",
                        "Name", "DeviceID", "Manufacturer", "NumberOfCores", "NumberOfLogicalProcessors", "MaxClockSpeed",
                        "CurrentClockSpeed", "SocketDesignation", "L1CacheSize", "L2CacheSize", "L3CacheSize",
                        "Architecture", "DataWidth", "Revision", "Status")
                    .Select(r => Row(
                        ("name", r.Text("Name")), ("device", r.Text("DeviceID")), ("manufacturer", r.Text("Manufacturer")),
                        ("cores", r.Text("NumberOfCores")), ("logical", r.Text("NumberOfLogicalProcessors")),
                        ("maxClock", r.Text("MaxClockSpeed")), ("currentClock", r.Text("CurrentClockSpeed")),
                        ("socket", r.Text("SocketDesignation")), ("l1", r.Text("L1CacheSize")), ("l2", r.Text("L2CacheSize")),
                        ("l3", r.Text("L3CacheSize")), ("architecture", Architecture(r.Text("Architecture"))), ("dataWidth", r.Text("DataWidth")),
                        ("revision", r.Text("Revision")), ("status", r.Text("Status"))))
                    .ToList()),

            Collect("memory", "Memory modules",
                [new("slot", "Slot"), new("bank", "Bank"), new("capacity", "Capacity"), new("speed", "Speed (MHz)"),
                 new("configuredSpeed", "Configured speed (MHz)"), new("manufacturer", "Manufacturer"),
                 new("partNumber", "Part number"), new("serialNumber", "Serial number"), new("status", "Status")],
                () => Query("SELECT * FROM Win32_PhysicalMemory",
                        "DeviceLocator", "BankLabel", "Capacity", "Speed", "ConfiguredClockSpeed", "Manufacturer",
                        "PartNumber", "SerialNumber", "Status")
                    .Select(r => Row(
                        ("slot", r.Text("DeviceLocator")), ("bank", r.Text("BankLabel")), ("capacity", Size(r["Capacity"])),
                        ("speed", r.Text("Speed")), ("configuredSpeed", r.Text("ConfiguredClockSpeed")),
                        ("manufacturer", r.Text("Manufacturer")), ("partNumber", r.Text("PartNumber")),
                        ("serialNumber", r.Text("SerialNumber")), ("status", r.Text("Status"))))
                    .ToList()),

            Collect("graphics", "Graphics",
                [new("name", "Name"), new("device", "Device"), new("vram", "VRAM (WMI reports 32-bit)"),
                 new("driverVersion", "Driver version"), new("driverDate", "Driver date"), new("inf", "INF file"),
                 new("videoProcessor", "Video processor"), new("resolution", "Resolution"), new("refresh", "Refresh (Hz)"),
                 new("status", "Status")],
                () => Query("SELECT * FROM Win32_VideoController",
                        "Name", "DeviceID", "AdapterRAM", "DriverVersion", "DriverDate", "InfFilename", "VideoProcessor",
                        "CurrentHorizontalResolution", "CurrentVerticalResolution", "CurrentRefreshRate", "Status")
                    .Select(r => Row(
                        ("name", r.Text("Name")), ("device", r.Text("DeviceID")), ("vram", Size(r["AdapterRAM"])),
                        ("driverVersion", r.Text("DriverVersion")), ("driverDate", CimDate(r["DriverDate"])),
                        ("inf", r.Text("InfFilename")), ("videoProcessor", r.Text("VideoProcessor")),
                        ("resolution", Resolution(r)), ("refresh", r.Text("CurrentRefreshRate")), ("status", r.Text("Status"))))
                    .ToList()),

            Collect("monitors", "Monitors",
                [new("name", "Name"), new("manufacturer", "Manufacturer"), new("model", "Model"), new("serialNumber", "Serial number"),
                 new("width", "Width"), new("height", "Height"), new("status", "Status")],
                Monitors),

            Collect("storage", "Disk drives",
                [new("device", "Device"), new("model", "Model"), new("manufacturer", "Manufacturer"), new("interface", "Interface"),
                 new("mediaType", "Media type"), new("size", "Size"), new("bytesPerSector", "Bytes per sector"),
                 new("partitions", "Partitions"), new("firmware", "Firmware"), new("status", "Status")],
                () => Query("SELECT * FROM Win32_DiskDrive",
                        "DeviceID", "Model", "Manufacturer", "InterfaceType", "MediaType", "Size",
                        "BytesPerSector", "Partitions", "FirmwareRevision", "Status")
                    .Select(r => Row(
                        ("device", r.Text("DeviceID")), ("model", r.Text("Model")), ("manufacturer", r.Text("Manufacturer")),
                        ("interface", r.Text("InterfaceType")), ("mediaType", r.Text("MediaType")), ("size", Size(r["Size"])),
                        ("bytesPerSector", r.Text("BytesPerSector")),
                        ("partitions", r.Text("Partitions")), ("firmware", r.Text("FirmwareRevision")), ("status", r.Text("Status"))))
                    .ToList()),

            Collect("volumes", "Volumes",
                [new("device", "Device"), new("label", "Label"), new("fileSystem", "File system"), new("size", "Size"),
                 new("free", "Free"), new("type", "Type"), new("serialNumber", "Serial number"), new("description", "Description")],
                () => Query("SELECT * FROM Win32_LogicalDisk",
                        "DeviceID", "VolumeName", "FileSystem", "Size", "FreeSpace", "DriveType", "VolumeSerialNumber", "Description")
                    .Select(r => Row(
                        ("device", r.Text("DeviceID")), ("label", r.Text("VolumeName")), ("fileSystem", r.Text("FileSystem")),
                        ("size", Size(r["Size"])), ("free", Size(r["FreeSpace"])), ("type", DriveType(r.Long("DriveType"))),
                        ("serialNumber", r.Text("VolumeSerialNumber")), ("description", r.Text("Description"))))
                    .ToList()),

            Collect("network", "Network adapters",
                [new("name", "Name"), new("connection", "Connection"), new("mac", "MAC address"), new("guid", "GUID"),
                 new("index", "Index"), new("type", "Type"), new("manufacturer", "Manufacturer"), new("service", "Service"),
                 new("speed", "Speed"), new("physical", "Physical")],
                () => Query("SELECT * FROM Win32_NetworkAdapter",
                        "Name", "NetConnectionID", "MACAddress", "GUID", "Index", "AdapterType", "AdapterTypeId",
                        "Manufacturer", "ServiceName", "Speed", "PhysicalAdapter")
                    .Select(r => Row(
                        ("name", r.Text("Name")), ("connection", r.Text("NetConnectionID")), ("mac", r.Text("MACAddress")),
                        ("guid", r.Text("GUID")), ("index", r.Text("Index")),
                        ("type", string.IsNullOrEmpty(r.Text("AdapterType")) ? r.Text("AdapterTypeId") : r.Text("AdapterType")),
                        ("manufacturer", r.Text("Manufacturer")), ("service", r.Text("ServiceName")),
                        ("speed", LinkSpeed(r.Long("Speed"))), ("physical", YesNo(r["PhysicalAdapter"]))))
                    .ToList()),

            Collect("ipconfig", "IP configuration",
                [new("description", "Adapter"), new("index", "Index"), new("settingId", "Setting ID"), new("dhcp", "DHCP"),
                 new("dhcpServer", "DHCP server"), new("leaseObtained", "Lease obtained"), new("addresses", "IP addresses"),
                 new("subnets", "Subnets"), new("gateway", "Gateway"), new("dnsHostName", "DNS host name"),
                 new("dnsDomain", "DNS domain"), new("winsPrimary", "WINS primary")],
                () => Query("SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = TRUE",
                        "Description", "Index", "SettingID", "DHCPEnabled", "DHCPServer", "DHCPLeaseObtained", "IPAddress",
                        "IPSubnet", "DefaultIPGateway", "DNSHostName", "DNSDomain", "WINSPrimaryServer")
                    .Select(r => Row(
                        ("description", r.Text("Description")), ("index", r.Text("Index")), ("settingId", r.Text("SettingID")),
                        ("dhcp", YesNo(r["DHCPEnabled"])), ("dhcpServer", r.Text("DHCPServer")), ("leaseObtained", CimDate(r["DHCPLeaseObtained"])),
                        ("addresses", Text(r["IPAddress"])), ("subnets", Text(r["IPSubnet"])), ("gateway", Text(r["DefaultIPGateway"])),
                        ("dnsHostName", r.Text("DNSHostName")), ("dnsDomain", r.Text("DNSDomain")), ("winsPrimary", r.Text("WINSPrimaryServer"))))
                    .ToList()),

            Collect("devices", "Devices (PnP)",
                [new("name", "Name"), new("deviceId", "Device ID"), new("pnpDeviceId", "PnP device ID"), new("class", "Class"),
                 new("manufacturer", "Manufacturer"), new("service", "Service"), new("status", "Status"), new("errorCode", "Error code")],
                () =>
                {
                    var classes = DeviceClasses();
                    return Query("SELECT * FROM Win32_PnPEntity",
                            "Name", "DeviceID", "PNPDeviceID", "ClassGuid", "Manufacturer", "Service", "Status", "ConfigManagerErrorCode")
                        .Select(r => Row(
                            ("name", r.Text("Name")), ("deviceId", r.Text("DeviceID")), ("pnpDeviceId", r.Text("PNPDeviceID")),
                            ("class", classes.TryGetValue(r.Text("ClassGuid"), out var name) ? name : r.Text("ClassGuid")),
                            ("manufacturer", r.Text("Manufacturer")), ("service", r.Text("Service")),
                            ("status", r.Text("Status")), ("errorCode", ErrorCode(r.Long("ConfigManagerErrorCode")))))
                        .ToList();
                }),

            // Win32_PnPSignedDriver keys a row by hardware id, not by the instance path the device section shows,
            // so the two are kept apart rather than joined on a key that does not line up.
            Collect("drivers", "Drivers",
                [new("deviceName", "Device"), new("deviceId", "Device ID"), new("manufacturer", "Manufacturer"),
                 new("provider", "Provider"), new("infName", "INF file"), new("driverVersion", "Driver version"),
                 new("driverDate", "Driver date"), new("signed", "Signed"), new("signer", "Signer"), new("deviceClass", "Class")],
                () => Query("SELECT * FROM Win32_PnPSignedDriver",
                        "DeviceName", "DeviceID", "Manufacturer", "InfName", "DriverVersion", "DriverDate", "IsSigned",
                        "DriverProviderName", "Signer", "DeviceClass")
                    .Select(r => Row(
                        ("deviceName", r.Text("DeviceName")), ("deviceId", r.Text("DeviceID")), ("manufacturer", r.Text("Manufacturer")),
                        ("provider", r.Text("DriverProviderName")), ("infName", r.Text("InfName")),
                        ("driverVersion", r.Text("DriverVersion")), ("driverDate", CimDate(r["DriverDate"])),
                        ("signed", YesNo(r["IsSigned"])), ("signer", r.Text("Signer")), ("deviceClass", r.Text("DeviceClass"))))
                    .Where(row => row["deviceName"].Length > 0)
                    .ToList()),

            Collect("kernelDrivers", "Kernel drivers",
                [new("name", "Name"), new("displayName", "Display name"), new("state", "State"), new("startMode", "Start mode"),
                 new("pathName", "Image path"), new("serviceType", "Service type"), new("exitCode", "Exit code")],
                () => Query("SELECT * FROM Win32_SystemDriver",
                        "Name", "DisplayName", "State", "StartMode", "PathName", "ServiceType", "ExitCode")
                    .Select(r => Row(
                        ("name", r.Text("Name")), ("displayName", r.Text("DisplayName")), ("state", r.Text("State")),
                        ("startMode", r.Text("StartMode")), ("pathName", r.Text("PathName")), ("serviceType", r.Text("ServiceType")),
                        ("exitCode", r.Text("ExitCode"))))
                    .ToList()),

            Collect("services", "Services",
                [new("name", "Name"), new("displayName", "Display name"), new("state", "State"), new("status", "Status"),
                 new("startMode", "Start mode"), new("startName", "Runs as"), new("processId", "Process"), new("pathName", "Path")],
                () => Query("SELECT * FROM Win32_Service",
                        "Name", "DisplayName", "State", "Status", "StartMode", "StartName", "ProcessId", "PathName")
                    .Select(r => Row(
                        ("name", r.Text("Name")), ("displayName", r.Text("DisplayName")), ("state", r.Text("State")),
                        ("status", r.Text("Status")), ("startMode", r.Text("StartMode")), ("startName", r.Text("StartName")),
                        ("processId", r.Text("ProcessId")), ("pathName", r.Text("PathName"))))
                    .ToList()),

            Collect("software", "Installed software",
                [new("name", "Name"), new("version", "Version"), new("publisher", "Publisher"), new("installDate", "Installed"),
                 new("size", "Size"), new("location", "Location"), new("scope", "Scope"), new("windowsInstaller", "Windows Installer")],
                InstalledSoftware),

            Collect("patches", "Patches",
                [new("hotfixId", "Hotfix"), new("description", "Description"), new("installedOn", "Installed on"),
                 new("installedBy", "Installed by"), new("computer", "Computer")],
                () => Query("SELECT * FROM Win32_QuickFixEngineering",
                        "HotFixID", "Description", "InstallDate", "InstalledBy", "CSName")
                    .Select(r => Row(
                        ("hotfixId", r.Text("HotFixID")), ("description", r.Text("Description")), ("installedOn", CimDate(r["InstallDate"])),
                        ("installedBy", r.Text("InstalledBy")), ("computer", r.Text("CSName"))))
                    .ToList()),
        };

        AddSmokeOnlySections(sections);
        return new Inventory(DateTime.UtcNow, false, sections);
    }

    /// <summary>
    /// The sections that need a Smoke-only file. SystemInventory.SmokeOnly.cs adds the startup list, which comes
    /// from Autostart; a build without that file simply has one section fewer.
    /// </summary>
    static partial void AddSmokeOnlySections(List<InventorySection> sections);

    // --- the overview: everything that does not deserve a table of its own ---

    private static List<Dictionary<string, string>> Overview()
    {
        var rows = new List<Dictionary<string, string>>();
        void Add(string key, object? value) => rows.Add(Row(("key", key), ("value", value)));

        // Wmi reads only the properties a query names, so every class here lists the ones the rows below use.
        var os = Quiet("SELECT * FROM Win32_OperatingSystem",
            "Caption", "Version", "BuildNumber", "OSArchitecture", "InstallDate", "LastBootUpTime", "SystemDrive",
            "WindowsDirectory", "RegisteredUser", "Organization", "TotalVisibleMemorySize",
            "FreePhysicalMemory", "SizeStoredInPagingFiles").FirstOrDefault();
        var computer = Quiet("SELECT * FROM Win32_ComputerSystem",
            "Name", "Domain", "Manufacturer", "Model", "SystemFamily", "SystemType", "NumberOfProcessors",
            "NumberOfLogicalProcessors", "TotalPhysicalMemory", "HypervisorPresent").FirstOrDefault();
        var product = Quiet("SELECT * FROM Win32_ComputerSystemProduct", "Name", "Version", "UUID", "SKUNumber").FirstOrDefault();
        var bios = Quiet("SELECT * FROM Win32_BIOS", "Manufacturer", "Name", "SMBIOSBIOSVersion", "ReleaseDate", "SerialNumber").FirstOrDefault();
        var board = Quiet("SELECT * FROM Win32_BaseBoard", "Manufacturer", "Product", "Version", "SerialNumber").FirstOrDefault();
        var battery = Quiet("SELECT * FROM Win32_Battery",
            "Name", "Chemistry", "DesignCapacity", "FullChargeCapacity", "EstimatedChargeRemaining").FirstOrDefault();
        var version = CurrentVersion();
        string FromVersion(string key) => version.TryGetValue(key, out var value) ? value : string.Empty;

        if (os is null && computer is null && version.Count == 0)
            throw new InvalidOperationException("WMI and the registry both refused to describe this machine.");

        if (os is not null)
        {
            Add("Operating system", os.Text("Caption"));
            Add("OS version", os.Text("Version"));
            Add("OS build", string.IsNullOrEmpty(os.Text("BuildNumber")) ? FromVersion("CurrentBuild") : os.Text("BuildNumber"));
            Add("Edition", FromVersion("EditionID"));
            Add("Display version", FromVersion("DisplayVersion"));
            Add("Installation type", FromVersion("InstallationType"));
            Add("UBR", FromVersion("UBR"));
            Add("Architecture", os.Text("OSArchitecture"));
            Add("System drive", os.Text("SystemDrive"));
            Add("Windows directory", os.Text("WindowsDirectory"));
            Add("Installed on", CimDate(os["InstallDate"]));
            Add("Last boot", CimDate(os["LastBootUpTime"]));
            Add("Registered to", $"{os.Text("RegisteredUser")}{(os.Text("Organization").Length > 0 ? $" ({os.Text("Organization")})" : string.Empty)}");
            var installed = ToLong(computer?["TotalPhysicalMemory"]);
            Add("Memory installed", Size(installed > 0 ? installed : ToLong(os["TotalVisibleMemorySize"]) * 1024));
            Add("Memory free", Size(ToLong(os["FreePhysicalMemory"]) * 1024));
            Add("Paging file", Size(ToLong(os["SizeStoredInPagingFiles"]) * 1024));
        }

        Add("Uptime", Uptime());

        if (computer is not null)
        {
            Add("Computer name", computer.Text("Name"));
            Add("Domain or workgroup", computer.Text("Domain"));
            Add("Manufacturer", computer.Text("Manufacturer"));
            Add("Model", computer.Text("Model"));
            Add("System family", computer.Text("SystemFamily"));
            Add("System type", computer.Text("SystemType"));
            Add("Processors", computer.Text("NumberOfProcessors"));
            Add("Logical processors", computer.Text("NumberOfLogicalProcessors"));
            Add("Hypervisor present", YesNo(computer["HypervisorPresent"]));
        }

        if (product is not null)
        {
            Add("Product name", product.Text("Name"));
            Add("Product version", product.Text("Version"));
            Add("Machine GUID", product.Text("UUID"));
            Add("SKU", product.Text("SKUNumber"));
        }

        if (bios is not null)
        {
            Add("BIOS vendor", bios.Text("Manufacturer"));
            Add("BIOS name", bios.Text("Name"));
            Add("BIOS version", bios.Text("SMBIOSBIOSVersion"));
            Add("BIOS date", CimDate(bios["ReleaseDate"]));
            Add("BIOS serial", bios.Text("SerialNumber"));
        }

        if (board is not null)
        {
            Add("Baseboard manufacturer", board.Text("Manufacturer"));
            Add("Baseboard model", board.Text("Product"));
            Add("Baseboard version", board.Text("Version"));
            Add("Baseboard serial", board.Text("SerialNumber"));
        }

        if (battery is not null)
        {
            Add("Battery name", battery.Text("Name"));
            Add("Battery chemistry", battery.Text("Chemistry"));
            Add("Battery design capacity", battery.Text("DesignCapacity"));
            Add("Battery full charge capacity", battery.Text("FullChargeCapacity"));
            Add("Battery charge", battery.Text("EstimatedChargeRemaining"));
        }

        // The offset is printed with its default format: a custom TimeSpan pattern here throws, so nothing is
        // formatted by hand.
        Add("Time zone", $"{TimeZoneInfo.Local.DisplayName} ({TimeZoneInfo.Local.Id}, UTC{TimeZoneInfo.Local.BaseUtcOffset})");
        Add("Daylight saving now", YesNo(TimeZoneInfo.Local.IsDaylightSavingTime(DateTime.Now)));
        Add("Culture", CultureInfo.CurrentCulture.Name);
        Add("Runtime", RuntimeInformation.FrameworkDescription);
        Add("Processor", RuntimeInformation.OSArchitecture.ToString());
        Add("User", $"{Environment.UserDomainName}\\{Environment.UserName}");

        return rows;
    }

    private static string Uptime()
    {
        // Environment.TickCount64 is milliseconds since the machine started, so it needs no timezone guess about
        // the CIM datetime WMI reports for LastBootUpTime.
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        return $"{(int)up.TotalDays}d {up.Hours}h {up.Minutes}m";
    }

    private static List<Dictionary<string, string>> Monitors()
    {
        // Win32_Monitor is not a class on every install (this desktop does not have it), so a missing class
        // leaves the older one to answer instead of taking the section down.
        var rows = Quiet("SELECT * FROM Win32_Monitor",
                "Name", "Manufacturer", "Model", "SerialNumber", "ScreenWidth", "ScreenHeight", "Status")
            .Select(r => Row(
                ("name", r.Text("Name")), ("manufacturer", r.Text("Manufacturer")), ("model", r.Text("Model")),
                ("serialNumber", r.Text("SerialNumber")), ("width", r.Text("ScreenWidth")), ("height", r.Text("ScreenHeight")),
                ("status", r.Text("Status"))))
            .ToList();

        if (rows.Count == 0)
            rows = Quiet("SELECT * FROM Win32_DesktopMonitor",
                    "Name", "MonitorManufacturer", "ScreenHeight", "ScreenWidth", "MonitorType", "Status")
                .Select(r => Row(
                    ("name", r.Text("Name")), ("manufacturer", r.Text("MonitorManufacturer")), ("model", string.Empty),
                    ("serialNumber", string.Empty), ("width", r.Text("ScreenWidth")), ("height", r.Text("ScreenHeight")),
                    ("status", r.Text("Status"))))
                .ToList();

        return rows;
    }

    // --- installed software, read from the uninstall keys of both hives ---

    private static List<Dictionary<string, string>> InstalledSoftware()
    {
        var rows = new List<Dictionary<string, string>>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Read(RegistryHive hive, string path, string scope)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
                using var key = baseKey.OpenSubKey(path);
                if (key is null) return;

                foreach (var name in key.GetSubKeyNames())
                {
                    using var entry = key.OpenSubKey(name);
                    if (entry is null) continue;

                    var displayName = Value(entry, "DisplayName");
                    if (displayName.Length == 0) continue;
                    if (!seen.Add($"{scope}|{name}")) continue;

                    var sizeKb = ToLong(entry.GetValue("EstimatedSize"));
                    rows.Add(Row(
                        ("name", displayName),
                        ("version", Value(entry, "DisplayVersion")),
                        ("publisher", Value(entry, "Publisher")),
                        ("installDate", InstallDate(Value(entry, "InstallDate"))),
                        ("size", sizeKb > 0 ? $"{sizeKb / 1024.0:0.#} MB" : string.Empty),
                        ("location", Value(entry, "InstallLocation")),
                        ("scope", scope),
                        ("windowsInstaller", YesNo(entry.GetValue("WindowsInstaller")))));
                }
            }
            catch (Exception)
            {
                // One unreadable hive or key must not empty the section; the rest still report.
            }
        }

        Read(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "machine");
        Read(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", "machine (32-bit)");
        Read(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "user");

        return rows.OrderBy(r => r["name"], StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static Dictionary<string, string> CurrentVersion()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            // The build and edition live under Windows NT\CurrentVersion, not under Windows\CurrentVersion.
            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default)
                .OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            foreach (var name in new[] { "ProductName", "DisplayVersion", "EditionID", "CurrentBuild", "UBR", "InstallationType", "ReleaseId" })
            {
                var value = key is null ? string.Empty : Value(key, name);
                if (value.Length > 0) values[name] = value;
            }
        }
        catch (Exception)
        {
            // The overview still has WMI behind it.
        }
        return values;
    }

    // --- small helpers ---

    private static InventorySection Collect(string id, string label, InventoryColumn[] columns, Func<List<Dictionary<string, string>>> read)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            return new InventorySection(id, label, columns, read(), watch.ElapsedMilliseconds, null);
        }
        catch (Exception ex)
        {
            return new InventorySection(id, label, columns, new List<Dictionary<string, string>>(), watch.ElapsedMilliseconds, ex.Message);
        }
    }

    private static List<Wmi.Row> Query(string wql, params string[] properties) => Wmi.Query(Cimv2, wql, properties);

    /// <summary>A query the overview uses: a namespace that refuses leaves the row out instead of losing the section.</summary>
    private static List<Wmi.Row> Quiet(string wql, params string[] properties)
    {
        try
        {
            return Query(wql, properties);
        }
        catch (Exception)
        {
            return new List<Wmi.Row>();
        }
    }

    private static Dictionary<string, string> Row(params (string Key, object? Value)[] cells)
    {
        var row = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in cells) row[key] = Text(value);
        return row;
    }

    private static string Text(object? value) => value switch
    {
        null => string.Empty,
        string s => s.Trim(),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        bool b => b ? "yes" : "no",
        Array items => string.Join(", ", items.Cast<object?>().Select(Text)),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty,
    };

    // WMI hands a CIM datetime back as text ("20240115123456.000000+060"), not as a DateTime, so the report would
    // otherwise carry that string. The first 14 digits are the local date and time; anything else is shown as-is.
    private static string CimDate(object? value)
    {
        var text = Text(value);
        if (text.Length < 14 || !text[..14].All(char.IsDigit)) return text;
        return DateTime.TryParseExact(text[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : text;
    }

    // Win32_Processor.Architecture is an enum, so the report would say "9" where it means x64.
    private static string Architecture(string value) => value switch
    {
        "0" => "x86",
        "1" => "MIPS",
        "2" => "Alpha",
        "3" => "ARM",
        "5" => "PowerPC",
        "6" => "Itanium",
        "9" => "x64",
        "12" => "ARM64",
        _ => value,
    };

    private static string YesNo(object? value) => value switch
    {
        null => string.Empty,
        bool b => b ? "yes" : "no",
        _ => ToLong(value) != 0 ? "yes" : "no",
    };

    private static long ToLong(object? value) => value switch
    {
        null => 0,
        uint u => u,
        ulong ul => (long)ul,
        int i => i,
        long l => l,
        short s => s,
        byte b => b,
        _ => long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
    };

    private static string Size(object? value)
    {
        long bytes = ToLong(value);
        if (bytes <= 0) return string.Empty;

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double amount = bytes;
        int unit = 0;
        while (amount >= 1024 && unit < units.Length - 1)
        {
            amount /= 1024;
            unit++;
        }
        return unit == 0 ? $"{amount:N0} {units[unit]}" : $"{amount:0.#} {units[unit]}";
    }

    private static string LinkSpeed(long bitsPerSecond)
    {
        if (bitsPerSecond <= 0) return string.Empty;
        return bitsPerSecond >= 1_000_000_000
            ? $"{bitsPerSecond / 1_000_000_000.0:0.#} Gbps"
            : $"{bitsPerSecond / 1_000_000.0:0.#} Mbps";
    }

    private static string Resolution(Wmi.Row row)
    {
        var width = row.Text("CurrentHorizontalResolution");
        var height = row.Text("CurrentVerticalResolution");
        return width.Length == 0 || height.Length == 0 ? string.Empty : $"{width} x {height}";
    }

    private static string DriveType(long driveType) => driveType switch
    {
        0 => "unknown",
        1 => "no root",
        2 => "removable",
        3 => "local",
        4 => "network",
        5 => "optical",
        _ => driveType.ToString(CultureInfo.InvariantCulture),
    };

    private static string ErrorCode(long code) => code == 0 ? "ok" : code.ToString(CultureInfo.InvariantCulture);

    private static string InstallDate(string value) =>
        value.Length == 8 && value.All(char.IsDigit)
            ? $"{value[..4]}-{value[4..6]}-{value[6..]}"
            : value;

    private static string Value(RegistryKey key, string name)
    {
        try
        {
            return key.GetValue(name)?.ToString()?.Trim() ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>Device class names, so the device section can say "Display adapters" instead of a GUID.</summary>
    private static Dictionary<string, string> DeviceClasses()
    {
        var classes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default)
                .OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class");
            if (baseKey is null) return classes;

            foreach (var name in baseKey.GetSubKeyNames())
            {
                using var sub = baseKey.OpenSubKey(name);
                var className = sub is null ? string.Empty : Value(sub, "Class");
                if (className.Length > 0) classes[name] = className;
            }
        }
        catch (Exception)
        {
            // The GUID is shown instead, which still identifies the class.
        }
        return classes;
    }
}