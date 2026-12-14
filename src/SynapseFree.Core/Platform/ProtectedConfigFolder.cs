using System.Security.AccessControl;
using System.Security.Principal;

namespace SynapseFree.Core.Platform;

/// <summary>
/// The settings location used while SynapseFree runs with admin rights: %ProgramData%\SynapseFree, writable only by
/// administrators and SYSTEM. In admin mode SynapseFree types keys, text and macros into admin windows, so the
/// bindings that decide what it types must not be editable by programs running without admin rights (which can
/// write anywhere in the user's profile).
/// </summary>
public static class ProtectedConfigFolder
{
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    public static string FolderPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SynapseFree");

    /// <summary>
    /// Creates the folder or resets its permissions (someone else may have created it first, since ProgramData lets
    /// users create folders), then checks the config file in it. A file not owned by administrators or SYSTEM was
    /// written by a non-admin program and is moved aside. Must be called from an elevated process.
    /// </summary>
    /// <returns>A warning for the user if an untrusted file was moved aside, otherwise null.</returns>
    public static string? Secure(string configFileName = "config.json")
    {
        var folder = new DirectoryInfo(FolderPath);
        var security = new DirectorySecurity();
        security.SetOwner(Administrators);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        security.AddAccessRule(new FileSystemAccessRule(Administrators, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(LocalSystem, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
        if (folder.Exists)
            folder.SetAccessControl(security);
        else
            folder.Create(security);

        var file = new FileInfo(Path.Combine(folder.FullName, configFileName));
        if (!file.Exists)
            return null;

        var owner = file.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        if (owner == Administrators || owner == LocalSystem)
        {
            // Trusted file: make sure its own permissions match the folder's (inherited, no extra writers).
            var fileSecurity = new FileSecurity();
            fileSecurity.SetOwner(Administrators);
            fileSecurity.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
            file.SetAccessControl(fileSecurity);
            return null;
        }

        string aside = file.FullName + ".untrusted-" + Guid.NewGuid().ToString("N")[..8];
        file.MoveTo(aside);
        return "The admin-mode settings file had been written by a program without admin rights, so it wasn't used " +
               $"and was renamed to {Path.GetFileName(aside)}.";
    }
}
