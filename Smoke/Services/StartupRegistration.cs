using Microsoft.Win32;

namespace Smoke.Services;

/// <summary>
/// Whether Smoke starts when the user signs in. In Smoke that is a scheduled task that runs with highest
/// privileges, so the app comes up elevated with no prompt (StartupTask.SmokeOnly.cs); SmokePublic has no
/// implementation of the hooks below and keeps using the per-user Run registry key.
/// </summary>
public static partial class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Smoke";

    /// <summary>What a Smoke-only hook reports back: whether it owns the answer, and what the answer was.</summary>
    public sealed class StartupState
    {
        public bool Handled { get; set; }
        public bool Enabled { get; set; }
    }

    // Void with a mutable state, so a build without the Smoke-only file still compiles. Same pattern as
    // LanAccess.cs and its Smoke-only partial method.
    static partial void Describe(StartupState state);
    static partial void Apply(bool enabled, StartupState state);

    public static bool IsEnabled()
    {
        var state = new StartupState();
        Describe(state);
        return state.Handled ? state.Enabled : ReadRunValue();
    }

    public static void SetEnabled(bool enabled)
    {
        var state = new StartupState();
        Apply(enabled, state);

        if (state.Handled)
        {
            // The task owns it now. A Run value left by an older version would start a second, unelevated
            // instance at every logon, which would then only hand over to the elevated one.
            if (ReadRunValue()) RemoveRunValue();
            return;
        }

        if (enabled) WriteRunValue();
        else RemoveRunValue();
    }

    /// <summary>Moves a Run value left by an older version onto the elevated task. Called at every elevated start.</summary>
    public static void EnsureElevatedStartup()
    {
        if (!ReadRunValue()) return;
        SetEnabled(true);
    }

    private static bool ReadRunValue()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    private static void WriteRunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
        var exe = Environment.ProcessPath;
        if (key is null || string.IsNullOrWhiteSpace(exe)) return;
        key.SetValue(ValueName, $"\"{exe}\"");
    }

    private static void RemoveRunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
