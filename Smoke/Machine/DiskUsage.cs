using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Smoke.Machine;

/// <summary>A fixed disk: how big it is and how much is free (GetDiskFreeSpaceEx, not WMI).</summary>
public sealed record DiskVolume(string Name, string Label, string FileSystem, string Kind, long TotalBytes, long FreeBytes);

/// <summary>One folder that grows without being noticed, what it holds, and whether this page can empty it.</summary>
public sealed record DiskTarget(
    string Key,
    string Title,
    string Path,
    string What,
    bool Clearable,
    long Bytes,
    long Files,
    bool Shared,
    bool Complete,
    string? Note);

/// <summary>What one measurement found. Shared means most of what it walked shares its data with something already on the disk, so it costs no space of its own.</summary>
public readonly record struct DiskMeasurement(long Bytes, long Files, bool Shared, bool Complete);

public sealed record DiskCleanupResult(string Key, long BeforeBytes, long AfterBytes, long FilesRemoved, string? Note);

public sealed record DiskFolder(string Name, string Path, long Bytes, long Files, bool Shared, bool Complete);

/// <summary>
/// Disk usage this PC can act on: the free space per volume, the folders that quietly grow, and the few of those
/// that are safe to empty. Sizes are measured here rather than taken from a tool that reports file length, because
/// Windows stores much of itself as hardlinks, and the sandbox layers under C:\ProgramData\Microsoft\Windows\Containers
/// are placeholders with no clusters behind them at all. Both count the same storage many times over and free nothing
/// when deleted, so each measurement samples whether a folder shares its data and says so instead of showing a number
/// that scares.
/// </summary>
public static partial class DiskUsage
{
    private const uint DriveUnknown = 0;
    private const uint DriveNoRootDir = 1;
    private const uint DriveFixed = 3;

    private static readonly string[] RemovableByWindows =
    {
        @"C:\Windows.old",
        @"C:\Windows\WinSxS",
    };

    /// <summary>The volume kinds worth naming on the page.</summary>
    private static readonly Dictionary<uint, string> DriveKinds = new()
    {
        [2] = "removable",
        [3] = "fixed",
        [4] = "network",
        [5] = "cd", 
        [6] = "ram",
    };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string? directory, out ulong freeToCaller, out ulong total, out ulong totalFree);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetDriveType(string? root);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeInformation(string? root, System.Text.StringBuilder? label, int labelSize,
        out uint serial, out uint maxComponent, out uint flags, System.Text.StringBuilder? fileSystem, int fileSystemSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeHandle file, int infoClass, out FileStandardInfo info, int size);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr window, string? root, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileStandardInfo
    {
        public long AllocationSize;
        public long EndOfFile;
        public uint NumberOfLinks;
        [MarshalAs(UnmanagedType.U1)] public bool DeletePending;
        [MarshalAs(UnmanagedType.U1)] public bool Directory;
    }

    // --- volumes ---

    public static List<DiskVolume> Volumes()
    {
        var items = new List<DiskVolume>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            var type = GetDriveType(drive.Name);
            if (type is DriveUnknown or DriveNoRootDir) continue;

            var label = new System.Text.StringBuilder(128);
            var system = new System.Text.StringBuilder(32);
            GetVolumeInformation(drive.Name, label, label.Capacity, out _, out _, out _, system, system.Capacity);

            long total = 0, free = 0;
            if (GetDiskFreeSpaceEx(drive.Name, out _, out var totalBytes, out var freeBytes))
            {
                total = (long)totalBytes;
                free = (long)freeBytes;
            }
            else if (drive.IsReady)
            {
                total = drive.TotalSize;
                free = drive.TotalFreeSpace;
            }

            if (total == 0) continue;
            items.Add(new DiskVolume(drive.Name.TrimEnd('\\'), label.ToString(), system.ToString(),
                DriveKinds.GetValueOrDefault(type, type == DriveFixed ? "fixed" : "other"), total, free));
        }
        return items.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // --- what grows ---

    /// <summary>
    /// The folders worth naming, in the order they are shown: the ones Windows refills by itself first, then the
    /// ones only Windows can reclaim. <paramref name="clearable"/> marks the ones this page empties on request.
    /// </summary>
    public static List<(string Key, string Title, string Path, string What, bool Clearable, string? Note)> Known()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new()
        {
            ("updates", "Windows Update downloads", @"C:\Windows\SoftwareDistribution\Download",
                "Update packages already downloaded and waiting to install. Windows downloads again anything it still needs.",
                Guarded.CanClear,
                Guarded.CanClear
                    ? "Windows Update is stopped for the empty and started again afterwards, so an install in progress is not left half-written."
                    : "Emptying it means stopping Windows Update, which needs the administrator rights this build does not have."),
            ("delivery", "Delivery Optimization cache", @"C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization",
                "Updates and Store apps kept on disk so other PCs can take them from this one.",
                Guarded.CanClear,
                Guarded.CanClear
                    ? "Emptied through Windows' own command, the only supported way to clear it."
                    : "Windows only clears it through a command that needs the administrator rights this build does not have."),
            ("wintemp", "Windows temporary files", @"C:\Windows\Temp",
                "Scratch space for installers and services.",
                true,
                "Files a running program still holds are skipped rather than forced."),
            ("usertemp", "Your temporary files", Path.Combine(local, "Temp"),
                "Scratch space for the programs you run.",
                true,
                "Files a running program still holds are skipped rather than forced."),
            ("crashdumps", "Crash dumps", Path.Combine(local, "CrashDumps"),
                "Memory written out when a program crashed, kept for debugging.",
                true, null),
            ("wer", "Windows error reports", @"C:\ProgramData\Microsoft\Windows\WER",
                "Reports Windows queued to send after a failure.",
                true, null),
            ("recycle", "Recycle Bin", @"C:\$Recycle.Bin",
                "What you deleted and have not emptied since.",
                true, null),
            ("containers", "Windows Sandbox and container leftovers", @"C:\ProgramData\Microsoft\Windows\Containers",
                "Disks and saved state from Windows Sandbox sessions. Windows builds them again when a sandbox starts.",
                true,
                "Layers lists a whole copy of Windows per session but holds no data of its own: those files have no clusters on disk and cannot even be opened outside a sandbox, so they are left alone."),
            ("windowsold", "Previous Windows installation", @"C:\Windows.old",
                "The Windows that was replaced by an upgrade, kept so the upgrade can be undone.",
                false,
                "Windows owns this folder; Settings > System > Storage or Disk Cleanup removes it."),
            ("winsxs", "Component store", @"C:\Windows\WinSxS",
                "Windows components and the older versions kept for servicing.",
                false,
                "Most of what a plain count shows here is hardlinks into C:\\Windows; DISM decides what can really go."),
            ("pagefile", "Paging file", @"C:\pagefile.sys",
                "Disk space Windows uses as overflow memory.",
                false,
                "Sized in System Properties; deleting it does not free space for long."),
            ("hiberfil", "Hibernation file", @"C:\hiberfil.sys",
                "Saved memory for hibernation and fast startup.",
                false,
                "Removed with powercfg /hibernate off, which also turns off fast startup."),
        };
    }

    /// <summary>
    /// The sandbox layer copies of C:\Windows. Windows lists them as gigabytes each, but their files have no clusters
    /// on disk and cannot even be opened outside a sandbox, so a walk that counts them reports space no disk holds.
    /// </summary>
    public static bool IsSandboxLayerFiles(string path) =>
        path.Contains(@"\Containers\Layers\", StringComparison.OrdinalIgnoreCase)
        && path.EndsWith(@"\Files", StringComparison.OrdinalIgnoreCase);

    /// <summary>Folders inside one that grow to gigabytes: what the page browses when the answer is not on the list.</summary>
    public static List<DiskFolder> Children(string path, int take, DateTime deadline)
    {
        var folder = new DirectoryInfo(path);
        if (!folder.Exists) throw new DirectoryNotFoundException($"There is no folder at {path}.");

        var items = new List<DiskFolder>();
        IEnumerable<DirectoryInfo> children;
        try { children = folder.EnumerateDirectories(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            throw new InvalidOperationException($"Windows will not list {path}: {ex.Message}");
        }

        foreach (var child in children)
        {
            if ((child.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            if (DateTime.UtcNow > deadline) break;

            var skipped = false;
            var measured = Measure(child.FullName, deadline, candidate =>
            {
                if (!IsSandboxLayerFiles(candidate)) return false;
                skipped = true;
                return true;
            });
            items.Add(new DiskFolder(child.Name, child.FullName, measured.Bytes, measured.Files,
                measured.Shared || skipped, measured.Complete));
        }

        return items.OrderByDescending(i => i.Bytes).Take(take).ToList();
    }

    /// <summary>
    /// Adds up what a folder holds until <paramref name="deadline"/> runs out, at which point the answer is marked
    /// incomplete rather than left looking smaller than it is. <paramref name="skip"/> lets a caller drop a subtree
    /// it knows is hardlinks, so the number matches the disk.
    /// </summary>
    public static DiskMeasurement Measure(string path, DateTime deadline, Func<string, bool>? skip = null)
    {
        if (File.Exists(path))
        {
            try { return new DiskMeasurement(new FileInfo(path).Length, 1, false, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return default; }
        }
        if (!Directory.Exists(path)) return new DiskMeasurement(0, 0, false, true);

        long bytes = 0, files = 0;
        var complete = true;
        var stack = new Stack<string>();
        stack.Push(path);
        var seen = 0;

        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            try
            {
                foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (entry is FileInfo file)
                    {
                        bytes += file.Length;
                        files++;
                    }
                    else if (skip is null || !skip(entry.FullName))
                    {
                        stack.Push(entry.FullName);
                    }

                    if ((++seen & 0xFF) == 0 && DateTime.UtcNow > deadline)
                    {
                        complete = false;
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
            if (!complete) break;
        }

        return new DiskMeasurement(bytes, files, complete && MostlyHardlinked(path), complete);
    }

    /// <summary>
    /// Whether most of a folder is hardlinks to files that live elsewhere: Windows counts those bytes in both places
    /// but stores them once, and deleting the copy frees nothing. Samples a handful of files rather than opening every
    /// one, because the folders this matters for hold more than a million.
    /// </summary>
    public static bool MostlyHardlinked(string path)
    {
        const int Sample = 32;
        int seen = 0, linked = 0;
        var stack = new Stack<string>();
        stack.Push(path);

        while (stack.Count > 0 && seen < Sample)
        {
            var dir = stack.Pop();
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    if (seen >= Sample) break;
                    seen++;
                    if (LinkCount(file) > 1) linked++;
                }
                foreach (var child in Directory.EnumerateDirectories(dir))
                {
                    if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) stack.Push(child);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
        }

        return seen >= 8 && linked * 10 >= seen * 8;
    }

    private static uint LinkCount(string path)
    {
        try
        {
            using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return GetFileInformationByHandleEx(handle, 1, out var info, Marshal.SizeOf<FileStandardInfo>()) ? info.NumberOfLinks : 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return 1;
        }
    }

    // --- emptying ---

    /// <summary>
    /// What a Smoke-only file knows about the two folders Windows guards (DiskUsage.SmokeOnly.cs): whether this
    /// build may empty them, and the result when it has. Smoke runs with administrator rights and can stop the
    /// update service and run Windows' own cache command; SmokePublic has no implementation of these hooks, so
    /// there the folders are measured but never offered for emptying.
    /// </summary>
    public sealed class GuardedFolders
    {
        public bool CanClear { get; set; }
        public string Path { get; set; } = string.Empty;
        public long Before { get; set; }
        public DiskCleanupResult? Result { get; set; }
    }

    // Void with a mutable state, so a build without the Smoke-only file still compiles. Same pattern as
    // LanAccess.cs and StartupRegistration.cs.
    static partial void DescribeGuarded(GuardedFolders folders);
    static partial void ClearGuarded(string key, GuardedFolders folders);

    /// <summary>Read once: the answer does not change while the app runs.</summary>
    private static readonly GuardedFolders Guarded = ReadGuarded();

    private static GuardedFolders ReadGuarded()
    {
        var folders = new GuardedFolders();
        DescribeGuarded(folders);
        return folders;
    }

    /// <summary>
    /// Empties one folder from <see cref="Known"/> and reports what it held before and after, measured the same way
    /// the page measures. Anything the request names that is not on that list is refused: this must never be a way
    /// to delete an arbitrary path.
    /// </summary>
    public static DiskCleanupResult Clear(string key, Func<string, bool>? skip = null)
    {
        var target = Known().FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
        if (target.Key is null) throw new InvalidOperationException($"There is nothing to empty under the name '{key}'.");
        if (!target.Clearable) throw new InvalidOperationException($"{target.Title} is not emptied from here: {target.Note}");

        var deadline = DateTime.UtcNow.AddMinutes(2);
        var before = Measure(target.Path, deadline, skip).Bytes;

        if (key == "recycle")
        {
            var result = SHEmptyRecycleBin(IntPtr.Zero, null, 0);
            // Windows answers S_OK (0) when it emptied something, and a negative code when the bin was already empty.
            if (result < 0) throw new InvalidOperationException($"Windows did not empty the Recycle Bin ({result}).");
            return new DiskCleanupResult(key, before, 0, 0, null);
        }

        if (key is "delivery" or "updates")
        {
            // Both are guarded by Windows: one belongs to a service account, the other is written by an update
            // service that has to be stopped first. DiskUsage.SmokeOnly.cs does it; a build without that file
            // (SmokePublic) does not offer the action at all, since Clearable is false there.
            var guarded = new GuardedFolders { Path = target.Path, Before = before };
            ClearGuarded(key, guarded);
            return guarded.Result
                ?? throw new InvalidOperationException($"{target.Title} cannot be emptied by this build of Smoke.");
        }

        if (key == "containers")
        {
            if (SandboxRunning())
                throw new InvalidOperationException("A Windows Sandbox window is open. Close it and try again.");

            long removed = 0;
            long files = 0;
            foreach (var child in Directory.EnumerateDirectories(target.Path))
            {
                var name = Path.GetFileName(child);
                // Layers describes a whole Windows per session without holding the data: deleting it frees nothing.
                if (string.Equals(name, "Layers", StringComparison.OrdinalIgnoreCase)) continue;
                removed += DeleteContents(child, out var each);
                files += each;
                // The folder itself is kept by the container service while it runs; removing it is best effort.
                try { Directory.Delete(child, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Debug.WriteLine($"Kept {child}: {ex.Message}"); }
            }
            return new DiskCleanupResult(key, before, before - removed, files,
                "The Layers folder is left in place: it holds no data of its own.");
        }

        var freed = DeleteContents(target.Path, out var count);
        return new DiskCleanupResult(key, before, before - freed, count, null);
    }

    /// <summary>
    /// Deletes what is inside a folder without following links and without forcing files a running program holds,
    /// and reports the bytes it actually removed. A file that would not go is left there quietly: temp folders hold
    /// files in use by definition, and refusing the whole operation over one of them is worse than skipping it.
    /// </summary>
    private static long DeleteContents(string path, out long files)
    {
        long bytes = 0;
        files = 0;
        if (!Directory.Exists(path)) return 0;

        foreach (var entry in Directory.EnumerateFileSystemEntries(path))
        {
            // Measured before the delete: a folder whose contents go but whose own removal fails still freed that much.
            var size = Measure(entry, DateTime.UtcNow.AddSeconds(20));
            try
            {
                if (Directory.Exists(entry) && (File.GetAttributes(entry) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(entry, recursive: true);
                else
                    File.Delete(entry);

                bytes += size.Bytes;
                files += size.Files;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"Left {entry} in place: {ex.Message}");
            }
        }
        return bytes;
    }

    private static bool SandboxRunning() => Process.GetProcesses()
        .Any(p => p.ProcessName.Contains("Sandbox", StringComparison.OrdinalIgnoreCase) && !p.HasExited);
}
