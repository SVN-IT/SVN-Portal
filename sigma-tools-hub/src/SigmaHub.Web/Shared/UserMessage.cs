using Microsoft.Extensions.Localization;

namespace SigmaHub.Web.Shared;

/// <summary>
/// A user-facing message as a resource key plus format arguments (ADR-006). Pure validation code returns these so it
/// stays testable without a localizer; controllers turn them into text of the current culture with <see cref="Text"/>.
/// </summary>
public sealed record UserMessage(string Key, params object[] Args)
{
    public string Text(IStringLocalizer localizer) => localizer[Key, Args].Value;
}
