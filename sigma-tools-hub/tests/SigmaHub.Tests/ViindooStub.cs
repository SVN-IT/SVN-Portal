using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Tests;

/// <summary>
/// Fake Viindoo (JSON-RPC) for ViindooRpc. Serves in-memory tags, employees and departments, records every call and
/// any violation of the read-only rules (method outside the whitelist, search_read without a positive limit).
/// Violations are recorded instead of thrown, because the directories swallow exceptions as "unavailable":
/// tests call <see cref="AssertReadOnly"/> to check them.
/// </summary>
public sealed class ViindooStub : HttpMessageHandler
{
    public sealed record Call(string Path, string? Model, string? Method, int? Limit);

    public List<JsonObject> Tags { get; } = [];
    public List<JsonObject> Employees { get; } = [];
    public List<JsonObject> Departments { get; } = [];

    /// <summary>Failure mode: every request answers HTTP 500 (Viindoo down).</summary>
    public bool Failing { get; set; }

    /// <summary>Delay before answering every request (hung Viindoo). Honors the client's cancellation / timeout.</summary>
    public TimeSpan Delay { get; set; }

    /// <summary>Number of next call_kw requests answered with an Odoo "Session expired" error.</summary>
    public int ExpireSessions { get; set; }

    /// <summary>Authenticate answers uid = false (wrong credentials).</summary>
    public bool RejectLogin { get; set; }

    public ConcurrentQueue<Call> Calls { get; } = new();
    public ConcurrentQueue<string> Violations { get; } = new();

    public int CallKwCount(string model) => Calls.Count(c => c.Model == model);

    public void AssertReadOnly() => Assert.Empty(Violations);

    // ---- data builders -------------------------------------------------------------------------------------------

    public ViindooStub Tag(int id, string name)
    {
        Tags.Add(new JsonObject { ["id"] = id, ["name"] = name });
        return this;
    }

    /// <param name="departmentId">null = employee without department (Odoo returns false).</param>
    public ViindooStub Employee(int id, string name, int[] tagIds, int? departmentId = null, string departmentName = "",
        string lastUpdate = "2026-11-01 00:00:00")
    {
        Employees.Add(new JsonObject
        {
            ["id"] = id,
            ["name"] = name,
            ["category_ids"] = new JsonArray(tagIds.Select(t => (JsonNode)t).ToArray()),
            ["department_id"] = departmentId is int d ? new JsonArray(d, departmentName) : false,
            ["__last_update"] = lastUpdate,
        });
        return this;
    }

    public ViindooStub Department(int id, string completeName)
    {
        Departments.Add(new JsonObject { ["id"] = id, ["complete_name"] = completeName });
        return this;
    }

    // ---- HTTP ------------------------------------------------------------------------------------------------------

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        string path = request.RequestUri!.AbsolutePath;
        var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!["params"]!;
        if (Delay > TimeSpan.Zero)
            await Task.Delay(Delay, ct);
        if (Failing)
        {
            Calls.Enqueue(new Call(path, null, null, null));
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        }

        if (path == "/web/session/authenticate")
        {
            Calls.Enqueue(new Call(path, null, null, null));
            return Json(RejectLogin ? """{"result":{"uid":false}}""" : """{"result":{"uid":2}}""");
        }

        string model = body["model"]!.GetValue<string>();
        string method = body["method"]!.GetValue<string>();
        int? limit = body["kwargs"]?["limit"] is JsonValue l && l.TryGetValue(out int li) ? li : null;
        Calls.Enqueue(new Call(path, model, method, limit));

        if (path != "/web/dataset/call_kw")
            Violations.Enqueue($"unexpected path {path}");
        if (!ViindooRpc.AllowedMethods.Contains(method))
            Violations.Enqueue($"write or unknown method {model}.{method}");
        if (method == "search_read" && limit is not > 0)
            Violations.Enqueue($"search_read on {model} without positive limit");

        if (ExpireSessions > 0)
        {
            ExpireSessions--;
            return Json("""{"error":{"message":"Odoo Session Expired","data":{"message":"Session expired"}}}""");
        }

        List<JsonObject> rows = model switch
        {
            "hr.employee.category" => Tags,
            "hr.employee" => Employees,
            "hr.department" => Departments,
            _ => [],
        };
        var result = new JsonArray(rows.Take(limit ?? rows.Count).Select(r => (JsonNode)r.DeepClone()).ToArray());
        return Json(new JsonObject { ["jsonrpc"] = "2.0", ["result"] = result }.ToJsonString());
    }

    static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    // ---- wiring ----------------------------------------------------------------------------------------------------

    /// <summary>App under test with ViindooRpc pointed at this stub.</summary>
    public WebApplicationFactory<Program> Use(WebApplicationFactory<Program> factory, Action<IWebHostBuilder>? extra = null) =>
        factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Viindoo:Url", "http://viindoo.test");
            b.UseSetting("Viindoo:Db", "db");
            b.UseSetting("Viindoo:Login", "u");
            b.UseSetting("Viindoo:Password", "p");
            extra?.Invoke(b);
            b.ConfigureTestServices(s => s.AddHttpClient(ViindooRpc.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => this));
        });

    /// <summary>Standalone ViindooRpc over this stub, for unit tests without the web host.</summary>
    public ViindooRpc CreateRpc(bool configured = true) =>
        new(new Factory(this), new StaticOptions(configured
            ? new ViindooRpcOptions { Url = "http://viindoo.test", Db = "db", Login = "u", Password = "p" }
            : new ViindooRpcOptions()));

    sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    sealed class StaticOptions(ViindooRpcOptions value) : IOptionsMonitor<ViindooRpcOptions>
    {
        public ViindooRpcOptions CurrentValue => value;
        public ViindooRpcOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<ViindooRpcOptions, string?> listener) => null;
    }
}
