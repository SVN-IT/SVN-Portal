namespace SigmaHub.Web.Features.Portal;

public sealed class PortalViewModel
{
    /// <summary>Identified employee, or null (anonymous: only public tools, D2).</summary>
    public CurrentEmployee? Employee { get; init; }
    /// <summary>Visible tools, grouped (AC-6), with names in the current language (ADR-006).</summary>
    public IReadOnlyList<ToolGroup> Groups { get; init; } = [];
    /// <summary>Current UI language is English.</summary>
    public bool English { get; init; }
    /// <summary>Shown when a session exists but Viindoo cannot be read (D2, AC-5).</summary>
    public string? ViindooWarning { get; init; }
    /// <summary>Info message: auto sign-out (AC-13) or revoked code (D11).</summary>
    public string? Notice { get; init; }
    /// <summary>Error under the code input (AC-3).</summary>
    public string? EnterError { get; init; }
    public string? Digits { get; init; }
    /// <summary>Idle timeout rendered for portal.js, so the value lives in one place.</summary>
    public int IdleSeconds { get; init; }

    public int ToolCount => Groups.Sum(g => g.Tools.Count);

    /// <summary>Avatar letter: first letter of the given name (last word of a Vietnamese full name).</summary>
    public string? Initial => Employee?.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?[..1].ToUpperInvariant();
}
