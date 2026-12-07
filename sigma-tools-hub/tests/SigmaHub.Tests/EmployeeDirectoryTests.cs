using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Tests;

/// <summary>EmployeeDirectory / DepartmentDirectory: toast code rules (D15, AC-12), department, Available flag (D2), cache.</summary>
public class EmployeeDirectoryTests(HubFactory factory) : IClassFixture<HubFactory>
{
    sealed class FakeClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);
    }

    static (EmployeeDirectory Employees, DepartmentDirectory Departments, FakeClock Clock) Create(ViindooStub stub)
    {
        var clock = new FakeClock();
        var cache = new MemoryCache(new MemoryCacheOptions { Clock = clock });
        var rpc = stub.CreateRpc();
        return (new EmployeeDirectory(rpc, cache, NullLogger<EmployeeDirectory>.Instance),
            new DepartmentDirectory(rpc, cache, NullLogger<DepartmentDirectory>.Instance), clock);
    }

    [Theory]
    [InlineData("SVN0902", "SVN0902")]
    [InlineData("SVN 0886", "SVN0886")]
    [InlineData(" svn 08 86 ", "SVN0886")]
    [InlineData("SVN\t0001", "SVN0001")]
    [InlineData("061", null)]
    [InlineData("SVN 00892", null)]
    [InlineData("SVN089", null)]
    [InlineData("SVN08A2", null)]
    [InlineData("HR Staff", null)]
    [InlineData("XVN0902", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Tag_to_code_follows_toast_rule(string? tag, string? expected) =>
        Assert.Equal(expected, EmployeeDirectory.TagToCode(tag));

    [Fact]
    public void Build_maps_codes_with_department_and_skips_bad_tags()
    {
        var stub = new ViindooStub()
            .Tag(1, "SVN 0902").Tag(2, "HR Staff").Tag(3, "SVN0903")
            .Employee(10, "An", [1, 2], departmentId: 5, departmentName: "Sản xuất / Line 1")
            .Employee(11, "Bình", [3])
            .Employee(12, "Không thẻ", [])
            .Employee(13, "Thẻ sai", [2]);

        var map = EmployeeDirectory.Build(Arr(stub.Tags), Arr(stub.Employees));

        Assert.Equal(["SVN0902", "SVN0903"], map.Keys.Order());
        Assert.Equal(new ViindooEmployee("SVN0902", "An", 5, "Sản xuất / Line 1"), map["SVN0902"]);
        // Department null on Viindoo (about 11% of active employees, T-003)
        Assert.Equal(new ViindooEmployee("SVN0903", "Bình", null, null), map["SVN0903"]);
    }

    [Fact]
    public void Duplicate_code_takes_latest_update_then_smallest_id()
    {
        var stub = new ViindooStub()
            .Tag(1, "SVN0892").Tag(2, "SVN0893")
            // SVN0892: id 21 updated later wins over 20
            .Employee(20, "Cũ", [1], lastUpdate: "2026-10-01 08:00:00")
            .Employee(21, "Mới", [1], lastUpdate: "2026-11-01 08:00:00")
            // SVN0893: same timestamp, smallest id wins regardless of order
            .Employee(31, "Id lớn", [2], lastUpdate: "2026-11-01 08:00:00")
            .Employee(30, "Id nhỏ", [2], lastUpdate: "2026-11-01 08:00:00");

        var map = EmployeeDirectory.Build(Arr(stub.Tags), Arr(stub.Employees));

        Assert.Equal("Mới", map["SVN0892"].Name);
        Assert.Equal("Id nhỏ", map["SVN0893"].Name);
    }

    [Fact]
    public async Task Reads_with_limits_and_only_read_methods()
    {
        var stub = new ViindooStub().Tag(1, "SVN0001").Employee(1, "A", [1]).Department(1, "D");
        var (employees, departments, _) = Create(stub);

        var result = await employees.GetAsync();
        await departments.GetAsync();

        Assert.True(result.Available);
        Assert.Equal(EmployeeDirectory.MaxRecords, stub.Calls.Single(c => c.Model == "hr.employee").Limit);
        Assert.Equal(EmployeeDirectory.MaxRecords, stub.Calls.Single(c => c.Model == "hr.employee.category").Limit);
        Assert.Equal(DepartmentDirectory.MaxRecords, stub.Calls.Single(c => c.Model == "hr.department").Limit);
        stub.AssertReadOnly();
    }

    [Fact]
    public async Task Viindoo_down_is_unavailable_not_empty_and_retried_after_one_minute()
    {
        var stub = new ViindooStub { Failing = true }.Tag(1, "SVN0001").Employee(1, "A", [1]);
        var (employees, _, clock) = Create(stub);

        var down = await employees.GetAsync();
        Assert.False(down.Available);
        Assert.Empty(down.Items);
        Assert.Equal((null, false), await employees.FindAsync("SVN0001"));

        // Still inside the 1 minute retry window: no new request
        int calls = stub.Calls.Count;
        clock.UtcNow = clock.UtcNow.AddSeconds(59);
        Assert.False((await employees.GetAsync()).Available);
        Assert.Equal(calls, stub.Calls.Count);

        stub.Failing = false;
        clock.UtcNow = clock.UtcNow.AddSeconds(2);
        var (employee, available) = await employees.FindAsync("SVN0001");
        Assert.True(available);
        Assert.Equal("A", employee?.Name);
    }

    [Fact]
    public async Task Empty_read_is_unavailable_and_retried_after_one_minute()
    {
        // REQ-001 Q11: Viindoo answering "no rows" is not trusted.
        var stub = new ViindooStub();
        var (employees, departments, clock) = Create(stub);
        Assert.False((await employees.GetAsync()).Available);
        Assert.Equal((null, false), await employees.FindAsync("SVN0001"));
        Assert.False((await departments.GetAsync()).Available);

        stub.Tag(1, "SVN0001").Employee(1, "A", [1]);
        clock.UtcNow = clock.UtcNow.AddSeconds(61);
        Assert.True((await employees.GetAsync()).Available);
    }

    [Fact]
    public async Task Tags_without_any_valid_employee_are_unavailable()
    {
        // Rows came back but none maps to a valid SVN code: same as empty.
        var (employees, _, _) = Create(new ViindooStub().Tag(1, "HR Staff").Employee(1, "A", [1]));
        Assert.False((await employees.GetAsync()).Available);
    }

    [Fact]
    public async Task Cache_lasts_one_hour()
    {
        var stub = new ViindooStub().Tag(1, "SVN0001").Employee(1, "A", [1]);
        var (employees, _, clock) = Create(stub);

        await employees.GetAsync();
        stub.Employee(2, "B", [1], lastUpdate: "2026-12-01 00:00:00");
        clock.UtcNow = clock.UtcNow.AddMinutes(59);
        Assert.Equal("A", (await employees.FindAsync("SVN0001")).Employee?.Name);
        Assert.Equal(1, stub.CallKwCount("hr.employee"));

        clock.UtcNow = clock.UtcNow.AddMinutes(2);
        Assert.Equal("B", (await employees.FindAsync("SVN0001")).Employee?.Name);
        Assert.Equal(2, stub.CallKwCount("hr.employee"));
    }

    [Fact]
    public async Task Concurrent_callers_share_one_load()
    {
        var stub = new ViindooStub().Tag(1, "SVN0001").Employee(1, "A", [1]);
        var (employees, _, _) = Create(stub);
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => employees.GetAsync()));
        Assert.Equal(1, stub.CallKwCount("hr.employee"));
    }

    [Fact]
    public async Task Departments_are_keyed_by_id_with_complete_name()
    {
        var stub = new ViindooStub().Department(5, "Sản xuất / Line 1").Department(6, "Kho");
        var (_, departments, _) = Create(stub);
        var result = await departments.GetAsync();
        Assert.True(result.Available);
        Assert.Equal("Sản xuất / Line 1", result.Items[5].Name);
        Assert.Equal(2, result.Items.Count);
    }

    [Fact]
    public async Task Departments_unavailable_when_viindoo_down()
    {
        var (_, departments, _) = Create(new ViindooStub { Failing = true });
        Assert.False((await departments.GetAsync()).Available);
    }

    [Fact]
    public async Task App_keeps_working_when_viindoo_down_or_not_configured()
    {
        // Not configured (HubFactory leaves Viindoo keys empty): directory says unavailable, pages still render.
        using (var scope = factory.Services.CreateScope())
            Assert.False((await scope.ServiceProvider.GetRequiredService<EmployeeDirectory>().GetAsync()).Available);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/")).StatusCode);

        var stub = new ViindooStub { Failing = true };
        using var app = stub.Use(factory);
        Assert.False((await app.Services.GetRequiredService<EmployeeDirectory>().GetAsync()).Available);
        Assert.False((await app.Services.GetRequiredService<DepartmentDirectory>().GetAsync()).Available);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await app.CreateClient().GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task App_wiring_reads_through_stub()
    {
        var stub = new ViindooStub().Tag(1, "SVN 0902").Employee(1, "An", [1], 5, "Line 1").Department(5, "Line 1");
        using var app = stub.Use(factory);
        var (employee, available) = await app.Services.GetRequiredService<EmployeeDirectory>().FindAsync("SVN0902");
        Assert.True(available);
        Assert.Equal(new ViindooEmployee("SVN0902", "An", 5, "Line 1"), employee);
        stub.AssertReadOnly();
    }

    static JsonArray Arr(IEnumerable<JsonObject> rows) => new(rows.Select(r => (JsonNode)r.DeepClone()).ToArray());
}
