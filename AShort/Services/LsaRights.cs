using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace AShort.Services;

/// <summary>
/// Grants a user account a logon right via the local security policy (LSA).
/// This is additive and does not rewrite the policy file, avoiding the
/// fragility of secedit export/import.
/// </summary>
internal static class LsaRights
{
    private const uint POLICY_CREATE_ACCOUNT = 0x00000010;
    private const uint POLICY_LOOKUP_NAMES = 0x00000800;

    [StructLayout(LayoutKind.Sequential)]
    private struct LsaUnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LsaObjectAttributes
    {
        public int Length;
        public IntPtr RootDirectory;
        public IntPtr ObjectName;
        public int Attributes;
        public IntPtr SecurityDescriptor;
        public IntPtr SecurityQualityOfService;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern uint LsaOpenPolicy(
        IntPtr systemName,
        ref LsaObjectAttributes objectAttributes,
        uint desiredAccess,
        out IntPtr policyHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern uint LsaAddAccountRights(
        IntPtr policyHandle,
        byte[] accountSid,
        LsaUnicodeString[] userRights,
        uint countOfRights);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern uint LsaClose(IntPtr policyHandle);

    [DllImport("advapi32.dll")]
    private static extern uint LsaNtStatusToWinError(uint status);

    /// <summary>Adds "SeServiceLogonRight" to the given account.</summary>
    public static void GrantLogonAsService(string account)
    {
        var sid = (SecurityIdentifier)new NTAccount(account).Translate(typeof(SecurityIdentifier));
        var sidBytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(sidBytes, 0);

        const string right = "SeServiceLogonRight";
        var rightPtr = Marshal.StringToHGlobalUni(right);
        try
        {
            var rights = new[]
            {
                new LsaUnicodeString
                {
                    Length = (ushort)(right.Length * 2),
                    MaximumLength = (ushort)((right.Length + 1) * 2),
                    Buffer = rightPtr
                }
            };

            var attrs = new LsaObjectAttributes { Length = Marshal.SizeOf<LsaObjectAttributes>() };

            var status = LsaOpenPolicy(IntPtr.Zero, ref attrs,
                POLICY_CREATE_ACCOUNT | POLICY_LOOKUP_NAMES, out var policy);
            if (status != 0)
                throw new Win32Exception((int)LsaNtStatusToWinError(status));

            try
            {
                status = LsaAddAccountRights(policy, sidBytes, rights, 1);
                if (status != 0)
                    throw new Win32Exception((int)LsaNtStatusToWinError(status));
            }
            finally
            {
                LsaClose(policy);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(rightPtr);
        }
    }
}
