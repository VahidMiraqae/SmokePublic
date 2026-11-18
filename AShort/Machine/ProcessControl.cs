using System.ComponentModel;
using System.Diagnostics;

namespace AShort.Machine;

public sealed record ProcessInfo(int Pid, string Name, double MemoryMb, bool CanStop);

/// <summary>Running processes, and stopping one. Windows processes the system depends on, and AShort itself, are never stopped.</summary>
public static class ProcessControl
{
    private static readonly HashSet<string> SystemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "MemCompression", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso",
    };

    public static List<ProcessInfo> List()
    {
        var items = new List<ProcessInfo>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    var name = p.ProcessName;
                    items.Add(new ProcessInfo(p.Id, name, Math.Round(p.WorkingSet64 / 1048576.0, 1), CanStop(p.Id, name)));
                }
                catch (Exception)
                {
                    // Exited while listing, or no access to it: leave it out.
                }
            }
        }
        return items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Pid).ToList();
    }

    public static bool CanStop(int pid, string name) =>
        pid > 4 && pid != Environment.ProcessId && !SystemNames.Contains(name);

    /// <summary>Stops the process only, not its children. Throws with a readable message when it cannot be stopped.</summary>
    public static void Stop(int pid)
    {
        using var p = Process.GetProcessById(pid);
        var name = p.ProcessName;
        if (!CanStop(pid, name))
            throw new InvalidOperationException(pid == Environment.ProcessId
                ? "AShort cannot stop itself."
                : $"{name} is a Windows system process and cannot be stopped.");
        try { p.Kill(); }
        catch (Win32Exception ex) { throw new InvalidOperationException($"Could not stop {name}: {ex.Message}"); }
        p.WaitForExit(3000);
    }
}
