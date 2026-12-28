using Microsoft.AspNetCore.SignalR;
using System.Threading.RateLimiting;

namespace Watch2Gether.Server.Services;

// HTTP rate limiting covers negotiation. SignalR invocations share a single
// WebSocket, so admission attempts need their own budget across connections.
public sealed class HubLimits : IHubFilter, IDisposable
{
    private readonly PartitionedRateLimiter<string> calls =
        PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetFixedWindowLimiter(
            key, k => new FixedWindowRateLimiterOptions
            {
                PermitLimit = k.StartsWith("join:") ? 20 : 600,
                Window = TimeSpan.FromMinutes(1)
            }));

    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocation,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var ip = invocation.Context.GetHttpContext()?.Connection.RemoteIpAddress;
        bool admission = invocation.HubMethodName is "RequestJoin" or "CreateInternetRoom";
        using var lease = calls.AttemptAcquire((admission ? "join:" : "hub:") + ip);
        if (!lease.IsAcquired) throw new HubException("Request limit reached. Retry in a minute.");
        return await next(invocation);
    }

    public void Dispose() => calls.Dispose();
}
