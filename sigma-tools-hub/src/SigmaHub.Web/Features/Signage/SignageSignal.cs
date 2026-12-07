using Microsoft.AspNetCore.Mvc.Filters;

namespace SigmaHub.Web.Features.Signage;

/// <summary>
/// Wakes every TV right away when an admin changes something (playlist, screen, reload, library), instead of waiting for
/// the TV's next 30-second call. TVs listen on /tv/api/events (Server-Sent Events) and then fetch their state as usual.
/// </summary>
public sealed class SignageSignal
{
    TaskCompletionSource next = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes at the next <see cref="Ping"/>.</summary>
    public Task Next => Volatile.Read(ref next).Task;

    public void Ping() =>
        Interlocked.Exchange(ref next, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
}

/// <summary>
/// "Restart the TV": a full page reload asked by an admin, for when the page itself must change (new look after a deploy)
/// or is stuck. Kept in memory only: after an app restart nothing is pending, and a TV only reloads when it sees a new
/// non-empty value, so restarting the app never reloads every TV.
/// </summary>
public sealed class ScreenResets
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> asked = new();

    public void Ask(int screenId) => asked[screenId] = DateTime.UtcNow.ToString("O");

    public string? For(int screenId) => asked.TryGetValue(screenId, out var at) ? at : null;

    public void Forget(int screenId) => asked.TryRemove(screenId, out _);
}

/// <summary>On the admin signage controllers: every POST (create, save, delete, pair, reload...) pings the TVs.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class PingScreensAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var done = await next();
        if (HttpMethods.IsPost(context.HttpContext.Request.Method) && done.Exception == null)
            context.HttpContext.RequestServices.GetRequiredService<SignageSignal>().Ping();
    }
}
