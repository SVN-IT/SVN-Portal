namespace SigmaHub.Web.Shared;

public static class Text
{
    /// <summary>Null for blank input, otherwise the text cut to <paramref name="max"/> characters.</summary>
    public static string? Clip(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Length <= max ? s : s[..max];
}
