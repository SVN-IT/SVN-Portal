using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;

namespace SigmaHub.Web.Features.Viindoo;

/// <summary>Viindoo department; <see cref="Name"/> is the full path (complete_name), e.g. "Sản xuất / Line 1".</summary>
public sealed record ViindooDepartment(int Id, string Name);

/// <summary>
/// Departments (hr.department, read-only) keyed by id, cached 1 hour. Used by the admin permission screen (Select2)
/// and by the "no longer on Viindoo" marks (D11).
/// </summary>
public sealed class DepartmentDirectory(ViindooRpc viindoo, IMemoryCache cache, ILogger<DepartmentDirectory> logger)
{
    public const int MaxRecords = 1000;

    readonly CachedDirectory<int, ViindooDepartment> directory = new(cache, logger, "hub-viindoo-departments", "danh sách phòng ban");

    public Task<DirectoryResult<int, ViindooDepartment>> GetAsync() => directory.GetAsync(LoadAsync);

    async Task<IReadOnlyDictionary<int, ViindooDepartment>> LoadAsync() =>
        Build(await viindoo.SearchReadAsync("hr.department", [], ["id", "complete_name"], limit: MaxRecords));

    public static IReadOnlyDictionary<int, ViindooDepartment> Build(JsonArray departments)
    {
        var result = new Dictionary<int, ViindooDepartment>();
        foreach (var d in departments)
        {
            if (ViindooRpc.Int(d?["id"]) is int id)
                result[id] = new ViindooDepartment(id, ViindooRpc.Str(d!["complete_name"]));
        }
        return result;
    }
}
