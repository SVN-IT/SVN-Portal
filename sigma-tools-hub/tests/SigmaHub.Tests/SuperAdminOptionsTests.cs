using SigmaHub.Web.Features.Account;

namespace SigmaHub.Tests;

public class SuperAdminOptionsTests
{
    [Fact]
    public void Empty_or_malformed_entries_are_ignored()
    {
        var options = new SuperAdminOptions
        {
            SuperAdmins =
            [
                new() { EmployeeCode = "", Password = "" },           // the empty entry shipped in appsettings.example.json
                new() { EmployeeCode = "SVN0905", Password = "" },     // empty password never logs in
                new() { EmployeeCode = "", Password = "secret-1" },
                new() { EmployeeCode = "ADMIN", Password = "secret-2" },
                new() { EmployeeCode = " svn 0906 ", Password = "secret-3" },
                new() { EmployeeCode = "SVN0906", Password = "duplicate" },
                new() { EmployeeCode = null, Password = null },
            ],
        };
        var valid = options.ValidEntries();
        Assert.Equal(["SVN0906"], valid.Keys);
        Assert.Equal("secret-3", valid["SVN0906"]);
    }
}
