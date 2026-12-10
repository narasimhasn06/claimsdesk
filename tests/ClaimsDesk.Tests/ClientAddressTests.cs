using System.Net;
using ClaimsDesk.Gateway.Auth;
using Microsoft.AspNetCore.Http;

namespace ClaimsDesk.Tests;

public sealed class ClientAddressTests
{
    private static DefaultHttpContext Request(string remote, string? forwardedFor)
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        if (forwardedFor is not null) ctx.Request.Headers["X-Forwarded-For"] = forwardedFor;
        return ctx;
    }

    [Fact]
    public void Behind_proxies_the_first_forwarded_entry_is_the_visitor() =>
        Assert.Equal("49.206.18.73", ClientAddress.For(Request("172.68.174.74", "49.206.18.73, 13.201.57.154"), behindProxy: true));

    [Fact]
    public void Rotating_proxy_addresses_still_count_as_one_visitor() =>
        Assert.Equal(
            ClientAddress.For(Request("172.68.174.74", "49.206.18.73"), behindProxy: true),
            ClientAddress.For(Request("172.68.146.200", "49.206.18.73,3.109.132.52"), behindProxy: true));

    [Fact]
    public void Without_proxies_the_header_is_ignored() =>
        Assert.Equal("127.0.0.1", ClientAddress.For(Request("127.0.0.1", "1.2.3.4"), behindProxy: false));

    [Fact]
    public void Behind_proxies_without_the_header_the_connection_is_used() =>
        Assert.Equal("10.0.0.5", ClientAddress.For(Request("10.0.0.5", null), behindProxy: true));
}
