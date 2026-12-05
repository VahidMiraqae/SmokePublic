using System.Runtime.InteropServices;
using System.Text;

namespace Smoke.Sync;

public sealed record GitHubCredential(string Target, string User, string Secret);

/// <summary>Reads the GitHub logins stored in Windows Credential Manager (written by Git Credential Manager, GitHub CLI and Visual Studio).</summary>
internal static class WindowsCredentials
{
    private const int ErrorNotFound = 1168;

    [DllImport("advapi32.dll", EntryPoint = "CredEnumerateW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredEnumerate(string? filter, int flags, out int count, out IntPtr credentials);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern void CredFree(IntPtr buffer);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public int Flags;
        public int Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public long LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    /// <summary>Every credential whose target mentions github.com, with its user name and token.</summary>
    public static List<GitHubCredential> GitHub()
    {
        var result = new List<GitHubCredential>();
        if (!CredEnumerate(null, 0, out var count, out var list))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == ErrorNotFound) return result;
            throw new InvalidOperationException($"Windows Credential Manager could not be read (error {error}).");
        }

        try
        {
            for (var i = 0; i < count; i++)
            {
                var cred = Marshal.PtrToStructure<NativeCredential>(Marshal.ReadIntPtr(list, i * IntPtr.Size));
                var target = Marshal.PtrToStringUni(cred.TargetName) ?? string.Empty;
                if (!target.Contains("github.com", StringComparison.OrdinalIgnoreCase)) continue;
                var user = cred.UserName == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUni(cred.UserName) ?? string.Empty;
                var secret = Decode(cred.CredentialBlob, cred.CredentialBlobSize);
                if (secret.Length > 0) result.Add(new GitHubCredential(target, user, secret));
            }
        }
        finally { CredFree(list); }
        return result;
    }

    /// <summary>Tokens are stored as UTF-16 by some writers and UTF-8 by others. A token is printable text, so the decoding that gives printable text wins.</summary>
    private static string Decode(IntPtr blob, int size)
    {
        if (blob == IntPtr.Zero || size <= 0) return string.Empty;
        var bytes = new byte[size];
        Marshal.Copy(blob, bytes, 0, size);
        foreach (var text in new[] { Encoding.Unicode.GetString(bytes), Encoding.UTF8.GetString(bytes) })
        {
            var trimmed = text.TrimEnd('\0');
            if (trimmed.Length > 0 && trimmed.All(c => c > ' ' && c < '\u007f')) return trimmed;
        }
        return string.Empty;
    }
}
