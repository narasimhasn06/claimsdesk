using Microsoft.AspNetCore.Mvc.Testing;

namespace ClaimsDesk.Tests;

public sealed class GatewayFactory : WebApplicationFactory<Program>
{
    public const string Password = "Test-Password-123!";

    public GatewayFactory()
    {
        // environment variables are read when the gateway builds its configuration
        Environment.SetEnvironmentVariable("Jwt__SigningKey", "test-only-signing-key-at-least-32-bytes-long!");
        Environment.SetEnvironmentVariable("Seed__DefaultPassword", Password);
        Environment.SetEnvironmentVariable("ConnectionStrings__Identity",
            Environment.GetEnvironmentVariable("TEST_DB")
            ?? throw new InvalidOperationException("Set TEST_DB to a Postgres connection string for claimsdesk_test."));
    }
}