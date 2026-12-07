namespace SigmaHub.Web.Features.Viindoo;

/// <summary>
/// Cached Viindoo data. Unlike toast (which returns an empty list and lets everything through), "could not read Viindoo"
/// is explicit: <see cref="Available"/> = false (D2). An empty read also counts as unavailable (REQ-001 Q11).
/// </summary>
public sealed record DirectoryResult<TKey, TItem>(bool Available, IReadOnlyDictionary<TKey, TItem> Items)
    where TKey : notnull
{
    public static DirectoryResult<TKey, TItem> Unavailable { get; } = new(false, new Dictionary<TKey, TItem>());
}
