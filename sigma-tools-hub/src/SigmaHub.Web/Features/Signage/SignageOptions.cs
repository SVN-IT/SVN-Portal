using System.Net;

namespace SigmaHub.Web.Features.Signage;

/// <summary>Config section <c>Signage</c> (REQ-002 business rules 3-4, AC-28).</summary>
public sealed class SignageOptions
{
    public const string Section = "Signage";

    /// <summary>
    /// Folder for uploaded files. Empty = default (Windows: C:\ProgramData\SigmaHub\Media, other OS: &lt;app&gt;/media).
    /// Keep it outside the site folder so unzipping a new release never touches the files.
    /// </summary>
    public string StoragePath { get; set; } = "";
    public int MaxFileMb { get; set; } = 500;
    public int MaxTotalGb { get; set; } = 50;
    /// <summary>
    /// CIDRs or single IPs allowed to open /tv and the media files without logging in. Empty (or no Signage section at all)
    /// = <see cref="PrivateNetworks"/>, so a forgotten setting never opens the files to the internet. "*" = everyone.
    /// </summary>
    public List<string> AllowedNetworks { get; set; } = [];

    public static readonly string[] PrivateNetworks = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.1", "::1", "fc00::/7", "fe80::/10"];

    public long MaxFileBytes => (long)MaxFileMb * 1024 * 1024;
    public long MaxTotalBytes => (long)MaxTotalGb * 1024 * 1024 * 1024;

    public string ResolveStoragePath(string contentRoot) =>
        StoragePath is { Length: > 0 } configured
            ? (Path.IsPathRooted(configured) ? configured : Path.GetFullPath(Path.Combine(contentRoot, configured)))
            : OperatingSystem.IsWindows()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SigmaHub", "Media")
                : Path.Combine(contentRoot, "media");

    /// <summary>True when the address may use the screen pages. Bad entries are ignored (they never open the gate).</summary>
    public bool IsAllowed(IPAddress? address)
    {
        IEnumerable<string> networks = AllowedNetworks.Count == 0 ? PrivateNetworks : AllowedNetworks;
        if (networks.Any(n => n.Trim() == "*"))
            return true;
        if (address == null)
            return false;
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        foreach (string entry in networks)
        {
            string text = entry.Trim();
            if (!text.Contains('/'))
                text += address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? "/32" : "/128";
            if (IPNetwork.TryParse(text, out var network) && network.Contains(address))
                return true;
        }
        return false;
    }
}
