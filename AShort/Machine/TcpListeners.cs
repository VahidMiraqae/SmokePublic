using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;

namespace AShort.Machine;

public sealed record Listener(string Protocol, string Address, int Port, int Pid, string Process, bool CanStop);

/// <summary>TCP ports that programs listen on, with the process that owns each one (IP Helper API).</summary>
public static class TcpListeners
{
    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const int TcpTableOwnerPidListener = 3;
    private const int ErrorInsufficientBuffer = 122;

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int tableClass, uint reserved);

    public static List<Listener> Listening()
    {
        var names = ProcessNames();
        var result = new List<Listener>();
        foreach (var family in new[] { AfInet, AfInet6 })
        {
            foreach (var (address, port, pid) in ReadTable(family))
            {
                var name = names.GetValueOrDefault(pid, "(unknown)");
                result.Add(new Listener("TCP", address, port, pid, name, ProcessControl.CanStop(pid, name)));
            }
        }
        return result.OrderBy(l => l.Port).ThenBy(l => l.Address, StringComparer.Ordinal).ToList();
    }

    private static Dictionary<int, string> ProcessNames()
    {
        var names = new Dictionary<int, string>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try { names[p.Id] = p.ProcessName; }
                catch (Exception) { }
            }
        }
        return names;
    }

    private static List<(string Address, int Port, int Pid)> ReadTable(int family)
    {
        var size = 0;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var rc = GetExtendedTcpTable(buffer, ref size, true, family, TcpTableOwnerPidListener, 0);
                if (rc == 0) return Parse(buffer, family);
                if (rc != ErrorInsufficientBuffer) throw new InvalidOperationException($"Could not read the port table (error {rc}).");
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        throw new InvalidOperationException("The port table kept changing. Try again.");
    }

    private static List<(string Address, int Port, int Pid)> Parse(IntPtr buffer, int family)
    {
        var rows = new List<(string Address, int Port, int Pid)>();
        var count = Marshal.ReadInt32(buffer);
        for (var i = 0; i < count; i++)
        {
            if (family == AfInet)
            {
                // MIB_TCPROW_OWNER_PID: state, localAddr, localPort, remoteAddr, remotePort, owningPid (24 bytes).
                var row = IntPtr.Add(buffer, 4 + i * 24);
                var address = new IPAddress(ReadBytes(IntPtr.Add(row, 4), 4)).ToString();
                rows.Add((address, PortOf(IntPtr.Add(row, 8)), Marshal.ReadInt32(row, 20)));
            }
            else
            {
                // MIB_TCP6ROW_OWNER_PID: localAddr[16], localScopeId, localPort, remoteAddr[16], remoteScopeId, remotePort, state, owningPid (56 bytes).
                var row = IntPtr.Add(buffer, 4 + i * 56);
                var address = new IPAddress(ReadBytes(row, 16)).ToString();
                rows.Add((address, PortOf(IntPtr.Add(row, 20)), Marshal.ReadInt32(row, 52)));
            }
        }
        return rows;
    }

    // The port is stored in network byte order in the low 16 bits.
    private static int PortOf(IntPtr p)
    {
        var low = (uint)Marshal.ReadInt32(p) & 0xFFFF;
        return (int)(((low & 0xFF) << 8) | (low >> 8));
    }

    private static byte[] ReadBytes(IntPtr p, int length)
    {
        var bytes = new byte[length];
        Marshal.Copy(p, bytes, 0, length);
        return bytes;
    }
}
