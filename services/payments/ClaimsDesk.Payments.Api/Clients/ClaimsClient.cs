using System.Net;
using System.Net.Http.Json;
using ClaimsDesk.Payments.Api.Razorpay;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Payments.Api.Clients;

public sealed record ClaimBalance(int ClaimId, string ClaimNumber, int PatientId, decimal? BalanceDue);
public sealed record ApplyPayment(string PaymentId, int ClaimId, decimal Amount, string Currency);
public sealed record ClaimsPaymentRow(string PaymentId, int ClaimId, decimal Amount, string Currency);

public interface IClaimsClient
{
    Task<ClaimBalance?> GetBalanceAsync(int claimId, CancellationToken ct);
    Task<bool> ApplyPaymentAsync(ApplyPayment payment, CancellationToken ct);
    Task<List<ClaimsPaymentRow>> ListPatientPaymentsAsync(CancellationToken ct);
}

public sealed class ClaimsClient : IClaimsClient
{
    private readonly HttpClient http;

    public ClaimsClient(HttpClient http, IOptions<InternalOptions> options)
    {
        this.http = http;
        http.BaseAddress = new Uri(options.Value.ClaimsUrl);
        http.Timeout = TimeSpan.FromSeconds(10);
        http.DefaultRequestHeaders.Add("X-Internal-Secret", options.Value.Secret);
    }

    public async Task<ClaimBalance?> GetBalanceAsync(int claimId, CancellationToken ct)
    {
        using var res = await http.GetAsync($"internal/claims/{claimId}/balance", ct);
        if (res.StatusCode == HttpStatusCode.NotFound) return null;
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<ClaimBalance>(ct);
    }

    public async Task<bool> ApplyPaymentAsync(ApplyPayment payment, CancellationToken ct)
    {
        using var res = await http.PostAsJsonAsync("internal/patient-payments", payment, ct);
        return res.IsSuccessStatusCode;
    }

    public async Task<List<ClaimsPaymentRow>> ListPatientPaymentsAsync(CancellationToken ct)
    {
        using var res = await http.GetAsync("internal/patient-payments", ct);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<List<ClaimsPaymentRow>>(ct) ?? [];
    }
}