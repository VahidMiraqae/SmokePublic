using System.Runtime.InteropServices;

namespace Smoke.Machine;

/// <summary>
/// A very small WMI client: one namespace, one query, the property values back. Delivery Optimization keeps its
/// usage and configuration only in WMI (root\Microsoft\Windows\DeliveryOptimization), and Smoke does not reference
/// System.Management, so the three interfaces needed are declared here.
///
/// That provider answers a client that identified itself as able to impersonate. A process that never said so is
/// refused, which is why <see cref="InitializeProcessSecurity"/> is called at startup.
/// </summary>
public static class Wmi
{
    public sealed record Row(Dictionary<string, object?> Values)
    {
        public object? this[string name] => Values.TryGetValue(name, out var value) ? value : null;

        public long Long(string name) => this[name] switch
        {
            null => 0,
            uint u => u,
            int i => i,
            ulong ul => (long)ul,
            long l => l,
            _ => long.TryParse(this[name]!.ToString(), out var parsed) ? parsed : 0,
        };

        public string Text(string name) => this[name]?.ToString() ?? string.Empty;
    }

    private static readonly object Gate = new();
    private static bool _securitySet;

    /// <summary>
    /// Tells COM this process may impersonate the caller's identity. WMI providers check it; without it the
    /// Delivery Optimization namespace answers access denied even for an administrator. Must be called before the
    /// process creates any COM object, so it runs as the first thing Smoke does.
    /// </summary>
    public static void InitializeProcessSecurity()
    {
        lock (Gate)
        {
            if (_securitySet) return;
            _securitySet = true;

            // RPC_E_TOO_LATE (0x80010119) means something got there first; the query then reports access denied.
            CoInitializeSecurity(IntPtr.Zero, -1, IntPtr.Zero, IntPtr.Zero, 0 /* default */, 3 /* impersonate */,
                IntPtr.Zero, 0 /* EOAC_NONE */, IntPtr.Zero);
        }
    }

    /// <summary>Runs a WQL query against one namespace and reads the named properties of every row.</summary>
    public static List<Row> Query(string space, string query, params string[] properties)
    {
        InitializeProcessSecurity();

        var locator = (IWbemLocator)new WbemLocator();
        var hr = locator.ConnectServer(space, null, null, null, 0, null, IntPtr.Zero, out var services);
        if (hr != 0) throw new InvalidOperationException($"WMI did not open {space} (0x{hr:X8}).");

        hr = CoSetProxyBlanket(services, 10 /* RPC_C_AUTHN_WINNT */, 0 /* RPC_C_AUTHZ_NONE */, IntPtr.Zero,
            3 /* RPC_C_AUTHN_LEVEL_CALL */, 3 /* RPC_C_IMP_LEVEL_IMPERSONATE */, IntPtr.Zero, 0 /* EOAC_NONE */);
        if (hr != 0) throw new InvalidOperationException($"WMI could not set the proxy identity (0x{hr:X8}).");

        // Forward-only and return-immediately: the two flags this provider accepts a query with.
        hr = services.ExecQuery("WQL", query, 0x10 | 0x20, IntPtr.Zero, out var enumerator);
        if (hr != 0) throw new InvalidOperationException($"WMI refused the query on {space} (0x{hr:X8}).");

        var rows = new List<Row>();
        var buffer = new IWbemClassObject[1];
        while (true)
        {
            var next = enumerator.Next(5000, 1, buffer, out var returned);
            if (next == 1) break; // S_FALSE: that was the last row
            if (next != 0) throw new InvalidOperationException($"WMI stopped reading {space} (0x{next:X8}).");
            if (returned != 1) break;

            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var item = buffer[0];
            foreach (var name in properties)
            {
                if (item.Get(name, 0, out var value, out _, out _) == 0) values[name] = value;
            }
            rows.Add(new Row(values));
        }
        return rows;
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeSecurity(IntPtr descriptor, int authServices, IntPtr authInfo, IntPtr reserved,
        int authLevel, int impersonation, IntPtr authList, int capabilities, IntPtr reserved2);

    [DllImport("ole32.dll")]
    private static extern int CoSetProxyBlanket([MarshalAs(UnmanagedType.IUnknown)] object proxy, int authService,
        int authorization, IntPtr reserved, int authLevel, int impersonation, IntPtr authInfo, int capabilities);

    [ComImport, Guid("4590F811-1D3A-11D0-891F-00AA004B2E24")]
    private class WbemLocator
    {
    }

    [ComImport, Guid("DC12A687-737F-11CF-884D-00AA004B2E24"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWbemLocator
    {
        [PreserveSig]
        int ConnectServer(
            [MarshalAs(UnmanagedType.BStr)] string networkResource,
            [MarshalAs(UnmanagedType.BStr)] string? user,
            [MarshalAs(UnmanagedType.BStr)] string? password,
            [MarshalAs(UnmanagedType.BStr)] string? locale,
            int securityFlags,
            [MarshalAs(UnmanagedType.BStr)] string? authority,
            IntPtr context,
            out IWbemServices services);
    }

    [ComImport, Guid("9556DC99-828C-11CF-A37E-00AA003240C7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWbemServices
    {
        void OpenNamespace();
        void CancelAsyncCall();
        void QueryObjectSink();
        void GetObject();
        void GetObjectAsync();
        void PutClass();
        void PutClassAsync();
        void DeleteClass();
        void DeleteClassAsync();
        void CreateClassEnum();
        void CreateClassEnumAsync();
        void PutInstance();
        void PutInstanceAsync();
        void DeleteInstance();
        void DeleteInstanceAsync();
        void CreateInstanceEnum();
        void CreateInstanceEnumAsync();

        [PreserveSig]
        int ExecQuery(
            [MarshalAs(UnmanagedType.BStr)] string language,
            [MarshalAs(UnmanagedType.BStr)] string query,
            int flags,
            IntPtr context,
            out IEnumWbemClassObject enumerator);

        void ExecQueryAsync();
        void ExecNotificationQuery();
        void ExecNotificationQueryAsync();
        void ExecMethod();
        void ExecMethodAsync();
    }

    [ComImport, Guid("027947E1-D731-11CE-A357-000000000001"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumWbemClassObject
    {
        [PreserveSig]
        int Reset();

        [PreserveSig]
        int Next(int timeoutMs, int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IWbemClassObject[] objects, out int returned);

        void NextAsync();
        void Clone();
        void Skip();
    }

    [ComImport, Guid("DC12A681-737F-11CF-884D-00AA004B2E24"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWbemClassObject
    {
        [PreserveSig]
        int GetNames(int flags, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_BSTR)] out Array names);

        [PreserveSig]
        int Get(
            [MarshalAs(UnmanagedType.LPWStr)] string name,
            int flags,
            [MarshalAs(UnmanagedType.Struct)] out object value,
            out int type,
            out int flavor);

        void Put();
        void Delete();
        void GetQualifierSet();
    }
}
