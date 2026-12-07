namespace SigmaHub.Web.Features.Admins;

/// <summary>
/// Admin stored in the DB (table Hub_Admin, ADR-004). Super admins come from config and are never stored here (D3).
/// </summary>
public sealed class HubAdmin
{
    public int Id { get; set; }
    /// <summary>SVN#### code, unique.</summary>
    public string EmployeeCode { get; set; } = "";
    /// <summary>Name at the time the admin was added.</summary>
    public string Name { get; set; } = "";
    /// <summary>PasswordHasher&lt;HubAdmin&gt; output (PBKDF2 with salt).</summary>
    public string PasswordHash { get; set; } = "";
    /// <summary>Session stamp: changing it invalidates every existing admin cookie (AC-34).</summary>
    public DateTime PasswordChangedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
}
