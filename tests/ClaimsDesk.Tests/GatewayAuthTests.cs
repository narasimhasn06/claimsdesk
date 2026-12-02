using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ClaimsDesk.Tests;

public sealed class GatewayAuthTests(GatewayFactory factory) : IClassFixture<GatewayFactory>
{
    [Fact]
    public async Task Health_is_public()
    {
        var res = await factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Theory]
    [InlineData("/api/claims")]
    [InlineData("/api/documents")]
    [InlineData("/api/auth/me")]
    public async Task Protected_routes_need_a_token(string path)
    {
        var res = await factory.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Login_returns_a_token_and_no_store_header()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { email = "biller@summitbilling.test", password = GatewayFactory.Password });
        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrEmpty(body.GetProperty("accessToken").GetString()));
        Assert.Contains("no-store", res.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Wrong_password_is_refused()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new { email = "biller@summitbilling.test", password = "Wrong-Password-1!" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}