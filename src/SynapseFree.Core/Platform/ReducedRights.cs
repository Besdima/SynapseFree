using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace SynapseFree.Core.Platform;

/// <summary>
/// Runs file operations in places the user controls (their profile, a file they pick) without admin rights, even
/// when SynapseFree itself runs as administrator. The work runs impersonating a restricted copy of the process token:
/// the Administrators group is disabled (deny-only) and every privilege is removed. A junction, symbolic link or hard
/// link planted by another program then can't redirect the operation anywhere the user couldn't already write, so it
/// gains nothing. Without admin rights the action simply runs.
/// </summary>
public static class ReducedRights
{
    private const uint TOKEN_DUPLICATE = 0x0002;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint TOKEN_ASSIGN_PRIMARY = 0x0001;
    private const uint DISABLE_MAX_PRIVILEGE = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct SID_AND_ATTRIBUTES
    {
        public IntPtr Sid;
        public uint Attributes;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint desiredAccess, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateRestrictedToken(SafeAccessTokenHandle existingToken, uint flags,
        uint disableSidCount, SID_AND_ATTRIBUTES[] sidsToDisable, uint deletePrivilegeCount, IntPtr privilegesToDelete,
        uint restrictedSidCount, IntPtr sidsToRestrict, out SafeAccessTokenHandle newToken);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    public static void Run(Action action) => Run<object?>(() =>
    {
        action();
        return null;
    });

    public static T Run<T>(Func<T> action) =>
        StartupManager.IsProcessElevated() ? RunRestricted(action) : action();

    /// <summary>Always uses the restricted token (also usable without admin rights, for tests).</summary>
    internal static T RunRestricted<T>(Func<T> action)
    {
        using var token = CreateRestrictedProcessToken();
        return WindowsIdentity.RunImpersonated(token, action);
    }

    private static SafeAccessTokenHandle CreateRestrictedProcessToken()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_DUPLICATE | TOKEN_QUERY | TOKEN_ASSIGN_PRIMARY, out var processToken))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Couldn't open the process token.");
        using (processToken)
        {
            var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            byte[] sidBytes = new byte[administrators.BinaryLength];
            administrators.GetBinaryForm(sidBytes, 0);
            var pinned = GCHandle.Alloc(sidBytes, GCHandleType.Pinned);
            try
            {
                var disable = new[] { new SID_AND_ATTRIBUTES { Sid = pinned.AddrOfPinnedObject() } };
                if (!CreateRestrictedToken(processToken, DISABLE_MAX_PRIVILEGE, 1, disable, 0, IntPtr.Zero, 0, IntPtr.Zero,
                        out var restricted))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Couldn't create a reduced-rights token.");
                return restricted;
            }
            finally
            {
                pinned.Free();
            }
        }
    }
}
