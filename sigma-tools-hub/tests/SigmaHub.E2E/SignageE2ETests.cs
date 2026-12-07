using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using SigmaHub.E2E.Infrastructure;
using SigmaHub.Web.Data;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>
/// Signage (REQ-002) in a real browser: upload pictures and a PDF, make a slide show, pair a TV with its code and watch it
/// play, pick content on an unpaired TV and get it back after a reload, the portal link.
/// </summary>
[Trait("Category", "E2E")]
public sealed class SignageE2ETests : IClassFixture<E2EFixture>, IAsyncLifetime
{
    readonly E2EFixture fx;
    IBrowserContext adminCtx = null!;
    IPage admin = null!;
    readonly string tag = "e2e" + Guid.NewGuid().ToString("N")[..5];

    public SignageE2ETests(E2EFixture fixture) => fx = fixture;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null) return;
        fx.ResetViindoo();
        adminCtx = await fx.NewContextAsync();
        admin = await adminCtx.NewPageAsync();
        await AdminLogin.GoAsync(admin, fx.BaseUrl);
    }

    public async Task DisposeAsync()
    {
        if (adminCtx != null) await adminCtx.CloseAsync();
    }

    // HUB_SHOT_DIR=<folder> saves screenshots of the signage pages for a visual check.
    static async Task ShotAsync(IPage page, string name)
    {
        if (Environment.GetEnvironmentVariable("HUB_SHOT_DIR") is string dir)
            await page.ScreenshotAsync(new() { Path = Path.Combine(dir, name + ".png") });
    }

    HubDbContext Db() => fx.Host.AppServices.CreateScope().ServiceProvider.GetRequiredService<HubDbContext>();

    async Task UploadAsync(params FilePayload[] files)
    {
        await admin.GotoAsync(fx.BaseUrl + "/admin/media");
        await admin.Locator("#md-file").SetInputFilesAsync(files);
        foreach (var f in files)
            await Expect(admin.Locator("#md-queue li", new() { HasText = f.Name }).Locator(".progress-bar.bg-success")).ToBeVisibleAsync(new() { Timeout = 20_000 });
    }

    static FilePayload Picture(string name, byte r, byte g, byte b) =>
        new() { Name = name + ".png", MimeType = "image/png", Buffer = Png(64, 36, r, g, b) };

    // ---- library + slide show --------------------------------------------------------------------------------------

    [BrowserFact]
    public async Task Upload_pictures_select_them_and_make_a_slide_show()
    {
        await UploadAsync(Picture(tag + "-red", 220, 30, 30), Picture(tag + "-blue", 30, 30, 220));
        var red = admin.Locator(".hub-media-card", new() { HasText = tag + "-red" });
        var blue = admin.Locator(".hub-media-card", new() { HasText = tag + "-blue" });
        await Expect(red).ToBeVisibleAsync();
        // Thumbnail made by the browser and served by the app
        await Expect(red.Locator(".hub-media-thumb")).ToHaveAttributeAsync("style", new System.Text.RegularExpressions.Regex("thumb\\.jpg"));
        await Expect(red).ToContainTextAsync("64×36");
        await ShotAsync(admin, "1-media");

        // Selection order = slide order
        await blue.Locator(".hub-media-thumb").ClickAsync();
        await red.Locator(".hub-media-thumb").ClickAsync();
        await Expect(blue.Locator(".hub-media-check")).ToHaveTextAsync("1");
        await Expect(red.Locator(".hub-media-check")).ToHaveTextAsync("2");
        await Expect(admin.Locator("#md-selcount")).ToHaveTextAsync("Đã chọn 2");

        await admin.Locator("#md-slide").ClickAsync();
        await admin.FillAsync("#md-slide-name", tag + " slide");
        await admin.Locator("#md-slide-form button[type=submit]").ClickAsync();
        await admin.WaitForURLAsync(new System.Text.RegularExpressions.Regex("/admin/playlists/\\d+$"));
        await Expect(admin.Locator("#pe-items .hub-pl-item")).ToHaveCountAsync(2);
        await Expect(admin.Locator("#pe-items .hub-pl-item").First).ToContainTextAsync(tag + "-blue");

        // Reorder with the keyboard-friendly button, change the time, save
        await admin.Locator("#pe-items .hub-pl-item").Nth(1).Locator("[data-act=up]").ClickAsync();
        await Expect(admin.Locator("#pe-items .hub-pl-item").First).ToContainTextAsync(tag + "-red");
        await admin.FillAsync("#pe-seconds", "4");
        await Expect(admin.Locator("#pe-dirty")).ToBeVisibleAsync();
        await admin.Locator("#pe-save").ClickAsync();
        await Expect(admin.Locator("#pe-dirty")).ToBeHiddenAsync();
        await ShotAsync(admin, "2-playlist-edit");

        using var db = Db();
        var p = await db.Playlists.AsNoTracking().Include(x => x.Items).ThenInclude(i => i.Media).FirstAsync(x => x.Name == tag + " slide");
        Assert.Equal(4, p.ImageSeconds);
        Assert.Equal([tag + "-red", tag + "-blue"], p.Items.OrderBy(i => i.SortOrder).Select(i => i.Media!.Name));
    }

    [BrowserFact]
    public async Task A_pdf_stays_one_library_item_and_replace_file_updates_it_in_place()
    {
        await UploadAsync(new FilePayload { Name = tag + "-deck.pdf", MimeType = "application/pdf", Buffer = Pdf(3) });
        var card = admin.Locator(".hub-media-card", new() { HasText = tag + "-deck" });
        await Expect(card).ToHaveCountAsync(1);
        await Expect(card).ToContainTextAsync("3 trang");
        await Expect(card.Locator(".hub-media-kind")).ToHaveTextAsync("PDF");
        await Expect(card.Locator(".hub-media-thumb")).ToHaveAttributeAsync("style", new System.Text.RegularExpressions.Regex("thumb\\.jpg"));
        await ShotAsync(admin, "1b-media-pdf");

        int id;
        string firstFile;
        using (var db = Db())
        {
            var m = await db.Media.AsNoTracking().SingleAsync(x => x.Name == tag + "-deck");
            Assert.Equal(("pdf", "application/pdf", true, 3, 1920), (m.Kind, m.ContentType, m.HasThumb, m.Pages, m.Width ?? 0));
            Assert.Empty(await db.Media.AsNoTracking().Where(x => x.Name.StartsWith(tag + "-deck - ")).ToListAsync());
            id = m.Id;
            firstFile = m.StoredFile;
        }

        // A playlist of the same name was made for it, ready for a screen: one row with seconds per page.
        int playlist;
        using (var db = Db())
        {
            var made = await db.Playlists.AsNoTracking().Include(x => x.Items).SingleAsync(x => x.Name == tag + "-deck");
            Assert.Equal([id], made.Items.Select(i => i.MediaId));
            playlist = made.Id;
        }
        await admin.GotoAsync(fx.BaseUrl + "/admin/playlists/" + playlist);
        var row = admin.Locator("#pe-items .hub-pl-item");
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("3 trang");
        await Expect(row).ToContainTextAsync("giây/trang");
        await Expect(admin.Locator("#pe-total")).ToContainTextAsync("0:30");

        // Replace file from the playlist editor: same row, new pages.
        var chooser = await admin.RunAndWaitForFileChooserAsync(() => row.Locator("[data-act=replace]").ClickAsync());
        await chooser.SetFilesAsync(new FilePayload { Name = "v2.pdf", MimeType = "application/pdf", Buffer = Pdf(2) });
        await Expect(row).ToContainTextAsync("2 trang", new() { Timeout = 20_000 });
        await Expect(admin.Locator("#pe-total")).ToContainTextAsync("0:20");
        await Expect(admin.Locator("#pe-dirty")).ToBeHiddenAsync();

        // And from the library.
        await admin.GotoAsync(fx.BaseUrl + "/admin/media");
        chooser = await admin.RunAndWaitForFileChooserAsync(() => card.Locator("[data-act=replace]").ClickAsync());
        await chooser.SetFilesAsync(new FilePayload { Name = "v3.pdf", MimeType = "application/pdf", Buffer = Pdf(4) });
        await Expect(card).ToContainTextAsync("4 trang", new() { Timeout = 20_000 });
        await Expect(card).ToHaveCountAsync(1);

        using var after = Db();
        var now = await after.Media.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal((tag + "-deck", 4), (now.Name, now.Pages));
        Assert.NotEqual(firstFile, now.StoredFile);
        Assert.Single(await after.PlaylistItems.AsNoTracking().Where(i => i.PlaylistId == playlist).ToListAsync());
    }

    // ---- TV --------------------------------------------------------------------------------------------------------

    async Task<int> SlideShowAsync(string name, params FilePayload[] pictures)
    {
        await UploadAsync(pictures);
        using var db = Db();
        var ids = new List<int>();
        foreach (var p in pictures)
            ids.Add((await db.Media.AsNoTracking().FirstAsync(m => m.Name == Path.GetFileNameWithoutExtension(p.Name))).Id);
        var res = await admin.EvaluateAsync<int>(@"async (a) => {
            const r = await HubApi.postJson('admin/playlists/api', { name: a.name, mediaIds: a.ids });
            return r.id; }", new { name, ids });
        return res;
    }

    [BrowserFact]
    public async Task Tv_shows_a_code_admin_pairs_it_and_it_plays_and_follows_changes()
    {
        int first = await SlideShowAsync(tag + " lobby", Picture(tag + "-l1", 10, 200, 10));
        int second = await SlideShowAsync(tag + " hall", Picture(tag + "-h1", 200, 200, 10));

        var tvCtx = await fx.NewContextAsync();
        var tv = await tvCtx.NewPageAsync();
        await tv.GotoAsync(fx.BaseUrl + "/tv");
        // Unpaired, nothing picked: the picker with a pairing code
        await Expect(tv.Locator("#tv-picker")).ToBeVisibleAsync();
        var code = tv.Locator("#tv-pair-code");
        await Expect(code).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("^\\d{3} \\d{3}$"));
        string digits = (await code.TextContentAsync())!.Replace(" ", "");
        await ShotAsync(tv, "3-tv-picker");

        await admin.GotoAsync(fx.BaseUrl + "/admin/screens");
        await admin.Locator("#sc-add").ClickAsync();
        await admin.FillAsync("#sc-code", digits);
        await admin.FillAsync("#sc-name", tag + " TV");
        await admin.SelectOptionAsync("#sc-playlist", first.ToString());
        await admin.Locator("#sc-save").ClickAsync();
        var row = admin.Locator("#sc-tbody tr", new() { HasText = tag + " TV" });
        await Expect(row).ToBeVisibleAsync();

        // The server pushes every change (Server-Sent Events): no HubTv.poll() and no 30-second wait anywhere below
        var fast = new LocatorAssertionsToBeHiddenOptions { Timeout = 5_000 };
        await Expect(tv.Locator("#tv-picker")).ToBeHiddenAsync(fast);
        await Expect(tv.Locator("#tv-stage img.tv-layer.tv-on")).ToBeVisibleAsync();
        await Expect(tv.Locator("#tv-bar-title")).ToContainTextAsync(tag + "-l1");
        await Expect(row).ToContainTextAsync("Đang bật", new() { Timeout = 30_000 });
        await ShotAsync(admin, "4-screens");
        await tv.Keyboard.PressAsync("Enter");
        await ShotAsync(tv, "5-tv-playing-bar");

        // Admin switches the playlist in the list → the TV follows right away
        await row.Locator("select[data-act=playlist]").SelectOptionAsync(second.ToString());
        await Expect(admin.Locator(".notyf__toast")).ToContainTextAsync(tag + " TV");
        await Expect(tv.Locator("#tv-bar-title")).ToContainTextAsync(tag + "-h1", new() { Timeout = 5_000 });

        // Remote reload restarts the player inside the page: full screen stays on (a page reload would drop it)
        await tv.Locator("#tv-stage").ClickAsync();
        await tv.WaitForFunctionAsync("!!document.fullscreenElement", null, new() { Timeout = 5_000 });
        await tv.EvaluateAsync("window.beforeReload = true; window.oldLayer = document.querySelector('#tv-stage .tv-layer')");
        await row.Locator("button[data-act=reload]").DispatchEventAsync("click"); // a toast may cover the button
        await tv.WaitForFunctionAsync("window.oldLayer && !window.oldLayer.isConnected && !!document.querySelector('#tv-stage .tv-layer.tv-on')",
            null, new() { Timeout = 5_000 });
        Assert.True(await tv.EvaluateAsync<bool>("window.beforeReload === true && !!document.fullscreenElement"));
        await Expect(tv.Locator("#tv-bar-title")).ToContainTextAsync(tag + "-h1");

        // A new release of the player script (after a deploy) does reload the page
        await tv.EvaluateAsync("HubTv.state.myPlayer = '/js/tv/player.js?v=old'");
        await row.Locator("button[data-act=reload]").DispatchEventAsync("click"); // a toast may cover the button
        await tv.WaitForFunctionAsync("window.beforeReload === undefined && !!window.HubTv", null, new() { Timeout = 5_000 });
        await Expect(tv.Locator("#tv-bar-title")).ToContainTextAsync(tag + "-h1");

        // "Restart the page" asks first, then reloads the whole page (new look after a deploy)
        await tv.EvaluateAsync("window.beforeReload = true");
        await row.Locator("button[data-act=reset]").DispatchEventAsync("click");
        await admin.Locator(".swal2-confirm").ClickAsync();
        await tv.WaitForFunctionAsync("window.beforeReload === undefined && !!window.HubTv", null, new() { Timeout = 5_000 });
        await Expect(tv.Locator("#tv-bar-title")).ToContainTextAsync(tag + "-h1");
        // ...once: the reloaded page takes the same value as its baseline and does not reload again
        await tv.EvaluateAsync("window.beforeReload = true");
        await tv.EvaluateAsync("HubTv.poll()");
        await tv.WaitForTimeoutAsync(1_000);
        Assert.True(await tv.EvaluateAsync<bool>("window.beforeReload === true"));

        // Unpair → back to the code
        await row.Locator("button[data-act=delete]").ClickAsync();
        await admin.Locator(".swal2-confirm").ClickAsync();
        await Expect(row).ToHaveCountAsync(0);
        await Expect(tv.Locator("#tv-pair")).ToBeVisibleAsync(new() { Timeout = 5_000 });
        await tvCtx.CloseAsync();
    }

    [BrowserFact]
    public async Task Unpaired_tv_picks_content_and_plays_it_again_after_a_restart()
    {
        await SlideShowAsync(tag + " pick", Picture(tag + "-p1", 120, 10, 160), Picture(tag + "-p2", 10, 120, 160));
        var tvCtx = await fx.NewContextAsync();
        var tv = await tvCtx.NewPageAsync();
        await tv.GotoAsync(fx.BaseUrl + "/tv");
        await tv.FillAsync("#tv-search", tag + " pick");
        var card = tv.Locator(".tv-card", new() { HasText = tag + " pick" });
        await Expect(card).ToHaveCountAsync(1);
        await Expect(card).ToContainTextAsync("2 mục");
        await card.ClickAsync();
        await Expect(tv.Locator("#tv-stage img.tv-layer.tv-on")).ToBeVisibleAsync();

        // Next with the remote's right arrow, then "switch the TV off and on"
        await tv.Keyboard.PressAsync("ArrowRight");
        await Expect(tv.Locator("#tv-bar-title")).ToContainTextAsync(tag + "-p2");
        await tv.ReloadAsync();
        await Expect(tv.Locator("#tv-picker")).ToBeHiddenAsync();
        await Expect(tv.Locator("#tv-bar-title")).ToContainTextAsync(tag + "-p2");

        // Two fast skips during the fade: the picture now on screen must survive the older fade timer (review finding)
        await tv.Keyboard.PressAsync("ArrowRight");
        await tv.Keyboard.PressAsync("ArrowRight");
        await tv.WaitForTimeoutAsync(1500);
        await Expect(tv.Locator("#tv-stage img.tv-layer.tv-on")).ToHaveCountAsync(1);

        // Pictures tab lists single files too; Escape goes back to the player
        await tv.Keyboard.PressAsync("Enter");
        await tv.Locator("#tv-pick-btn").ClickAsync();
        await tv.Locator(".tv-tab[data-tab=image]").ClickAsync();
        await tv.FillAsync("#tv-search", tag + "-p1");
        await Expect(tv.Locator(".tv-card")).ToHaveCountAsync(1);
        await tv.Keyboard.PressAsync("Escape");
        await Expect(tv.Locator("#tv-picker")).ToBeHiddenAsync();
        await tvCtx.CloseAsync();
    }

    [BrowserFact]
    public async Task Portal_links_to_the_player_picker()
    {
        var ctx = await fx.NewContextAsync();
        var page = await ctx.NewPageAsync();
        await page.GotoAsync(fx.BaseUrl + "/");
        var link = page.Locator("#pt-player");
        await Expect(link).ToBeVisibleAsync();
        await link.ClickAsync();
        await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/tv\\?pick=1$"));
        await Expect(page.Locator("#tv-picker")).ToBeVisibleAsync();
        await ctx.CloseAsync();
    }

    [BrowserFact]
    public async Task Admin_menu_has_the_signage_pages()
    {
        await admin.GotoAsync(fx.BaseUrl + "/admin/screens");
        foreach (string href in new[] { "/admin/media", "/admin/playlists", "/admin/screens", "/tv" })
            await Expect(admin.Locator($"#layout-menu a[href='{href}']")).ToBeVisibleAsync();
        await Expect(admin.Locator("#layout-menu .menu-item.active")).ToContainTextAsync("Màn hình");
    }

    // ---- test files ------------------------------------------------------------------------------------------------

    static byte[] Png(int w, int h, byte r, byte g, byte b)
    {
        var raw = new MemoryStream();
        for (int y = 0; y < h; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < w; x++) { raw.WriteByte(r); raw.WriteByte(g); raw.WriteByte(b); }
        }
        var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Fastest, leaveOpen: true))
            raw.WriteTo(zs);
        var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var ihdr = new byte[13];
        BE(ihdr, 0, w); BE(ihdr, 4, h); ihdr[8] = 8; ihdr[9] = 2;
        Chunk(png, "IHDR", ihdr);
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();

        static void BE(byte[] a, int o, int v) { a[o] = (byte)(v >> 24); a[o + 1] = (byte)(v >> 16); a[o + 2] = (byte)(v >> 8); a[o + 3] = (byte)v; }
        static void Chunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4]; BE(len, 0, data.Length); s.Write(len);
            var td = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            s.Write(td);
            var crc = new byte[4]; BE(crc, 0, (int)Crc(td)); s.Write(crc);
        }
        static uint Crc(byte[] d)
        {
            uint c = 0xFFFFFFFF;
            foreach (byte x in d)
            {
                c ^= x;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }
            return c ^ 0xFFFFFFFF;
        }
    }

    /// <summary>A small valid PDF with <paramref name="pages"/> A4-landscape pages, each with a filled rectangle.</summary>
    static byte[] Pdf(int pages)
    {
        var objs = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>", "" };
        var kids = new List<string>();
        for (int i = 0; i < pages; i++)
        {
            int pageObj = objs.Count + 1;
            string stream = $"0.{i + 2} 0.3 0.6 rg 50 50 {200 + i * 100} 300 re f";
            objs.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Contents {pageObj + 1} 0 R >>");
            objs.Add($"<< /Length {stream.Length} >>\nstream\n{stream}\nendstream");
            kids.Add($"{pageObj} 0 R");
        }
        objs[1] = $"<< /Type /Pages /Kids [{string.Join(" ", kids)}] /Count {pages} >>";
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objs.Count; i++)
        {
            offsets.Add(sb.Length);
            sb.Append($"{i + 1} 0 obj\n{objs[i]}\nendobj\n");
        }
        int xref = sb.Length;
        sb.Append($"xref\n0 {objs.Count + 1}\n0000000000 65535 f \n");
        foreach (int o in offsets)
            sb.Append($"{o:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objs.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
