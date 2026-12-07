using Microsoft.Playwright;
using SigmaHub.E2E.Infrastructure;
using SigmaHub.Web.Features.Tools;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>
/// T-108 permission editor in a real browser (AC-27..32, AC-40..44): badges, modal, Select2, codes, orphans,
/// and the resulting portal visibility. Super admin comes from in-memory test settings only (D28).
/// </summary>
[Trait("Category", "E2E")]
public sealed class AdminAccessE2ETests : IClassFixture<E2EFixture>, IAsyncLifetime
{
    readonly E2EFixture fx;
    IBrowserContext ctx = null!;
    IPage page = null!;
    Tool publicTool = null!, unassignedTool = null!, orphanTool = null!, bothTool = null!, inactiveTool = null!;
    // Ids are assigned by EF on SaveChanges, after the seed callback returns.
    int publicId => publicTool.Id;
    int unassignedId => unassignedTool.Id;
    int orphanId => orphanTool.Id;
    int bothId => bothTool.Id;
    int inactiveId => inactiveTool.Id;

    public AdminAccessE2ETests(E2EFixture fixture) => fx = fixture;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null) return;
        fx.ResetViindoo();
        fx.Seed(s =>
        {
            publicTool = s.Add("Công khai", "Văn phòng", 1, isPublic: true);
            unassignedTool = s.Add("Chưa gán", "Văn phòng", 2, isPublic: false);
            orphanTool = s.Dept("Có người cũ", 10, "Sản xuất", 3);
            E2EFixture.SeedBuilder.WithAccess(orphanTool, ToolAccessKinds.Employee, "SVN0100"); // left Viindoo
            E2EFixture.SeedBuilder.WithAccess(orphanTool, ToolAccessKinds.Employee, "SVN0902");
            bothTool = s.Dept("Hai nguồn", 10, "Sản xuất", 4);
            E2EFixture.SeedBuilder.WithAccess(bothTool, ToolAccessKinds.Employee, "SVN0902");
            inactiveTool = s.Add("Tắt chưa gán", null, 5, isPublic: false, active: false);
        });
        ctx = await fx.NewContextAsync();
        page = await ctx.NewPageAsync();
        await AdminLogin.GoAsync(page, fx.BaseUrl);
    }

    public async Task DisposeAsync()
    {
        if (ctx != null) await ctx.CloseAsync();
    }

    ILocator Row(int id) => page.Locator($"#tl-tbody tr[data-id='{id}']");

    async Task OpenAccessAsync(int id)
    {
        await Row(id).Locator("button[data-action='access']").ClickAsync();
        await Expect(page.Locator("#tl-access-modal")).ToBeVisibleAsync();
    }

    static async Task<IReadOnlyList<string>> NamesAsync(IPage p) => await p.Locator(".hub-tile-name").AllInnerTextsAsync();

    // ---- list badges and the D14 note ------------------------------------------------------------------------------

    [BrowserFact] // AC-31, AC-40, AC-43, AC-44, D11
    public async Task List_shows_access_badges_unassigned_orphans_and_the_d14_note()
    {
        await Expect(Row(publicId).Locator("[data-flag]")).ToHaveCountAsync(0);
        await Expect(Row(publicId)).ToContainTextAsync("Công khai");

        await Expect(Row(unassignedId).Locator("[data-flag=unassigned]")).ToHaveTextAsync("Chưa gán cho ai");
        await Expect(Row(inactiveId).Locator("[data-flag=unassigned]")).ToBeVisibleAsync(); // Q8: even when inactive
        await Expect(Row(orphanId).Locator("[data-flag=orphans]")).ToHaveTextAsync("1 quyền không còn trên Viindoo");
        await Expect(Row(orphanId)).ToContainTextAsync("1 phòng ban");
        await Expect(Row(orphanId)).ToContainTextAsync("2 mã NV");
        await Expect(page.Locator("#tl-viindoo-warning")).ToBeHiddenAsync();

        await Expect(page.Locator("#tl-d14")).ToHaveCountAsync(0);
        await OpenAccessAsync(orphanId);
        await Expect(page.Locator("#tl-access-modal [role=note]")).ToHaveCountAsync(0); // info notes removed at the user's request
        // Tech Lead decision: the public switch lives only in the permission modal, not in the add/edit modal.
        await Expect(page.Locator("#tl-access-public")).ToBeVisibleAsync();
        await Expect(page.Locator("#tl-modal #tl-access-public")).ToHaveCountAsync(0);
        await Expect(page.Locator("#tl-modal")).ToContainTextAsync("Icon");
    }

    // ---- permission modal -------------------------------------------------------------------------------------------

    [BrowserFact] // AC-40, AC-42, D10: departments come from Viindoo; old values stay but are removable
    public async Task Modal_lists_select2_departments_and_marks_orphan_employees()
    {
        await OpenAccessAsync(orphanId);
        await Expect(page.Locator("#tl-access-title")).ToContainTextAsync("Có người cũ");
        await Expect(page.Locator("#tl-access-public")).Not.ToBeCheckedAsync();
        await Expect(page.Locator("#tl-access-modal .select2-selection")).ToBeVisibleAsync();
        await Expect(page.Locator("#tl-access-modal .select2-selection")).ToContainTextAsync("Sản xuất");

        var employee = page.Locator("#tl-access-employees li", new() { HasTextString = "SVN0902" });
        await Expect(employee).ToBeVisibleAsync();
        await Expect(employee.Locator(".badge")).ToHaveCountAsync(0);
        var gone = page.Locator("#tl-access-employees li", new() { HasTextString = "SVN0100" });
        await Expect(gone).ToContainTextAsync("Không còn trên Viindoo");
        await Expect(gone.Locator("button")).ToHaveAttributeAsync("aria-label", "Gỡ SVN0100");

        await gone.Locator("button").ClickAsync();
        await Expect(page.Locator("#tl-access-employees li", new() { HasTextString = "SVN0100" })).ToHaveCountAsync(0);
        await page.ClickAsync("#tl-access-save");
        await Expect(page.Locator("#tl-access-modal")).ToBeHiddenAsync();
        await Expect(Row(orphanId).Locator("[data-flag=orphans]")).ToHaveCountAsync(0);
        await Expect(Row(orphanId)).ToContainTextAsync("1 mã NV");
    }

    [BrowserFact] // AC-27..30, AC-32: add code, toggle public, save and check the portal in other sessions
    public async Task Adding_a_code_and_public_flag_makes_the_tool_visible_to_the_right_people()
    {
        await OpenAccessAsync(unassignedId);

        await page.FillAsync("#tl-access-code", "abc");
        await page.ClickAsync("#tl-access-add");
        await Expect(page.Locator("#tl-access-code-error")).ToHaveTextAsync("Mã phải gồm đúng 4 chữ số.");
        await page.FillAsync("#tl-access-code", "0100");
        await page.ClickAsync("#tl-access-add");
        await Expect(page.Locator("#tl-access-code-error")).ToHaveTextAsync("Mã SVN0100 không tồn tại hoặc không còn làm việc trên Viindoo.");
        await Expect(page.Locator("#tl-access-employees li")).ToHaveCountAsync(0);

        await page.FillAsync("#tl-access-code", "0902");
        await page.ClickAsync("#tl-access-add");
        await Expect(page.Locator("#tl-access-employees li")).ToContainTextAsync("SVN0902");
        await page.Locator("#tl-access-public").CheckAsync();
        await page.ClickAsync("#tl-access-save");
        await Expect(page.Locator("#tl-access-modal")).ToBeHiddenAsync();
        await Expect(Row(unassignedId)).ToContainTextAsync("Công khai");
        await Expect(Row(unassignedId)).ToContainTextAsync("1 mã NV");
        await Expect(Row(unassignedId).Locator("[data-flag=unassigned]")).ToHaveCountAsync(0);

        await using var anonymous = await fx.NewContextAsync();
        var anonymousPage = await anonymous.NewPageAsync();
        await anonymousPage.GotoAsync(fx.BaseUrl + "/");
        Assert.Contains("Chưa gán", await NamesAsync(anonymousPage));

        await using var employee = await fx.NewContextAsync();
        var emp = await employee.NewPageAsync();
        await emp.GotoAsync(fx.BaseUrl + "/");
        await emp.FillAsync("#pt-digits", "0902");
        await emp.ClickAsync("#pt-enter button[type=submit]");
        await Expect(emp.Locator("#pt-who")).ToBeVisibleAsync();
        Assert.Single((await NamesAsync(emp)).Where(n => n == "Chưa gán"));

        await using var other = await fx.NewContextAsync();
        var otherPage = await other.NewPageAsync();
        await otherPage.GotoAsync(fx.BaseUrl + "/");
        await otherPage.FillAsync("#pt-digits", "0903");
        await otherPage.ClickAsync("#pt-enter button[type=submit]");
        await Expect(otherPage.Locator("#pt-who")).ToBeVisibleAsync();
        Assert.Single((await NamesAsync(otherPage)).Where(n => n == "Chưa gán")); // public grant still shows once
    }

    [BrowserFact] // AC-45: logout clears the admin cookie in this browser and /admin/tools asks for login again
    public async Task Logging_out_returns_to_login_and_protects_the_admin_page()
    {
        await page.Locator("form[action$='/admin/account/logout'] button").ClickAsync();
        await Expect(page.Locator("#ac-code")).ToBeVisibleAsync();
        Assert.Contains("/admin/account/login", page.Url);

        await page.GotoAsync(fx.BaseUrl + "/admin/tools");
        await Expect(page.Locator("#ac-code")).ToBeVisibleAsync();
        await Expect(page.Locator("#tl-page")).ToHaveCountAsync(0);
    }

    [BrowserFact] // AC-28, D10: selecting a department in Select2; parent does not include children
    public async Task Selecting_a_department_updates_the_grid_without_inheritance()
    {
        await OpenAccessAsync(bothId);
        await page.Locator("#tl-access-modal .select2-selection").ClickAsync();
        await page.Locator(".select2-results__option", new() { HasTextString = "Kho" }).First.ClickAsync();
        await page.ClickAsync("#tl-access-save");
        await Expect(page.Locator("#tl-access-modal")).ToBeHiddenAsync();
        await Expect(Row(bothId)).ToContainTextAsync("2 phòng ban");

        async Task<List<string>> SeenAsync(string digits)
        {
            await using var c = await fx.NewContextAsync();
            var p = await c.NewPageAsync();
            await p.GotoAsync(fx.BaseUrl + "/");
            if (digits.Length > 0)
            {
                await p.FillAsync("#pt-digits", digits);
                await p.ClickAsync("#pt-enter button[type=submit]");
                await Expect(p.Locator("#pt-who")).ToBeVisibleAsync();
            }
            return (await NamesAsync(p)).Where(n => n == "Hai nguồn").ToList();
        }

        Assert.Single(await SeenAsync("0902")); // own department + personal code
        Assert.Single(await SeenAsync("0903")); // newly added department 20
        Assert.Empty(await SeenAsync("0905"));  // child department 11 inherits nothing
        Assert.Empty(await SeenAsync(""));      // not public
    }

    // ---- duplicate ------------------------------------------------------------------------------------------------

    [BrowserFact]
    public async Task Duplicate_prefills_the_add_modal_and_copies_permissions()
    {
        await Row(bothId).Locator("button[data-action='duplicate']").ClickAsync();
        var modal = page.Locator("#tl-modal");
        await Expect(modal).ToBeVisibleAsync();
        await Expect(page.Locator("#tl-modal-title")).ToHaveTextAsync("Nhân bản tool");
        await Expect(page.Locator("#tl-name")).ToHaveValueAsync("Hai nguồn (bản sao)");
        await Expect(page.Locator("#tl-url")).ToHaveValueAsync(bothTool.Url);

        await page.ClickAsync("#tl-save");
        await Expect(modal).ToBeHiddenAsync();
        var copyRow = page.Locator("#tl-tbody tr", new() { HasText = "Hai nguồn (bản sao)" });
        await Expect(copyRow).ToHaveCountAsync(1);
        await Expect(copyRow).ToContainTextAsync("1 phòng ban");
        await Expect(copyRow).ToContainTextAsync("1 mã NV");
        await Expect(Row(bothId)).ToContainTextAsync("Hai nguồn");
    }
}
