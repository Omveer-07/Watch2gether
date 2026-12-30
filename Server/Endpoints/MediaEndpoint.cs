using Watch2Gether.Server.Services;

namespace Watch2Gether.Server.Endpoints;

static class MediaEndpoint
{
    public static async Task ServeAsync(Guid movieId, HttpContext context, RoomManager rooms, MediaBudget budget)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        var header = context.Request.Headers.Authorization.ToString();
        var grant = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? await rooms.AuthorizeAsync(movieId, header[7..])
            : null;
        if (grant is null)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        // Revoke in-flight requests too, including clients still buffering a large file.
        using var registration = grant.Revoked.Register(context.Abort);
        try
        {
            if (grant.Relay != null)
            {
                try { await InternetMedia.StreamAsync(context, grant.Relay, budget); }
                catch (Exception e) when (e is OperationCanceledException or IOException or System.Threading.Channels.ChannelClosedException)
                {
                    if (context.Response.HasStarted) context.Abort();
                    else
                    {
                        context.Response.Clear();
                        context.Response.StatusCode = 503;
                    }
                }
                return;
            }
            var path = grant.Path;
            if (context.Request.Query["quality"] == "saver")
            {
                if (grant.Saver == null)
                {
                    context.Response.StatusCode = 404;
                    return;
                }
                path = grant.Saver;
            }
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await Results.File(stream, "application/octet-stream", enableRangeProcessing: true)
                .ExecuteAsync(context);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (context.Response.HasStarted)
                context.Abort();
            else
                context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
    }
}
