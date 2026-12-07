using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace SigmaHub.Web.Features.Signage;

/// <summary>
/// Signage files on disk (REQ-002 business rule 3). Each upload gets a random name, so URLs never change meaning and can
/// be cached forever by the TVs. The thumbnail sits next to it as <c>{name}.thumb.jpg</c>.
/// A PDF keeps its original as <c>{hex}-{pages}.pdf</c> and one picture per page as <c>{hex}-{pages}.pdf.p{n}.jpg</c>
/// (made in the admin's browser, TVs cannot show PDFs). The page count lives in the name, so it needs no column of its own.
/// </summary>
public sealed partial class MediaStore(IOptionsMonitor<SignageOptions> options, IWebHostEnvironment env)
{
    public const string ThumbSuffix = ".thumb.jpg";

    /// <summary>Accepted uploads: extension → (kind, content type). Anything else is refused (AC-2).</summary>
    public static readonly IReadOnlyDictionary<string, (string Kind, string ContentType)> Types =
        new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = (SignageMedia.Image, "image/jpeg"),
            [".jpeg"] = (SignageMedia.Image, "image/jpeg"),
            [".png"] = (SignageMedia.Image, "image/png"),
            [".webp"] = (SignageMedia.Image, "image/webp"),
            [".gif"] = (SignageMedia.Image, "image/gif"),
            [".mp4"] = (SignageMedia.Video, "video/mp4"),
            [".webm"] = (SignageMedia.Video, "video/webm"),
            [".pdf"] = (SignageMedia.Pdf, "application/pdf"),
        };

    /// <summary>Most pages one PDF may have (each page is a picture the TV downloads).</summary>
    public const int MaxPages = 300;

    public string Root
    {
        get
        {
            string root = options.CurrentValue.ResolveStoragePath(env.ContentRootPath);
            Directory.CreateDirectory(root);
            return root;
        }
    }

    [GeneratedRegex(@"^[0-9a-f]{32}(-[1-9][0-9]{0,3})?\.[a-z0-9]{2,5}(\.thumb\.jpg|\.p[1-9][0-9]{0,3}\.jpg)?$")]
    private static partial Regex SafeName();

    /// <summary>Any file this store writes, temp files included. Nothing else in the folder is ever deleted.</summary>
    [GeneratedRegex(@"^(?<owner>[0-9a-f]{32}(-[1-9][0-9]{0,3})?\.[a-z0-9]{2,5})(\.thumb\.jpg|\.p[1-9][0-9]{0,3}\.jpg)?(\.part)?$")]
    private static partial Regex OwnName();

    [GeneratedRegex(@"^[0-9a-f]{32}-(?<pages>[1-9][0-9]{0,3})\.pdf$")]
    private static partial Regex PdfName();

    /// <summary>Pages of a stored PDF (read from its name), 0 for any other file.</summary>
    public static int PagesOf(string storedName)
    {
        var m = PdfName().Match(storedName);
        return m.Success ? int.Parse(m.Groups["pages"].Value) : 0;
    }

    /// <summary>Stored name of page <paramref name="n"/> (1-based) of a stored PDF.</summary>
    public static string PageName(string storedPdf, int n) => storedPdf + ".p" + n + ".jpg";

    /// <summary>Full path of a stored file or thumbnail, or null when the name is not one this store could have made.</summary>
    public string? PathOf(string storedName)
    {
        if (!SafeName().IsMatch(storedName))
            return null;
        string path = Path.Combine(Root, storedName);
        return File.Exists(path) ? path : null;
    }

    public static string NewName(string extension) => Guid.NewGuid().ToString("N") + extension.ToLowerInvariant();

    public static string NewPdfName(int pages) => Guid.NewGuid().ToString("N") + "-" + pages + ".pdf";

    public async Task SaveAsync(string storedName, Stream content, CancellationToken ct = default)
    {
        string path = Path.Combine(Root, storedName);
        string temp = path + ".part";
        try
        {
            await using (var file = File.Create(temp))
                await content.CopyToAsync(file, ct);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>
    /// Deletes the file, its thumbnail and its pages; missing files are fine. Never throws: on Windows a file a TV is downloading
    /// right now cannot be deleted, it is left behind and <see cref="SweepOrphans"/> removes it later.
    /// </summary>
    public void Delete(string storedName)
    {
        if (!SafeName().IsMatch(storedName))
            return;
        foreach (string name in FilesOf(storedName))
        {
            TryDelete(Path.Combine(Root, name));
            TryDelete(Path.Combine(Root, name + ".part"));
        }
    }

    /// <summary>
    /// Marks the files of a replaced version as fresh, so <see cref="SweepOrphans"/> keeps them for its minimum age: a TV
    /// still finishing its round of a playlist needs the old pages until it moves to the new version.
    /// </summary>
    public void Retire(string storedName)
    {
        if (!SafeName().IsMatch(storedName))
            return;
        foreach (string name in FilesOf(storedName))
        {
            try
            {
                string path = Path.Combine(Root, name);
                if (File.Exists(path))
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Left as is: at worst the sweep removes it sooner.
            }
        }
    }

    /// <summary>
    /// Removes files no media row points to (left by a delete that hit a locked file, or by an upload that died) once they
    /// are older than <paramref name="minAge"/>, so uploads in progress are never touched.
    /// </summary>
    public int SweepOrphans(IReadOnlySet<string> knownStoredFiles, TimeSpan minAge)
    {
        int removed = 0;
        DateTime cutoff = DateTime.UtcNow - minAge;
        foreach (string path in Directory.EnumerateFiles(Root))
        {
            var m = OwnName().Match(Path.GetFileName(path));
            if (!m.Success)
                continue;
            string owner = m.Groups["owner"].Value;
            if (knownStoredFiles.Contains(owner) || File.GetLastWriteTimeUtc(path) > cutoff)
                continue;
            if (TryDelete(path))
                removed++;
        }
        return removed;
    }

    /// <summary>The file, its thumbnail and its pages.</summary>
    static IEnumerable<string> FilesOf(string storedName)
    {
        yield return storedName;
        yield return storedName + ThumbSuffix;
        for (int n = 1; n <= PagesOf(storedName); n++)
            yield return PageName(storedName, n);
    }

    static bool TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
