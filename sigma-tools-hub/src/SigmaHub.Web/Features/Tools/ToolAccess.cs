namespace SigmaHub.Web.Features.Tools;

/// <summary>
/// One grant of a tool to a department or an employee (table Hub_ToolAccess, ADR-003).
/// Final visibility = public ∪ department ∪ employee.
/// </summary>
public sealed class ToolAccess
{
    public int Id { get; set; }
    public int ToolId { get; set; }
    public Tool? Tool { get; set; }
    /// <summary><see cref="ToolAccessKinds.Department"/> or <see cref="ToolAccessKinds.Employee"/>.</summary>
    public string Kind { get; set; } = "";
    /// <summary>hr.department id as a string, or an employee code SVN####.</summary>
    public string Value { get; set; } = "";
    /// <summary>Name at grant time, shown when Viindoo no longer has the record (D11).</summary>
    public string Label { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
}

public static class ToolAccessKinds
{
    public const string Department = "department";
    public const string Employee = "employee";
}
