using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Claims.Api.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using Npgsql;
using Xunit;

public sealed class FactIfDbAttribute : FactAttribute
{
    public FactIfDbAttribute()
    {
        if (Environment.GetEnvironmentVariable("TEST_DB") is null) Skip = "Set TEST_DB to run the database tests.";
    }
}

public sealed class ClaimsFactory : WebApplicationFactory<Program>
{
    public const string InternalSecret = "test-only-internal-secret";
    public const string ReportsKey = "test-only-reports-key";

    /// <summary>TEST_DB_PROVIDER=SqlServer runs the database tests on SQL Server; anything else means Postgres.</summary>
    public static bool IsSqlServer =>
        string.Equals(Environment.GetEnvironmentVariable("TEST_DB_PROVIDER"), "SqlServer", StringComparison.OrdinalIgnoreCase);

    /// <summary>TEST_DB_PROVIDER=MySql runs the database tests on MySQL.</summary>
    public static bool IsMySql =>
        string.Equals(Environment.GetEnvironmentVariable("TEST_DB_PROVIDER"), "MySql", StringComparison.OrdinalIgnoreCase);

    public ClaimsFactory()
    {
        var cs = Environment.GetEnvironmentVariable("TEST_DB");
        if (cs is null) return;                                  // the tests skip themselves
        if (IsSqlServer)
        {
            var s = new SqlConnectionStringBuilder(cs);
            s.InitialCatalog += "_claims";                       // its own database
            Environment.SetEnvironmentVariable("ConnectionStrings__Claims", s.ConnectionString);
            Environment.SetEnvironmentVariable("Database__Provider", "SqlServer");
        }
        else if (IsMySql)
        {
            var m = new MySqlConnectionStringBuilder(cs);
            m.Database += "_claims";                             // its own database
            Environment.SetEnvironmentVariable("ConnectionStrings__Claims", m.ConnectionString);
            Environment.SetEnvironmentVariable("Database__Provider", "MySql");
        }
        else
        {
            var b = new NpgsqlConnectionStringBuilder(cs);
            b.Database += "_claims";                             // its own database
            Environment.SetEnvironmentVariable("ConnectionStrings__Claims", b.ConnectionString);
            Environment.SetEnvironmentVariable("Database__Provider", "Postgres");
        }
        Environment.SetEnvironmentVariable("Jwt__SigningKey", "test-only-signing-key-at-least-32-bytes-long!");
        Environment.SetEnvironmentVariable("Encryption__Key", Convert.ToBase64String(new byte[32].Select(_ => (byte)7).ToArray()));
        Environment.SetEnvironmentVariable("Encryption__HashKey", Convert.ToBase64String(new byte[32].Select(_ => (byte)9).ToArray()));
        Environment.SetEnvironmentVariable("Internal__Secret", InternalSecret);
        Environment.SetEnvironmentVariable("Reports__Key", ReportsKey);
    }

    // A Paid claim: allowed 100.00, insurer paid 80.00, so the patient owes 20.00.
    public async Task<int> AddPaidClaimAsync()
    {
        using var scope = Services.GetRequiredService<IServiceScopeFactory>().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDb>();
        var tag = Guid.NewGuid().ToString("N");
        var payer = new Payer { Name = "Test Payer", PayerCode = "T" + tag[..8] };
        var patient = new Patient
        {
            FirstName = "Test", LastName = "Patient", DateOfBirth = new DateOnly(1980, 1, 1),
            MemberId = tag, MemberIdHash = tag, Payer = payer
        };
        var claim = new InsuranceClaim
        {
            ClaimNumber = "T-" + tag, Patient = patient, Payer = payer, DateOfService = new DateOnly(2026, 11, 1),
            Status = ClaimStatus.Paid, BilledAmount = 120m, AllowedAmount = 100m, PaidAmount = 80m,
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        db.Claims.Add(claim);
        await db.SaveChangesAsync();
        return claim.Id;
    }
}

// One shared host for every endpoint test class: two hosts starting at once would both run the
// migrations and the seed on a fresh database and collide (seen in CI).
[CollectionDefinition(ClaimsApiCollection.Name)]
public sealed class ClaimsApiCollection : ICollectionFixture<ClaimsFactory>
{
    public const string Name = "Claims API";
}

[Collection(ClaimsApiCollection.Name)]
public class InternalPaymentEndpointTests(ClaimsFactory f)
{
    private HttpClient Client(string? secret = ClaimsFactory.InternalSecret)
    {
        var c = f.CreateClient();
        if (secret is not null) c.DefaultRequestHeaders.Add("X-Internal-Secret", secret);
        return c;
    }

    private static async Task<JsonElement> Body(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static object Payment(string paymentId, int claimId, decimal amount) =>
        new { paymentId, claimId, amount, currency = "USD" };

    [FactIfDb]
    public async Task No_secret_or_a_wrong_secret_gets_401()
    {
        var id = await f.AddPaidClaimAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(null).GetAsync($"/internal/claims/{id}/balance")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client("wrong").GetAsync($"/internal/claims/{id}/balance")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Client(null).PostAsJsonAsync("/internal/patient-payments", Payment("pay_x", id, 5m))).StatusCode);
    }

    [FactIfDb]
    public async Task Balance_is_allowed_minus_insurer_paid()
    {
        var id = await f.AddPaidClaimAsync();
        var res = await Client().GetAsync($"/internal/claims/{id}/balance");
        res.EnsureSuccessStatusCode();
        Assert.Equal(20m, (await Body(res)).GetProperty("balanceDue").GetDecimal());
    }

    [FactIfDb]
    public async Task A_payment_is_applied_once_and_a_replay_changes_nothing()
    {
        var id = await f.AddPaidClaimAsync();
        var payId = "pay_" + Guid.NewGuid().ToString("N")[..16];
        var client = Client();

        var first = await client.PostAsJsonAsync("/internal/patient-payments", Payment(payId, id, 5m));
        first.EnsureSuccessStatusCode();
        var firstBody = await Body(first);
        Assert.True(firstBody.GetProperty("applied").GetBoolean());
        Assert.Equal(15m, firstBody.GetProperty("balanceDue").GetDecimal());

        var again = await client.PostAsJsonAsync("/internal/patient-payments", Payment(payId, id, 5m));
        again.EnsureSuccessStatusCode();
        Assert.False((await Body(again)).GetProperty("applied").GetBoolean());

        var balance = await Body(await client.GetAsync($"/internal/claims/{id}/balance"));
        Assert.Equal(15m, balance.GetProperty("balanceDue").GetDecimal());       // 5.00 counted once
    }

    [FactIfDb]
    public async Task A_non_positive_amount_gets_400()
    {
        var id = await f.AddPaidClaimAsync();
        var res = await Client().PostAsJsonAsync("/internal/patient-payments", Payment("pay_zero", id, 0m));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [FactIfDb]
    public async Task An_unknown_claim_gets_404()
    {
        var res = await Client().PostAsJsonAsync("/internal/patient-payments",
            Payment("pay_" + Guid.NewGuid().ToString("N")[..16], 2_000_000_000, 5m));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [FactIfDb]
    public async Task The_list_of_applied_payments_needs_the_secret()
    {
        var id = await f.AddPaidClaimAsync();
        var payId = "pay_" + Guid.NewGuid().ToString("N")[..16];
        (await Client().PostAsJsonAsync("/internal/patient-payments", Payment(payId, id, 5m))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(null).GetAsync("/internal/patient-payments")).StatusCode);

        var list = await Body(await Client().GetAsync("/internal/patient-payments"));
        Assert.Contains(list.EnumerateArray(), e => e.GetProperty("paymentId").GetString() == payId);
    }
}
