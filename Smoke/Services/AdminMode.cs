namespace Smoke.Services;

/// <summary>
/// Whether this process runs with administrator rights, and what Smoke does about it. The Smoke build always
/// starts itself elevated (Smoke/Services/AdminMode.SmokeOnly.cs); SmokePublic has no implementation of the hook
/// below, so there it keeps running as the user who started it.
/// </summary>
public static partial class AdminMode
{
    // Implemented in AdminMode.SmokeOnly.cs, which public-export.txt keeps out of SmokePublic.
    static partial void SmokeOnlyStart(string[] args);

    /// <summary>True when the Windows token has the administrator role, false when Smoke runs as the plain user.</summary>
    public static bool IsElevated { get; } = IsAdminToken();

    /// <summary>True when <see cref="SmokeOnlyStart"/> handed this start to another process, so this one should exit.</summary>
    public static bool StartedElsewhere { get; private set; }

    /// <summary>Call first in App.OnStartup. Returns true when this process should exit without starting the host.</summary>
    public static bool Start(string[] args)
    {
        StartedElsewhere = false;
        SmokeOnlyStart(args);
        return StartedElsewhere;
    }

    private static bool IsAdminToken()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }
}
