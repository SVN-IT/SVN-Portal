using SigmaHub.Web.Features.Tools;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Tests;

/// <summary>AccessCheck.Mark (D11, AC-40, AC-43): true / false / null, and ToolAccessRequest.Plan (AC-32, AC-42, REQ Q9).</summary>
public class AccessCheckTests
{
    static readonly DirectoryResult<string, ViindooEmployee> Employees = new(true, new Dictionary<string, ViindooEmployee>
    {
        ["SVN0902"] = new("SVN0902", "An", 5, "Line 1"),
        ["SVN0903"] = new("SVN0903", "Bình", null, null),
    });
    static readonly DirectoryResult<int, ViindooDepartment> Departments = new(true, new Dictionary<int, ViindooDepartment>
    {
        [5] = new(5, "Sản xuất / Line 1"),
        [6] = new(6, "Kho"),
    });
    static readonly DirectoryResult<string, ViindooEmployee> NoEmployees = DirectoryResult<string, ViindooEmployee>.Unavailable;
    static readonly DirectoryResult<int, ViindooDepartment> NoDepartments = DirectoryResult<int, ViindooDepartment>.Unavailable;

    static ToolAccess A(string kind, string value, string label = "x") => new() { Kind = kind, Value = value, Label = label };

    [Theory]
    [InlineData(ToolAccessKinds.Employee, "SVN0902", false)]
    [InlineData(ToolAccessKinds.Employee, "SVN0100", true)]
    [InlineData(ToolAccessKinds.Department, "5", false)]
    [InlineData(ToolAccessKinds.Department, "50", true)]
    [InlineData(ToolAccessKinds.Department, "abc", true)]
    [InlineData("role", "x", true)]
    public void Mark_when_viindoo_is_readable(string kind, string value, bool orphan) =>
        Assert.Equal(orphan, AccessCheck.IsOrphan(kind, value, Employees, Departments));

    [Fact]
    public void Mark_is_null_when_the_needed_directory_is_unavailable()
    {
        Assert.Null(AccessCheck.IsOrphan(ToolAccessKinds.Employee, "SVN0100", NoEmployees, Departments));
        Assert.Null(AccessCheck.IsOrphan(ToolAccessKinds.Department, "50", Employees, NoDepartments));
        // The other kind is still judged with its own directory
        Assert.Equal(true, AccessCheck.IsOrphan(ToolAccessKinds.Department, "50", NoEmployees, Departments));
    }

    [Fact]
    public void Count_orphans_is_null_when_any_mark_is_unknown()
    {
        var marked = AccessCheck.Mark([A(ToolAccessKinds.Employee, "SVN0100"), A(ToolAccessKinds.Department, "5")], Employees, Departments);
        Assert.Equal(1, AccessCheck.CountOrphans(marked));
        Assert.Null(AccessCheck.CountOrphans(AccessCheck.Mark([A(ToolAccessKinds.Employee, "SVN0100")], NoEmployees, Departments)));
        Assert.Equal(0, AccessCheck.CountOrphans([]));
    }

    // ---- Plan ------------------------------------------------------------------------------------------------------

    static ToolAccessRequest R(int[]? depts = null, string[]? emps = null, bool isPublic = false) =>
        new() { IsPublic = isPublic, Departments = depts?.ToList(), Employees = emps?.ToList() };

    [Fact]
    public void Plan_adds_new_entries_with_viindoo_labels_and_normalized_codes()
    {
        var (grants, error) = R([5, 5], ["0902", "svn 0902", "SVN0903"]).Plan([], Employees, Departments);
        Assert.Null(error);
        Assert.Equal(
            [("department", "5", "Sản xuất / Line 1", true), ("employee", "SVN0902", "An", true), ("employee", "SVN0903", "Bình", true)],
            grants!.Select(g => (g.Kind, g.Value, g.Label, g.IsNew)));
    }

    [Theory]
    [InlineData("SVN0100", "không tồn tại hoặc không còn làm việc")]
    [InlineData("12a4", "không đúng dạng")]
    public void Plan_refuses_unknown_or_malformed_new_codes(string code, string message)
    {
        var (grants, error) = R(emps: [code]).Plan([], Employees, Departments);
        Assert.Null(grants);
        Assert.Contains(message, Res.Vi(error!));
    }

    [Fact]
    public void Plan_refuses_unknown_new_department()
    {
        var (_, error) = R([99]).Plan([], Employees, Departments);
        Assert.Contains("#99", Res.Vi(error!));
    }

    [Fact]
    public void Plan_keeps_existing_orphans_unchecked()
    {
        // REQ Q9: old entries no longer on Viindoo can be saved again until an admin removes them (AC-42)
        var existing = new[] { A(ToolAccessKinds.Employee, "SVN0100", "Người đã nghỉ"), A(ToolAccessKinds.Department, "50", "Phòng cũ") };
        var (grants, error) = R([50], ["SVN0100"]).Plan(existing, Employees, Departments);
        Assert.Null(error);
        Assert.All(grants!, g => Assert.False(g.IsNew));
        Assert.Equal(["Phòng cũ", "Người đã nghỉ"], grants!.Select(g => g.Label));
    }

    [Fact]
    public void Plan_when_viindoo_is_down_keeps_or_removes_but_refuses_new()
    {
        var existing = new[] { A(ToolAccessKinds.Employee, "SVN0902", "An"), A(ToolAccessKinds.Department, "5", "L1") };
        var (kept, keptError) = R([5], []).Plan(existing, NoEmployees, NoDepartments);
        Assert.Null(keptError);
        Assert.Single(kept!);

        Assert.Contains("Không kiểm tra được Viindoo", Res.Vi(R(emps: ["SVN0903"]).Plan(existing, NoEmployees, NoDepartments).Error!));
        Assert.Contains("Không kiểm tra được Viindoo", Res.Vi(R([6]).Plan(existing, NoEmployees, NoDepartments).Error!));
    }

    [Fact]
    public void Plan_limits_the_number_of_entries()
    {
        var req = R(Enumerable.Range(1, ToolAccessRequest.MaxEntries + 1).ToArray());
        Assert.Contains("Tối đa", Res.Vi(req.Plan([], Employees, Departments).Error!));
    }
}
