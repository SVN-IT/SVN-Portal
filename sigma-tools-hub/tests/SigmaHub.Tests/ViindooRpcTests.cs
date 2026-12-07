using System.Reflection;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Tests;

/// <summary>ViindooRpc stays read-only (conventions section 8) and handles login / session expiry like toast.</summary>
public class ViindooRpcTests
{
    [Fact]
    public void Only_read_methods_are_allowed()
    {
        Assert.Equal(["fields_get", "read", "search_read"], ViindooRpc.AllowedMethods.Order());
    }

    [Fact]
    public void Public_api_has_no_write_method()
    {
        string[] forbidden = ["write", "create", "unlink", "button", "action", "push", "update", "delete"];
        var names = typeof(ViindooRpc).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(m => m.Name.ToLowerInvariant());
        Assert.DoesNotContain(names, n => forbidden.Any(n.Contains));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Search_read_without_limit_throws_before_any_request(int limit)
    {
        var stub = new ViindooStub();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => stub.CreateRpc().SearchReadAsync("hr.employee", [], ["id"], limit));
        Assert.Empty(stub.Calls);
    }

    [Fact]
    public async Task Read_more_than_500_ids_throws()
    {
        var stub = new ViindooStub();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            stub.CreateRpc().ReadAsync("hr.employee", Enumerable.Range(1, ViindooRpc.MaxReadIds + 1), ["id"]));
        Assert.Empty(stub.Calls);
    }

    [Fact]
    public async Task Missing_config_throws_without_request()
    {
        var stub = new ViindooStub();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => stub.CreateRpc(configured: false).SearchReadAsync("hr.employee", [], ["id"], 1));
        Assert.Contains("Chưa cấu hình", ex.Message);
        Assert.Empty(stub.Calls);
    }

    [Fact]
    public async Task Logs_in_once_and_sends_limit()
    {
        var stub = new ViindooStub().Department(1, "A").Department(2, "B");
        var rpc = stub.CreateRpc();
        var rows = await rpc.SearchReadAsync("hr.department", [], ["id", "complete_name"], limit: 1);
        await rpc.SearchReadAsync("hr.department", [], ["id"], limit: 10);

        Assert.Single(rows);
        Assert.Equal(1, stub.Calls.Count(c => c.Path == "/web/session/authenticate"));
        Assert.Equal([1, 10], stub.Calls.Where(c => c.Model != null).Select(c => c.Limit!.Value));
        stub.AssertReadOnly();
    }

    [Fact]
    public async Task Expired_session_logs_in_again_and_retries_once()
    {
        var stub = new ViindooStub { ExpireSessions = 1 }.Department(1, "A");
        var rows = await stub.CreateRpc().SearchReadAsync("hr.department", [], ["id"], limit: 5);
        Assert.Single(rows);
        Assert.Equal(2, stub.Calls.Count(c => c.Path == "/web/session/authenticate"));
    }

    [Fact]
    public async Task Rejected_login_and_http_errors_throw()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ViindooStub { RejectLogin = true }.CreateRpc().SearchReadAsync("hr.department", [], ["id"], 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ViindooStub { Failing = true }.CreateRpc().SearchReadAsync("hr.department", [], ["id"], 1));
    }

    [Fact]
    public void Field_helpers_handle_odoo_false()
    {
        var row = System.Text.Json.Nodes.JsonNode.Parse("""{"a":false,"b":" x ","c":[7,"Dept"],"d":false,"e":3}""")!;
        Assert.Equal("", ViindooRpc.Str(row["a"]));
        Assert.Equal("x", ViindooRpc.Str(row["b"]));
        Assert.Equal((7, "Dept"), ViindooRpc.Many2One(row["c"]));
        Assert.Null(ViindooRpc.Many2One(row["d"]));
        Assert.Equal(3, ViindooRpc.Int(row["e"]));
        Assert.Null(ViindooRpc.Int(row["a"]));
    }
}
