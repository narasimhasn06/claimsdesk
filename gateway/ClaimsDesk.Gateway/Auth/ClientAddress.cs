using Microsoft.AspNetCore.Http;

namespace ClaimsDesk.Gateway.Auth;

/// <summary>Which visitor a request counts against for the rate limits.</summary>
/// <remarks>
/// Behind Render, the connection address is a rotating Cloudflare edge, and through Vercel the
/// Cloudflare client headers (True-Client-IP, CF-Connecting-IP) are Vercel's rotating servers.
/// The first X-Forwarded-For entry is the visitor in both cases (Day 17 log check), so it is used
/// when the gateway runs behind proxies. Locally there are no proxies and the connection address is used.
/// </remarks>
public static class ClientAddress
{
    public static string For(HttpContext ctx, bool behindProxy)
    {
        if (behindProxy)
        {
            var first = ctx.Request.Headers["X-Forwarded-For"].ToString().Split(',', 2)[0].Trim();
            if (first.Length is > 0 and <= 64) return first;
        }
        return ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
