using SigmaHub.Web.Features.Admins;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Tests;

/// <summary>AdminList.Build (ADR-004, D12, AC-36, AC-39, D11) and AddAdminRequest format checks.</summary>
public class AdminListTests
{
    static readonly DirectoryResult<string, ViindooEmployee> Viindoo = new(true, new Dictionary<string, ViindooEmployee>
    {
        ["SVN0901"] = new("SVN0901", "Super Viindoo", null, null),
        ["SVN0910"] = new("SVN0910", "Tên mới trên Viindoo", null, null),
    });

    static HubAdmin Db(int id, string code, string name = "Tên lúc thêm") =>
        new() { Id = id, EmployeeCode = code, Name = name, CreatedAt = new DateTime(2026, 11, 28), CreatedBy = "SVN0901" };

    [Fact]
    public void Super_admins_first_read_only_then_db_admins()
    {
        var rows = AdminList.Build(["SVN0901"], [Db(2, "SVN0911"), Db(1, "SVN0910")], Viindoo, currentCode: "SVN0910");
        Assert.Equal(["SVN0901", "SVN0910", "SVN0911"], rows.Select(r => r.EmployeeCode));

        var super = rows[0];
        Assert.True(super.IsSuper);
        Assert.Null(super.Id);
        Assert.False(super.CanDelete);           // AC-36
        Assert.False(super.CanResetPassword);    // AC-38
        Assert.Equal(false, super.Orphan);       // never depends on Viindoo (AC-48)
        Assert.Equal("Super Viindoo", super.Name);
    }

    [Fact]
    public void Self_cannot_be_deleted_or_reset_here()
    {
        var rows = AdminList.Build([], [Db(1, "SVN0910"), Db(2, "SVN0911")], Viindoo, currentCode: "SVN0910");
        var self = rows.Single(r => r.EmployeeCode == "SVN0910");
        Assert.True(self.IsSelf);
        Assert.False(self.CanDelete);            // AC-35
        Assert.False(self.CanResetPassword);
        Assert.True(rows.Single(r => r.EmployeeCode == "SVN0911").CanDelete);
    }

    [Fact]
    public void Code_in_config_and_db_shows_one_super_row()
    {
        // AC-39, REQ Q12: the DB record is shadowed, so it cannot be removed from the UI
        var rows = AdminList.Build(["SVN0910"], [Db(1, "SVN0910")], Viindoo, currentCode: null);
        var row = Assert.Single(rows);
        Assert.True(row.IsSuper);
        Assert.Null(row.Id);
        Assert.False(row.CanDelete);
    }

    [Fact]
    public void Db_admins_are_marked_when_gone_from_viindoo_and_unknown_when_unreadable()
    {
        var rows = AdminList.Build([], [Db(1, "SVN0910"), Db(2, "SVN0100", "Người đã nghỉ")], Viindoo, null);
        Assert.Equal(false, rows.Single(r => r.EmployeeCode == "SVN0910").Orphan);
        var gone = rows.Single(r => r.EmployeeCode == "SVN0100");
        Assert.Equal(true, gone.Orphan);         // D11, AC-40
        Assert.Equal("Người đã nghỉ", gone.Name); // stored name when Viindoo no longer has it
        Assert.Equal("Tên mới trên Viindoo", rows.Single(r => r.EmployeeCode == "SVN0910").Name);

        var unknown = AdminList.Build([], [Db(2, "SVN0100")], DirectoryResult<string, ViindooEmployee>.Unavailable, null);
        Assert.Null(unknown.Single().Orphan);    // AC-43: no mark when Viindoo cannot be read
    }

    [Theory]
    [InlineData("SVN0910", "12345678", null)]
    [InlineData("0910", "12345678", null)]
    [InlineData("SVN09", "12345678", "Admins.Err.CodeFormat")]
    [InlineData("SVN0910", "short", "Admins.Err.PasswordTooShort")]
    [InlineData("SVN0910", null, "Admins.Err.PasswordTooShort")]
    public void Add_request_checks_code_and_password(string code, string? password, string? errorKey)
    {
        var (normalized, error) = new AddAdminRequest { EmployeeCode = code, Password = password }.Validate();
        Assert.Equal(errorKey, error?.Key);
        if (errorKey == null)
            Assert.Equal("SVN0910", normalized);
    }
}
