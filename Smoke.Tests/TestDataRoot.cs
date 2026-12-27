using System.Runtime.CompilerServices;

namespace Smoke.Tests;

/// <summary>
/// Gives the whole test run a data folder of its own before any Smoke type is loaded. Several stores are process-wide
/// (the trash, the notification history), so without this a test run writes into the workspace of whoever runs it.
/// </summary>
internal static class TestDataRoot
{
    public static readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "smoke-tests-" + Guid.NewGuid().ToString("N"));

    [ModuleInitializer]
    internal static void Use()
    {
        Environment.SetEnvironmentVariable("SMOKE_DATA_ROOT", Path);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Path, recursive: true); }
            catch (IOException) { } // a database the process still holds; the temp folder is cleaned by Windows
            catch (UnauthorizedAccessException) { }
        };
    }
}
