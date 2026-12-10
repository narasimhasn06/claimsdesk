using System.Net;
using System.Text;

namespace ClaimsDesk.Claims.Tests;

[Collection(ClaimsApiCollection.Name)]
public class WeeklyReportEndpointTests(ClaimsFactory f)
{
    private HttpClient Client(string? key)
    {
        var c = f.CreateClient();
        if (key is not null) c.DefaultRequestHeaders.Add("X-Report-Key", key);
        return c;
    }

    [FactIfDb]
    public async Task No_key_or_a_wrong_key_gets_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(null).GetAsync("/internal/reports/weekly")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client("wrong").GetAsync("/internal/reports/weekly")).StatusCode);
    }

    [FactIfDb]
    public async Task With_the_key_the_report_comes_as_a_pdf_or_a_workbook()
    {
        var pdf = await Client(ClaimsFactory.ReportsKey).GetAsync("/internal/reports/weekly");
        pdf.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.Equal("%PDF", Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));

        var xlsx = await Client(ClaimsFactory.ReportsKey).GetAsync("/internal/reports/weekly?format=xlsx");
        xlsx.EnsureSuccessStatusCode();
        Assert.Contains("spreadsheetml", xlsx.Content.Headers.ContentType?.MediaType);
    }

    [FactIfDb]
    public async Task An_unknown_format_gets_400()
    {
        var res = await Client(ClaimsFactory.ReportsKey).GetAsync("/internal/reports/weekly?format=doc");
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [FactIfDb]
    public async Task The_signed_in_export_is_not_open_to_anyone()
    {
        var res = await f.CreateClient().GetAsync("/api/claims/reports/export?format=pdf");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
