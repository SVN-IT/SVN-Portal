using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace SigmaHub.Web.Features.Viindoo;

/// <summary>Viindoo connection (section "Viindoo"), same key shape as toast.</summary>
public sealed class ViindooRpcOptions
{
    public const string Section = "Viindoo";
    public string Url { get; set; } = "";
    public string Db { get; set; } = "";
    public string Login { get; set; } = "";
    public string Password { get; set; } = "";

    public bool IsConfigured => Url.Length > 0 && Db.Length > 0 && Login.Length > 0 && Password.Length > 0;
}

/// <summary>
/// Read-only Viindoo (Odoo 16) client over JSON-RPC: <c>/web/session/authenticate</c> + <c>/web/dataset/call_kw</c>.
/// Trimmed from toast: only <see cref="AllowedMethods"/> can ever be sent, search_read always carries a limit, and there is
/// no write method at all (CLAUDE.md: never write to Viindoo). Registered as a singleton; the named HttpClient keeps the
/// session cookie for the app lifetime and logs in again once when the session expires.
/// </summary>
public sealed class ViindooRpc(IHttpClientFactory httpFactory, IOptionsMonitor<ViindooRpcOptions> options)
{
    public const string HttpClientName = "viindoo-rpc";
    public const int MaxReadIds = 500;

    /// <summary>
    /// Per HTTP request. A hung Viindoo must not hold a page for long: one directory load is at most login + 2 reads,
    /// and the first timeout aborts the load, so a page waits about this long before showing "unavailable" (D2).
    /// </summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The only Odoo methods this app may call.</summary>
    public static readonly IReadOnlySet<string> AllowedMethods = new HashSet<string>(["search_read", "read", "fields_get"]);

    readonly SemaphoreSlim loginLock = new(1, 1);
    volatile bool loggedIn;

    /// <summary>search_read with a mandatory positive limit.</summary>
    public async Task<JsonArray> SearchReadAsync(string model, object[] domain, string[] fields, int limit, int offset = 0, string? order = null)
    {
        if (limit <= 0)
            throw new ArgumentOutOfRangeException(nameof(limit), "search_read phải có limit > 0.");
        object kwargs = order == null ? new { domain, fields, limit, offset } : new { domain, fields, limit, offset, order };
        return await CallKwAsync(model, "search_read", [], kwargs) as JsonArray ?? [];
    }

    /// <summary>read by ids (bounded by the id count, at most <see cref="MaxReadIds"/>).</summary>
    public async Task<JsonArray> ReadAsync(string model, IEnumerable<int> ids, string[] fields)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0)
            return [];
        if (list.Count > MaxReadIds)
            throw new ArgumentOutOfRangeException(nameof(ids), $"read tối đa {MaxReadIds} id mỗi lần.");
        return await CallKwAsync(model, "read", [list, fields], new { }) as JsonArray ?? [];
    }

    async Task<JsonNode?> CallKwAsync(string model, string method, object[] args, object kwargs)
    {
        if (!AllowedMethods.Contains(method))
            throw new InvalidOperationException($"Hub không được gọi {model}.{method} trên Viindoo.");
        var opt = options.CurrentValue;
        if (!opt.IsConfigured)
            throw new InvalidOperationException("Chưa cấu hình kết nối Viindoo (mục Viindoo: Url, Db, Login, Password).");

        for (int attempt = 0; ; attempt++)
        {
            await EnsureLoginAsync(opt);
            var (result, error) = await PostAsync(opt, "/web/dataset/call_kw", new { model, method, args, kwargs });
            if (error == null)
                return result;
            // Expired session: log in again and retry once.
            if (attempt == 0 && error.Contains("Session", StringComparison.OrdinalIgnoreCase))
            {
                loggedIn = false;
                continue;
            }
            throw new InvalidOperationException("Viindoo báo lỗi: " + error);
        }
    }

    async Task EnsureLoginAsync(ViindooRpcOptions opt)
    {
        if (loggedIn)
            return;
        await loginLock.WaitAsync();
        try
        {
            if (loggedIn)
                return;
            var (result, error) = await PostAsync(opt, "/web/session/authenticate", new { db = opt.Db, login = opt.Login, password = opt.Password });
            if (error != null || result?["uid"] is not JsonValue uid || !uid.TryGetValue(out int _))
                throw new InvalidOperationException("Đăng nhập Viindoo không được" + (error != null ? ": " + error : " (sai tài khoản hoặc mật khẩu)."));
            loggedIn = true;
        }
        finally
        {
            loginLock.Release();
        }
    }

    async Task<(JsonNode? Result, string? Error)> PostAsync(ViindooRpcOptions opt, string path, object parameters)
    {
        var http = httpFactory.CreateClient(HttpClientName);
        using var response = await http.PostAsJsonAsync(opt.Url.TrimEnd('/') + path, new { jsonrpc = "2.0", method = "call", @params = parameters });
        if (!response.IsSuccessStatusCode)
            return (null, $"HTTP {(int)response.StatusCode}");
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync());
        if (body?["error"] is JsonNode err)
            return (null, Str(err["data"]?["message"]) is { Length: > 0 } m ? m : Str(err["message"]));
        return (body?["result"], null);
    }

    /// <summary>String field; Odoo returns <c>false</c> for empty fields, which becomes "".</summary>
    public static string Str(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue(out string? s) ? s.Trim() : "";

    /// <summary>Integer field, or null when missing / false.</summary>
    public static int? Int(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue(out int i) ? i : null;

    /// <summary>Many2one field <c>[id, "display name"]</c>, or null when Odoo returns <c>false</c>.</summary>
    public static (int Id, string Name)? Many2One(JsonNode? node) =>
        node is JsonArray { Count: >= 1 } a && Int(a[0]) is int id ? (id, a.Count > 1 ? Str(a[1]) : "") : null;
}
