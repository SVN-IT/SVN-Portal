using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Signage;

namespace SigmaHub.Tests;

/// <summary>Signage (REQ-002): library, playlists, screen pairing and the /tv state API end to end.</summary>
[Collection(HubClockCollection.Name)]
public sealed class SignageTests(HubFactory factory) : IClassFixture<HubFactory>
{
    // 1×1 transparent PNG
    static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");
    readonly string prefix = "s" + Guid.NewGuid().ToString("N")[..6] + "-";

    HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    HubDbContext Db() => factory.Services.CreateScope().ServiceProvider.GetRequiredService<HubDbContext>();

    async Task<(HttpClient Client, string Token)> AdminAsync()
    {
        var client = Client();
        string loginPage = await client.GetStringAsync("/admin/account/login");
        var res = await client.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["employeeCode"] = HubFactory.SuperCode,
            ["password"] = HubFactory.SuperPassword,
            ["__RequestVerificationToken"] = HubFactory.Token(loginPage),
        }));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        return (client, HubFactory.Token(await client.GetStringAsync("/admin/media")));
    }

    static async Task<JsonElement> PostJsonAsync(HttpClient client, string? token, string url, object? body = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body ?? new { }) };
        if (token != null)
            req.Headers.Add("RequestVerificationToken", token);
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    static async Task<JsonElement> GetJsonAsync(HttpClient client, string url)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    static async Task<JsonElement> UploadAsync(HttpClient client, string token, string fileName, byte[] bytes, string? name = null,
        string? tags = null, bool thumb = true, int pages = 0, string url = "/admin/media/api")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        if (thumb)
            form.Add(new ByteArrayContent(Png), "thumb", "thumb.jpg");
        if (name != null)
            form.Add(new StringContent(name), "name");
        if (tags != null)
            form.Add(new StringContent(tags), "tags");
        for (int n = 1; n <= pages; n++)
            form.Add(new ByteArrayContent(Png), "pages", $"page{n}.jpg");
        form.Add(new StringContent("1"), "width");
        form.Add(new StringContent("1"), "height");
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        req.Headers.Add("RequestVerificationToken", token);
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    async Task<int> UploadImageAsync(HttpClient client, string token, string name)
    {
        var res = await UploadAsync(client, token, name + ".png", Png, prefix + name);
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        return res.GetProperty("id").GetInt32();
    }

    static readonly byte[] PdfBytes = "%PDF-1.4 test"u8.ToArray();

    async Task<int> UploadPdfAsync(HttpClient client, string token, string name, int pages)
    {
        var res = await UploadAsync(client, token, name + ".pdf", PdfBytes, prefix + name, pages: pages);
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        return res.GetProperty("id").GetInt32();
    }

    async Task<int> CreatePlaylistAsync(HttpClient client, string token, string name, params int[] mediaIds)
    {
        var res = await PostJsonAsync(client, token, "/admin/playlists/api", new { name = prefix + name, mediaIds });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        return res.GetProperty("id").GetInt32();
    }

    static Task<JsonElement> StateAsync(HttpClient tv, string? token, string? pickType = null, int? pickId = null, string? nowPlaying = null) =>
        PostJsonAsync(tv, null, "/tv/api/state", new { token, pickType, pickId, nowPlaying });

    // ---- library -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Upload_stores_the_file_and_thumbnail_and_lists_it()
    {
        var (admin, token) = await AdminAsync();
        int id = await UploadImageAsync(admin, token, "logo");

        var media = await Db().Media.AsNoTracking().FirstAsync(m => m.Id == id);
        Assert.Equal("image", media.Kind);
        Assert.Equal("image/png", media.ContentType);
        Assert.True(media.HasThumb);
        Assert.Matches("^[0-9a-f]{32}\\.png$", media.StoredFile);
        Assert.True(File.Exists(Path.Combine(factory.MediaDir, media.StoredFile)));
        Assert.True(File.Exists(Path.Combine(factory.MediaDir, media.StoredFile + MediaStore.ThumbSuffix)));

        var list = await GetJsonAsync(admin, "/admin/media/api");
        var row = list.GetProperty("data").EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == id);
        Assert.Equal(prefix + "logo", row.GetProperty("name").GetString());
        Assert.Equal("tv/media/" + media.StoredFile, row.GetProperty("src").GetString());
        Assert.True(list.GetProperty("maxFileBytes").GetInt64() > 0);
    }

    [Theory]
    [InlineData("virus.exe")]
    [InlineData("slides.pptx")]
    [InlineData("noext")]
    public async Task Upload_refuses_other_file_types(string fileName)
    {
        var (admin, token) = await AdminAsync();
        int before = await Db().Media.CountAsync();
        var res = await UploadAsync(admin, token, fileName, [1, 2, 3]);
        Assert.False(res.GetProperty("success").GetBoolean());
        Assert.Equal(before, await Db().Media.CountAsync());
    }

    [Fact]
    public async Task Upload_requires_admin_and_antiforgery()
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "a.png" } };
        using var anonymous = new HttpRequestMessage(HttpMethod.Post, "/admin/media/api") { Content = form };
        anonymous.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var res = await Client().SendAsync(anonymous);
        Assert.True(res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Redirect, res.StatusCode.ToString());

        var (admin, _) = await AdminAsync();
        using var form2 = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "a.png" } };
        var noToken = await admin.PostAsync("/admin/media/api", form2);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
    }

    [Fact]
    public async Task Tags_are_trimmed_deduplicated_and_clipped()
    {
        Assert.Equal("a, b, c", SigmaHub.Web.Features.Signage.MediaController.JoinTags(" a ,b,, A, c "));
        Assert.Null(SigmaHub.Web.Features.Signage.MediaController.JoinTags(" , "));
        string longTags = string.Join(",", Enumerable.Range(0, 200).Select(i => "tag" + i));
        Assert.True(SigmaHub.Web.Features.Signage.MediaController.JoinTags(longTags)!.Length <= MediaController.MaxTags);

        var (admin, token) = await AdminAsync();
        int id = await UploadImageAsync(admin, token, "tagged");
        var res = await PostJsonAsync(admin, token, $"/admin/media/api/{id}", new { name = "  " + prefix + "renamed ", tags = "safety, lobby" });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        var media = await Db().Media.AsNoTracking().FirstAsync(m => m.Id == id);
        Assert.Equal(prefix + "renamed", media.Name);
        Assert.Equal("safety, lobby", media.Tags);
    }

    [Fact]
    public async Task Deleting_media_removes_files_and_items_and_bumps_playlists()
    {
        var (admin, token) = await AdminAsync();
        int a = await UploadImageAsync(admin, token, "del-a");
        int b = await UploadImageAsync(admin, token, "del-b");
        int pid = await CreatePlaylistAsync(admin, token, "del", a, b, a);
        int version = (await Db().Playlists.AsNoTracking().FirstAsync(p => p.Id == pid)).Version;
        string stored = (await Db().Media.AsNoTracking().FirstAsync(m => m.Id == a)).StoredFile;

        var res = await PostJsonAsync(admin, token, "/admin/media/api/delete", new { ids = new[] { a } });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());

        using var db = Db();
        Assert.False(await db.Media.AnyAsync(m => m.Id == a));
        Assert.Equal([b], await db.PlaylistItems.Where(i => i.PlaylistId == pid).Select(i => i.MediaId).ToListAsync());
        Assert.True((await db.Playlists.AsNoTracking().FirstAsync(p => p.Id == pid)).Version > version);
        Assert.False(File.Exists(Path.Combine(factory.MediaDir, stored)));
        Assert.False(File.Exists(Path.Combine(factory.MediaDir, stored + MediaStore.ThumbSuffix)));
    }

    // ---- playlists -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Playlist_from_selection_keeps_the_order_and_save_replaces_items()
    {
        var (admin, token) = await AdminAsync();
        int a = await UploadImageAsync(admin, token, "pl-a");
        int b = await UploadImageAsync(admin, token, "pl-b");
        int pid = await CreatePlaylistAsync(admin, token, "slide", b, a, 999_999);

        var detail = await GetJsonAsync(admin, $"/admin/playlists/api/{pid}");
        Assert.Equal([b, a], detail.GetProperty("data").GetProperty("items").EnumerateArray().Select(i => i.GetProperty("mediaId").GetInt32()));

        int version = (await Db().Playlists.AsNoTracking().FirstAsync(p => p.Id == pid)).Version;
        var save = await PostJsonAsync(admin, token, $"/admin/playlists/api/{pid}", new
        {
            name = prefix + "slide 2", imageSeconds = 7, transition = "none", background = "#112233",
            items = new object[] { new { mediaId = a, durationSec = 3, fit = "cover", muted = true }, new { mediaId = b, fit = "weird" } },
        });
        Assert.True(save.GetProperty("success").GetBoolean(), save.ToString());

        using var db = Db();
        var p = await db.Playlists.AsNoTracking().Include(x => x.Items).FirstAsync(x => x.Id == pid);
        Assert.Equal(prefix + "slide 2", p.Name);
        Assert.Equal((7, "none", "#112233"), (p.ImageSeconds, p.Transition, p.Background));
        Assert.True(p.Version > version);
        var items = p.Items.OrderBy(i => i.SortOrder).ToList();
        Assert.Equal([a, b], items.Select(i => i.MediaId));
        Assert.Equal((3, "cover"), (items[0].DurationSec!.Value, items[0].Fit));
        Assert.Equal("contain", items[1].Fit);
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("ok", 0)]
    [InlineData("ok", 100_000)]
    public async Task Playlist_save_validates(string name, int seconds)
    {
        var (admin, token) = await AdminAsync();
        int pid = await CreatePlaylistAsync(admin, token, "valid");
        var res = await PostJsonAsync(admin, token, $"/admin/playlists/api/{pid}", new { name, imageSeconds = seconds, items = Array.Empty<object>() });
        Assert.False(res.GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Playlist_save_refuses_media_that_no_longer_exists()
    {
        var (admin, token) = await AdminAsync();
        int pid = await CreatePlaylistAsync(admin, token, "gone");
        var res = await PostJsonAsync(admin, token, $"/admin/playlists/api/{pid}",
            new { name = "x", imageSeconds = 5, items = new[] { new { mediaId = 987_654 } } });
        Assert.False(res.GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Duplicate_copies_settings_and_items()
    {
        var (admin, token) = await AdminAsync();
        int a = await UploadImageAsync(admin, token, "dup-a");
        int pid = await CreatePlaylistAsync(admin, token, "dup", a, a);
        var res = await PostJsonAsync(admin, token, $"/admin/playlists/api/{pid}/duplicate");
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        int copy = res.GetProperty("id").GetInt32();
        var p = await Db().Playlists.AsNoTracking().Include(x => x.Items).FirstAsync(x => x.Id == copy);
        Assert.Equal(prefix + "dup (bản sao)", p.Name);
        Assert.Equal(2, p.Items.Count);
    }

    // ---- screens and the /tv state API ---------------------------------------------------------------------------

    [Fact]
    public async Task Tv_gets_a_token_and_code_then_admin_pairs_it_and_it_plays_the_assigned_playlist()
    {
        var (admin, token) = await AdminAsync();
        int a = await UploadImageAsync(admin, token, "tv-a");
        int pid = await CreatePlaylistAsync(admin, token, "tv", a);

        var tv = Client();
        var first = await StateAsync(tv, null);
        string tvToken = first.GetProperty("token").GetString()!;
        Assert.True(ScreenPairing.IsToken(tvToken));
        string code = first.GetProperty("code").GetString()!;
        Assert.Matches("^[0-9]{6}$", code);
        Assert.Equal(JsonValueKind.Null, first.GetProperty("screen").ValueKind);
        Assert.Equal(JsonValueKind.Null, first.GetProperty("content").ValueKind);
        Assert.Matches("^/js/tv/player\\.js\\?v=.+", first.GetProperty("player").GetString()!);

        // Same token → same code while it is valid
        Assert.Equal(code, (await StateAsync(tv, tvToken)).GetProperty("code").GetString());

        var bad = await PostJsonAsync(admin, token, "/admin/screens/api/pair", new { code = "000000", name = "X" });
        Assert.False(bad.GetProperty("success").GetBoolean());

        var pair = await PostJsonAsync(admin, token, "/admin/screens/api/pair",
            new { code = code[..3] + " " + code[3..], name = prefix + "Lobby", location = "Floor 1", playlistId = pid });
        Assert.True(pair.GetProperty("success").GetBoolean(), pair.ToString());
        int screenId = pair.GetProperty("id").GetInt32();

        // The code works once only
        var again = await PostJsonAsync(admin, token, "/admin/screens/api/pair", new { code, name = "Twice" });
        Assert.False(again.GetProperty("success").GetBoolean());

        var state = await StateAsync(tv, tvToken, "media", a, "tv · tv-a");
        Assert.Equal(JsonValueKind.Null, state.GetProperty("code").ValueKind);
        Assert.True(state.GetProperty("screen").GetProperty("locked").GetBoolean());
        var content = state.GetProperty("content");
        Assert.Equal("playlist", content.GetProperty("kind").GetString());
        Assert.Equal(pid, content.GetProperty("id").GetInt32());
        Assert.StartsWith($"p{pid}.v", content.GetProperty("key").GetString());
        Assert.StartsWith("tv/media/", content.GetProperty("items")[0].GetProperty("src").GetString());

        var screen = await Db().Screens.AsNoTracking().FirstAsync(s => s.Id == screenId);
        Assert.Equal(ScreenPairing.Hash(tvToken), screen.TokenHash);
        Assert.NotNull(screen.LastSeenAt);
        Assert.Equal("tv · tv-a", screen.NowPlaying);

        var list = await GetJsonAsync(admin, "/admin/screens/api");
        var row = list.GetProperty("data").EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == screenId);
        Assert.True(row.GetProperty("online").GetBoolean());

        // Remote reload stamp, then unpair → the TV shows a code again
        Assert.Equal(JsonValueKind.Null, state.GetProperty("reloadAt").ValueKind);
        Assert.True((await PostJsonAsync(admin, token, $"/admin/screens/api/{screenId}/reload")).GetProperty("success").GetBoolean());
        Assert.Equal(JsonValueKind.String, (await StateAsync(tv, tvToken)).GetProperty("reloadAt").ValueKind);

        // Full page restart: kept in memory, given only to that screen, forgotten when it is unpaired
        Assert.Equal(JsonValueKind.Null, state.GetProperty("resetAt").ValueKind);
        Assert.True((await PostJsonAsync(admin, token, $"/admin/screens/api/{screenId}/reset")).GetProperty("success").GetBoolean());
        string resetAt = (await StateAsync(tv, tvToken)).GetProperty("resetAt").GetString()!;
        Assert.Equal(resetAt, (await StateAsync(tv, tvToken)).GetProperty("resetAt").GetString());
        Assert.Equal(JsonValueKind.Null, (await StateAsync(Client(), null)).GetProperty("resetAt").ValueKind);
        Assert.False((await PostJsonAsync(admin, token, "/admin/screens/api/999999/reset")).GetProperty("success").GetBoolean());

        // A playlist on screen cannot be deleted
        var del = await PostJsonAsync(admin, token, $"/admin/playlists/api/{pid}/delete");
        Assert.False(del.GetProperty("success").GetBoolean());

        Assert.True((await PostJsonAsync(admin, token, $"/admin/screens/api/{screenId}/delete")).GetProperty("success").GetBoolean());
        var after = await StateAsync(tv, tvToken);
        Assert.Equal(JsonValueKind.Null, after.GetProperty("screen").ValueKind);
        Assert.Matches("^[0-9]{6}$", after.GetProperty("code").GetString()!);
    }

    [Fact]
    public async Task Events_stream_tells_tvs_at_once_when_an_admin_changes_something()
    {
        var (admin, token) = await AdminAsync();
        var tv = Client();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var res = await tv.GetAsync("/tv/api/events", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        Assert.Equal("text/event-stream", res.Content.Headers.ContentType!.MediaType);
        using var reader = new StreamReader(await res.Content.ReadAsStreamAsync(cts.Token));
        Assert.Equal("retry: 5000", await reader.ReadLineAsync(cts.Token));

        await CreatePlaylistAsync(admin, token, "push");   // any admin POST pings
        string? line;
        do
            line = await reader.ReadLineAsync(cts.Token);
        while (line != null && !line.StartsWith("data:"));
        Assert.Equal("data: check", line);
    }

    [Fact]
    public async Task Unpaired_tv_plays_its_own_pick_and_forgets_a_deleted_one()
    {
        var (admin, token) = await AdminAsync();
        int a = await UploadImageAsync(admin, token, "pick-a");
        int pid = await CreatePlaylistAsync(admin, token, "pick", a);
        var tv = Client();

        var media = await StateAsync(tv, null, "media", a);
        Assert.StartsWith($"m{a}.", media.GetProperty("content").GetProperty("key").GetString());
        Assert.False(media.GetProperty("pickMissing").GetBoolean());

        var playlist = await StateAsync(tv, media.GetProperty("token").GetString(), "playlist", pid);
        Assert.Equal(pid, playlist.GetProperty("content").GetProperty("id").GetInt32());

        var missing = await StateAsync(tv, null, "playlist", 987_654);
        Assert.True(missing.GetProperty("pickMissing").GetBoolean());
        Assert.Equal(JsonValueKind.Null, missing.GetProperty("content").ValueKind);
    }

    [Fact]
    public async Task Paired_screen_without_playlist_plays_the_tv_pick()
    {
        var (admin, token) = await AdminAsync();
        int a = await UploadImageAsync(admin, token, "free-a");
        var tv = Client();
        var first = await StateAsync(tv, null);
        string tvToken = first.GetProperty("token").GetString()!;
        var pair = await PostJsonAsync(admin, token, "/admin/screens/api/pair", new { code = first.GetProperty("code").GetString(), name = prefix + "Free" });
        Assert.True(pair.GetProperty("success").GetBoolean(), pair.ToString());

        var state = await StateAsync(tv, tvToken, "media", a);
        Assert.False(state.GetProperty("screen").GetProperty("locked").GetBoolean());
        Assert.StartsWith($"m{a}.", state.GetProperty("content").GetProperty("key").GetString());
    }

    [Fact]
    public async Task Token_cookie_is_used_when_the_page_lost_its_storage()
    {
        var tv = Client();
        var first = await StateAsync(tv, null);
        string tvToken = first.GetProperty("token").GetString()!;
        // The cookie container of the client sends hub_tv back
        var second = await StateAsync(tv, null);
        Assert.Equal(tvToken, second.GetProperty("token").GetString());
    }

    [Fact]
    public async Task Pairing_code_expires_after_ten_minutes()
    {
        var pairing = new ScreenPairing();
        var start = DateTimeOffset.UtcNow;
        using (HubClock.Freeze(start))
        {
            var code = pairing.CodeFor("hash-1").Code;
            Assert.Equal(code, pairing.CodeFor("hash-1").Code);
        }
        string expired;
        using (HubClock.Freeze(start))
            expired = pairing.CodeFor("hash-2").Code;
        using (HubClock.Freeze(start + ScreenPairing.CodeLifetime + TimeSpan.FromSeconds(1)))
        {
            Assert.Null(pairing.Redeem(expired));
            var fresh = pairing.CodeFor("hash-3").Code;
            Assert.Equal("hash-3", pairing.Redeem(fresh));
            Assert.Null(pairing.Redeem(fresh));
        }
        await Task.CompletedTask;
    }

    [Fact]
    public void Open_codes_are_capped_by_dropping_the_oldest()
    {
        var pairing = new ScreenPairing();
        var start = DateTimeOffset.UtcNow;
        string first;
        using (HubClock.Freeze(start))
            first = pairing.CodeFor("h0").Code;
        using (HubClock.Freeze(start + TimeSpan.FromSeconds(1)))
        {
            for (int i = 1; i <= ScreenPairing.MaxOpenCodes; i++)
                pairing.CodeFor("h" + i);
            // A real TV arriving during a flood still gets a working code; the oldest one was dropped
            string real = pairing.CodeFor("real-tv").Code;
            Assert.Null(pairing.Redeem(first));
            Assert.Equal("real-tv", pairing.Redeem(real));
        }
    }

    [Fact]
    public async Task Upload_cleanup_and_orphan_sweep_only_touch_own_files()
    {
        var (admin, token) = await AdminAsync();
        int id = await UploadImageAsync(admin, token, "sweep-keep");
        string kept = (await Db().Media.AsNoTracking().FirstAsync(m => m.Id == id)).StoredFile;
        string orphan = Path.Combine(factory.MediaDir, "0123456789abcdef0123456789abcdef.mp4");
        string part = Path.Combine(factory.MediaDir, "fedcba9876543210fedcba9876543210.png.part");
        string foreign = Path.Combine(factory.MediaDir, "notes.txt");
        string fresh = Path.Combine(factory.MediaDir, "11111111111111111111111111111111.png");
        foreach (string f in new[] { orphan, part, foreign, fresh })
            File.WriteAllText(f, "x");
        foreach (string f in new[] { orphan, part, foreign })
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-2));

        var store = factory.Services.GetRequiredService<MediaStore>();
        var known = (await Db().Media.AsNoTracking().Select(m => m.StoredFile).ToListAsync()).ToHashSet();
        Assert.Equal(2, store.SweepOrphans(known, TimeSpan.FromHours(1)));
        Assert.False(File.Exists(orphan));
        Assert.False(File.Exists(part));
        Assert.True(File.Exists(foreign));   // not a file this store made
        Assert.True(File.Exists(fresh));     // may be an upload in progress
        Assert.True(File.Exists(Path.Combine(factory.MediaDir, kept)));
        Assert.True(File.Exists(Path.Combine(factory.MediaDir, kept + MediaStore.ThumbSuffix)));
    }

    // ---- PDF documents (one library item, pages made in the admin's browser) ---------------------------------------

    [Fact]
    public async Task Pdf_is_one_library_item_and_plays_page_by_page()
    {
        var (admin, token) = await AdminAsync();
        int id = await UploadPdfAsync(admin, token, "deck", pages: 3);

        var media = await Db().Media.AsNoTracking().FirstAsync(m => m.Id == id);
        Assert.Equal(SignageMedia.Pdf, media.Kind);
        Assert.Equal("application/pdf", media.ContentType);
        Assert.Matches("^[0-9a-f]{32}-3\\.pdf$", media.StoredFile);
        Assert.Equal(3, media.Pages);
        Assert.Equal(PdfBytes.Length + 3 * Png.Length, media.SizeBytes);
        for (int n = 1; n <= 3; n++)
            Assert.True(File.Exists(Path.Combine(factory.MediaDir, MediaStore.PageName(media.StoredFile, n))));

        var row = (await GetJsonAsync(admin, "/admin/media/api")).GetProperty("data").EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == id);
        Assert.Equal("pdf", row.GetProperty("kind").GetString());
        Assert.Equal(3, row.GetProperty("pages").GetInt32());

        var page = await Client().GetAsync("/tv/media/" + MediaStore.PageName(media.StoredFile, 2));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("image/jpeg", page.Content.Headers.ContentType?.MediaType);

        // In a playlist the item's seconds are per page; the player gets plain pictures.
        int pl = await CreatePlaylistAsync(admin, token, "pdf-pl", id);
        var save = await PostJsonAsync(admin, token, $"/admin/playlists/api/{pl}", new
        {
            name = prefix + "pdf-pl", imageSeconds = 10, transition = "fade", background = "#000000",
            items = new[] { new { mediaId = id, durationSec = (int?)5, fit = "contain", muted = true } },
        });
        Assert.True(save.GetProperty("success").GetBoolean(), save.ToString());
        var content = (await StateAsync(Client(), null, "playlist", pl)).GetProperty("content");
        var items = content.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(3, items.Count);
        Assert.All(items, i => Assert.Equal("image", i.GetProperty("kind").GetString()));
        Assert.All(items, i => Assert.Equal(5, i.GetProperty("duration").GetInt32()));
        Assert.Equal(prefix + "deck (2/3)", items[1].GetProperty("name").GetString());
        Assert.Equal("tv/media/" + MediaStore.PageName(media.StoredFile, 3), items[2].GetProperty("src").GetString());

        var listed = (await GetJsonAsync(admin, "/admin/playlists/api")).GetProperty("data").EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == pl);
        Assert.Equal(15, listed.GetProperty("seconds").GetInt32());

        // Picked on its own, it turns pages with the default time.
        var single = (await StateAsync(Client(), null, "media", id)).GetProperty("content");
        Assert.Equal(3, single.GetProperty("items").GetArrayLength());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(MediaStore.MaxPages + 1)]
    public async Task Pdf_without_pages_or_with_too_many_is_refused(int pages)
    {
        var (admin, token) = await AdminAsync();
        int before = await Db().Media.CountAsync();
        var res = await UploadAsync(admin, token, "bad.pdf", PdfBytes, pages: pages);
        Assert.False(res.GetProperty("success").GetBoolean());
        Assert.Equal(before, await Db().Media.CountAsync());
    }

    [Fact]
    public async Task Replacing_a_file_keeps_its_place_and_moves_playlists_to_the_new_version()
    {
        var (admin, token) = await AdminAsync();
        int id = await UploadPdfAsync(admin, token, "handbook", pages: 3);
        await PostJsonAsync(admin, token, $"/admin/media/api/{id}", new { name = prefix + "handbook", tags = "hr" });
        int pl = await CreatePlaylistAsync(admin, token, "replace-pl", id);
        var old = await Db().Media.AsNoTracking().FirstAsync(m => m.Id == id);
        int version = (await Db().Playlists.AsNoTracking().FirstAsync(p => p.Id == pl)).Version;
        var tv = Client();
        string keyBefore = (await StateAsync(tv, null, "media", id)).GetProperty("content").GetProperty("key").GetString()!;

        var res = await UploadAsync(admin, token, "handbook-v2.pdf", PdfBytes, pages: 2, url: $"/admin/media/api/{id}/replace");
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        Assert.Equal(2, res.GetProperty("data").GetProperty("pages").GetInt32());

        var now = await Db().Media.AsNoTracking().FirstAsync(m => m.Id == id);
        Assert.Equal(prefix + "handbook", now.Name);   // name and tags stay, the upload's own name is ignored
        Assert.Equal("hr", now.Tags);
        Assert.Equal(2, now.Pages);
        Assert.NotEqual(old.StoredFile, now.StoredFile);
        // The old version stays for TVs finishing their round, then the sweep removes it.
        var oldFiles = Directory.EnumerateFiles(factory.MediaDir, old.StoredFile + "*").ToList();
        Assert.Equal(5, oldFiles.Count);   // original, thumbnail, 3 pages
        var store = factory.Services.GetRequiredService<MediaStore>();
        var known = (await Db().Media.AsNoTracking().Select(m => m.StoredFile).ToListAsync()).ToHashSet();
        store.SweepOrphans(known, TimeSpan.FromHours(1));
        Assert.All(oldFiles, f => Assert.True(File.Exists(f)));
        foreach (string f in oldFiles)
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-2));
        store.SweepOrphans(known, TimeSpan.FromHours(1));
        Assert.All(oldFiles, f => Assert.False(File.Exists(f)));
        Assert.Single(await Db().PlaylistItems.AsNoTracking().Where(i => i.PlaylistId == pl && i.MediaId == id).ToListAsync());
        Assert.True((await Db().Playlists.AsNoTracking().FirstAsync(p => p.Id == pl)).Version > version);
        Assert.Equal(2, (await StateAsync(tv, null, "playlist", pl)).GetProperty("content").GetProperty("items").GetArrayLength());
        Assert.NotEqual(keyBefore, (await StateAsync(tv, null, "media", id)).GetProperty("content").GetProperty("key").GetString());

        // Any kind may replace any kind (a picture becomes a PDF); a bad file changes nothing.
        int pic = await UploadImageAsync(admin, token, "to-pdf");
        res = await UploadAsync(admin, token, "x.pdf", PdfBytes, pages: 1, url: $"/admin/media/api/{pic}/replace");
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        Assert.Equal(SignageMedia.Pdf, (await Db().Media.AsNoTracking().FirstAsync(m => m.Id == pic)).Kind);
        res = await UploadAsync(admin, token, "x.exe", [1, 2], url: $"/admin/media/api/{pic}/replace");
        Assert.False(res.GetProperty("success").GetBoolean());
        Assert.Equal(SignageMedia.Pdf, (await Db().Media.AsNoTracking().FirstAsync(m => m.Id == pic)).Kind);
        res = await UploadAsync(admin, token, "x.png", Png, url: "/admin/media/api/999999/replace");
        Assert.False(res.GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Deleting_a_pdf_removes_its_pages_and_the_sweep_keeps_pages_of_known_pdfs()
    {
        var (admin, token) = await AdminAsync();
        int keep = await UploadPdfAsync(admin, token, "keep-doc", pages: 2);
        int gone = await UploadPdfAsync(admin, token, "gone-doc", pages: 2);
        string kept = (await Db().Media.AsNoTracking().FirstAsync(m => m.Id == keep)).StoredFile;
        string removed = (await Db().Media.AsNoTracking().FirstAsync(m => m.Id == gone)).StoredFile;
        string orphanPage = Path.Combine(factory.MediaDir, "22222222222222222222222222222222-4.pdf.p3.jpg");
        File.WriteAllText(orphanPage, "x");
        File.SetLastWriteTimeUtc(orphanPage, DateTime.UtcNow.AddHours(-2));
        foreach (string f in Directory.EnumerateFiles(factory.MediaDir, kept + "*"))
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-2));

        var res = await PostJsonAsync(admin, token, "/admin/media/api/delete", new { ids = new[] { gone } });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        Assert.Empty(Directory.EnumerateFiles(factory.MediaDir, removed + "*"));
        Assert.False(File.Exists(orphanPage));
        Assert.True(File.Exists(Path.Combine(factory.MediaDir, MediaStore.PageName(kept, 2))));
        Assert.True(File.Exists(Path.Combine(factory.MediaDir, kept)));
    }

    [Fact]
    public async Task Renaming_a_single_picked_file_changes_its_content_key()
    {
        var (admin, token) = await AdminAsync();
        int a = await UploadImageAsync(admin, token, "rename");
        var tv = Client();
        string before = (await StateAsync(tv, null, "media", a)).GetProperty("content").GetProperty("key").GetString()!;
        await PostJsonAsync(admin, token, $"/admin/media/api/{a}", new { name = prefix + "renamed-2" });
        string after = (await StateAsync(tv, null, "media", a)).GetProperty("content").GetProperty("key").GetString()!;
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task Too_long_location_says_location()
    {
        var (admin, token) = await AdminAsync();
        var res = await PostJsonAsync(admin, token, "/admin/screens/api/pair", new { code = "123456", name = "ok", location = new string('x', 101) });
        Assert.Contains("Vị trí", res.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Media_files_are_served_with_ranges_and_unknown_names_are_404()
    {
        var (admin, token) = await AdminAsync();
        int id = await UploadImageAsync(admin, token, "serve");
        string stored = (await Db().Media.AsNoTracking().FirstAsync(m => m.Id == id)).StoredFile;
        var tv = Client();

        var res = await tv.GetAsync("/tv/media/" + stored);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("image/png", res.Content.Headers.ContentType!.MediaType);
        Assert.Contains("immutable", res.Headers.CacheControl!.ToString());
        Assert.Equal(Png, await res.Content.ReadAsByteArrayAsync());

        using var range = new HttpRequestMessage(HttpMethod.Get, "/tv/media/" + stored);
        range.Headers.Range = new RangeHeaderValue(0, 3);
        var partial = await tv.SendAsync(range);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(4, (await partial.Content.ReadAsByteArrayAsync()).Length);

        Assert.Equal(HttpStatusCode.OK, (await tv.GetAsync("/tv/media/" + stored + MediaStore.ThumbSuffix)).StatusCode);
        foreach (string bad in new[] { "..%2Fappsettings.json", "appsettings.json", "0123456789abcdef0123456789abcdef.png", stored.ToUpperInvariant() })
            Assert.Equal(HttpStatusCode.NotFound, (await tv.GetAsync("/tv/media/" + bad)).StatusCode);
    }

    [Fact]
    public async Task Catalog_lists_playlists_and_media_for_the_picker()
    {
        var (admin, token) = await AdminAsync();
        int a = await UploadImageAsync(admin, token, "cat-a");
        int pid = await CreatePlaylistAsync(admin, token, "cat", a, a);
        var cat = await GetJsonAsync(Client(), "/tv/api/catalog");
        var p = cat.GetProperty("playlists").EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == pid);
        Assert.Equal(2, p.GetProperty("count").GetInt32());
        Assert.Equal(20, p.GetProperty("seconds").GetInt32());
        Assert.Contains(cat.GetProperty("media").EnumerateArray(), m => m.GetProperty("id").GetInt32() == a);
    }

    [Fact]
    public async Task Player_page_renders_and_admin_pages_need_login()
    {
        var client = Client();
        string html = await client.GetStringAsync("/tv");
        Assert.Contains("js/tv/player.js", html);
        Assert.Contains("id=\"tv-pair-code\"", html);
        Assert.DoesNotContain("vuexy", html);
        foreach (string page in new[] { "/admin/media", "/admin/playlists", "/admin/screens" })
        {
            var res = await client.GetAsync(page);
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        }
    }

    // ---- network allow list (AC-28) ------------------------------------------------------------------------------

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("2001:db8::1", false)]
    public void Allow_list_matches_ranges_and_single_addresses(string ip, bool allowed)
    {
        var o = new SignageOptions { AllowedNetworks = ["10.0.0.0/8", "192.168.0.0/16", "127.0.0.1", "::1", "not-an-ip"] };
        Assert.Equal(allowed, o.IsAllowed(IPAddress.Parse(ip)));
        Assert.False(o.IsAllowed(null));
        // No setting = private LAN ranges only, never the whole internet
        Assert.Equal(allowed, new SignageOptions().IsAllowed(IPAddress.Parse(ip)) && ip != "2001:db8::1");
        Assert.True(new SignageOptions { AllowedNetworks = ["*"] }.IsAllowed(IPAddress.Parse("8.8.8.8")));
    }

    [Fact]
    public async Task Tv_is_forbidden_outside_the_allow_list_but_admins_pass()
    {
        using var gated = new HubFactory();
        // TestServer has no remote address, so a real list shuts the anonymous player out.
        gated.Overrides["Signage:AllowedNetworks:0"] = "192.168.0.0/16";
        var anonymous = gated.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.GetAsync("/tv")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.GetAsync("/tv/api/catalog")).StatusCode);

        var admin = gated.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        string loginPage = await admin.GetStringAsync("/admin/account/login");
        await admin.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["employeeCode"] = HubFactory.SuperCode,
            ["password"] = HubFactory.SuperPassword,
            ["__RequestVerificationToken"] = HubFactory.Token(loginPage),
        }));
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/tv")).StatusCode);
    }

    [Theory]
    [InlineData(null, "LG webOS", "Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 Chrome/79")]
    [InlineData(null, "Raspberry Pi", "Mozilla/5.0 (X11; Linux aarch64) AppleWebKit/537.36 Chrome/120")]
    [InlineData(null, "Hisense VIDAA", "Mozilla/5.0 (Linux; VIDAA 6.0) AppleWebKit/537.36")]
    [InlineData(null, null, "")]
    public void Device_label_from_user_agent(string? _, string? expected, string ua) =>
        Assert.Equal(expected, ScreensController.Device(ua));
}
