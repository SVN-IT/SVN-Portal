using SigmaHub.Web.Features.Account;
using SigmaHub.Web.Features.Portal;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Admins;

/// <summary>Body of POST /admin/accounts/api (add an admin, AC-33).</summary>
public sealed class AddAdminRequest
{
    public string? EmployeeCode { get; set; }
    public string? Password { get; set; }

    /// <summary>Format checks only; Viindoo, duplicate and super-admin checks need data and happen in the controller.</summary>
    public (string? Code, UserMessage? Error) Validate()
    {
        if (EmployeeAuth.NormalizeCode(EmployeeCode) is not string code)
            return (null, new("Admins.Err.CodeFormat"));
        if (PasswordRequest.Check(Password) is { } error)
            return (null, error);
        return (code, null);
    }
}

/// <summary>Body of POST /admin/accounts/api/{id}/password (reset another admin's password).</summary>
public sealed class PasswordRequest
{
    public string? Password { get; set; }

    public static UserMessage? Check(string? password) =>
        password == null || password.Length < AdminAuth.MinPasswordLength ? new("Admins.Err.PasswordTooShort", AdminAuth.MinPasswordLength) : null;
}
