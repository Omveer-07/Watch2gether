using System.Net.Http.Headers;
using Watch2Gether.Server.Services;
using Watch2Gether.Shared;

namespace Watch2Gether.Server.Endpoints;

public static class InternetMedia
{
    public static async Task StreamAsync(HttpContext context, RelayMovie movie, MediaBudget budget)
    {
        var response = context.Response;
        var token = context.RequestAborted;
        long first = 0, last = movie.Length - 1;
        response.Headers.AcceptRanges = "bytes";
        if (context.Request.Headers.TryGetValue("Range", out var range))
        {
            if (!RangeHeaderValue.TryParse(range.ToString(), out var parsed) ||
                !parsed.Unit.Equals("bytes", StringComparison.OrdinalIgnoreCase) || parsed.Ranges.Count != 1)
            {
                Unsatisfiable();
                return;
            }
            var part = parsed.Ranges.Single();
            first = part.From ?? Math.Max(0, movie.Length - part.To!.Value);
            if (part.From != null && part.To != null) last = Math.Min(last, part.To.Value);
            if (first > last)
            {
                Unsatisfiable();
                return;
            }
            response.StatusCode = 206;
            response.Headers.ContentRange = $"bytes {first}-{last}/{movie.Length}";
        }

        response.ContentType = "application/octet-stream";
        response.ContentLength = last - first + 1;
        if (HttpMethods.IsHead(context.Request.Method)) return;

        while (first <= last)
        {
            int count = (int)Math.Min(last - first + 1, RelayWire.Block);
            await budget.ReserveAsync(count, token);
            var data = await movie.ReadAsync(first, count, token);
            await response.Body.WriteAsync(data, token);
            first += data.Length;
        }

        void Unsatisfiable()
        {
            response.StatusCode = 416;
            response.Headers.ContentRange = $"bytes */{movie.Length}";
        }
    }
}
