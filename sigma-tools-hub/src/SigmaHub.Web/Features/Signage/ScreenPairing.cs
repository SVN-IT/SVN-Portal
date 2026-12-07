using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using SigmaHub.Web.Data;

namespace SigmaHub.Web.Features.Signage;

/// <summary>
/// Screen tokens and 6-digit pairing codes (REQ-002 business rule 1). A TV gets a long random token on its first visit and
/// keeps it in its browser. While no screen owns that token, the TV shows a short code; an admin types the code to bind the
/// token to a new screen. Codes live in memory only (one IIS server), expire after <see cref="CodeLifetime"/> and work once.
/// </summary>
public sealed class ScreenPairing
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    /// <summary>
    /// Open codes kept at most. Every new browser on /tv gets one; past the cap the oldest code is dropped (its TV simply gets
    /// a new one on its next call), so a flood of visitors can neither grow memory nor lock real TVs out.
    /// </summary>
    public const int MaxOpenCodes = 2000;

    readonly ConcurrentDictionary<string, (string TokenHash, DateTime Expires)> byCode = new();
    readonly ConcurrentDictionary<string, string> codeByToken = new();
    readonly object gate = new();

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    /// <summary>A token looks like one <see cref="NewToken"/> made (64 lowercase hex chars).</summary>
    public static bool IsToken(string? token) =>
        token is { Length: 64 } && token.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>The current code for this token, issuing a new one when there is none or it expired.</summary>
    public (string Code, DateTime Expires) CodeFor(string tokenHash)
    {
        lock (gate)
        {
            DateTime now = HubClock.Now;
            if (codeByToken.TryGetValue(tokenHash, out string? existing) && byCode.TryGetValue(existing, out var entry) && entry.Expires > now)
                return (existing, entry.Expires);
            Sweep(now);
            while (byCode.Count >= MaxOpenCodes)
            {
                var oldest = byCode.MinBy(kv => kv.Value.Expires);
                byCode.TryRemove(oldest.Key, out _);
                codeByToken.TryRemove(oldest.Value.TokenHash, out _);
            }
            string code;
            do
                code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            while (byCode.ContainsKey(code));
            var expires = now + CodeLifetime;
            byCode[code] = (tokenHash, expires);
            codeByToken[tokenHash] = code;
            return (code, expires);
        }
    }

    /// <summary>Takes the code (single use). Returns the token hash, or null when the code is unknown or expired.</summary>
    public string? Redeem(string? code)
    {
        code = (code ?? "").Replace(" ", "").Trim();
        lock (gate)
        {
            if (!byCode.TryRemove(code, out var entry))
                return null;
            codeByToken.TryRemove(entry.TokenHash, out _);
            return entry.Expires > HubClock.Now ? entry.TokenHash : null;
        }
    }

    void Sweep(DateTime now)
    {
        foreach (var (code, entry) in byCode)
        {
            if (entry.Expires <= now && byCode.TryRemove(code, out _))
                codeByToken.TryRemove(entry.TokenHash, out _);
        }
    }
}
