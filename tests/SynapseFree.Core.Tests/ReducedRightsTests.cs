using System.Security.Principal;
using SynapseFree.Core.Platform;

namespace SynapseFree.Core.Tests;

public class ReducedRightsTests
{
    [Fact]
    public void RestrictedToken_DropsAdministratorsAndPrivileges_ButKeepsUserFileAccess()
    {
        string file = Path.Combine(Path.GetTempPath(), "SynapseFreeReduced_" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            var result = ReducedRights.RunRestricted(() =>
            {
                using var identity = WindowsIdentity.GetCurrent();
                bool admin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                bool impersonating = identity.ImpersonationLevel != TokenImpersonationLevel.None;
                File.WriteAllText(file, "written with reduced rights");
                return (admin, impersonating);
            });

            Assert.False(result.admin);
            Assert.True(result.impersonating);
            Assert.Equal("written with reduced rights", File.ReadAllText(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Run_ReturnsTheActionsValue() => Assert.Equal(42, ReducedRights.Run(() => 42));
}
