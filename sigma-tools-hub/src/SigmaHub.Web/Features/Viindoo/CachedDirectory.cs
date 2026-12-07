using Microsoft.Extensions.Caching.Memory;

namespace SigmaHub.Web.Features.Viindoo;

/// <summary>
/// Shared caching rule of the Viindoo directories (overview section 8): a successful read is kept 1 hour, a failure is
/// remembered as unavailable for 1 minute, and concurrent callers share one load instead of hitting Viindoo together.
/// An empty read is treated as unreliable, i.e. unavailable (REQ-001 Q11): the company always has employees and departments,
/// so "nothing" means a broken read, and must not mark everyone as gone (AC-43) or reject every code for an hour.
/// </summary>
public sealed class CachedDirectory<TKey, TItem>(IMemoryCache cache, ILogger logger, string cacheKey, string what)
    where TKey : notnull
{
    public static readonly TimeSpan CacheTime = TimeSpan.FromHours(1);
    public static readonly TimeSpan RetryTime = TimeSpan.FromMinutes(1);

    readonly SemaphoreSlim loadLock = new(1, 1);

    public async Task<DirectoryResult<TKey, TItem>> GetAsync(Func<Task<IReadOnlyDictionary<TKey, TItem>>> load)
    {
        if (cache.TryGetValue(cacheKey, out DirectoryResult<TKey, TItem>? cached) && cached != null)
            return cached;
        await loadLock.WaitAsync();
        try
        {
            if (cache.TryGetValue(cacheKey, out cached) && cached != null)
                return cached;
            try
            {
                var items = await load();
                if (items.Count == 0)
                {
                    logger.LogWarning("Viindoo trả {What} rỗng, coi như không đọc được, thử lại sau {Retry}", what, RetryTime);
                    cache.Set(cacheKey, DirectoryResult<TKey, TItem>.Unavailable, RetryTime);
                    return DirectoryResult<TKey, TItem>.Unavailable;
                }
                var result = new DirectoryResult<TKey, TItem>(true, items);
                cache.Set(cacheKey, result, CacheTime);
                return result;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không đọc được {What} từ Viindoo, thử lại sau {Retry}", what, RetryTime);
                cache.Set(cacheKey, DirectoryResult<TKey, TItem>.Unavailable, RetryTime);
                return DirectoryResult<TKey, TItem>.Unavailable;
            }
        }
        finally
        {
            loadLock.Release();
        }
    }
}
