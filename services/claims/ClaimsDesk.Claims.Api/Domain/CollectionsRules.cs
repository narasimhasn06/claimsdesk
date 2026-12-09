namespace ClaimsDesk.Claims.Api.Domain;

public sealed record Collected(DateTime On, decimal Amount, string Payer, bool FromPatient);
public sealed record DayTotal(DateOnly Day, decimal Insurer, decimal Patient);
public sealed record PayerTotal(string Payer, decimal Insurer, decimal Patient);

public static class CollectionsRules
{
    /// <summary>since is a date at midnight; the window is `days` days from it. Money outside the window is ignored.</summary>
    public static (List<DayTotal> PerDay, List<PayerTotal> ByPayer) Build(IEnumerable<Collected> items, DateTime since, int days)
    {
        var end = since.AddDays(days);
        var list = items.Where(i => i.On >= since && i.On < end).ToList();

        var perDay = Enumerable.Range(0, days)
            .Select(i => DateOnly.FromDateTime(since.AddDays(i)))
            .Select(d =>
            {
                var day = list.Where(x => DateOnly.FromDateTime(x.On) == d).ToList();
                return new DayTotal(d,
                    day.Where(x => !x.FromPatient).Sum(x => x.Amount),
                    day.Where(x => x.FromPatient).Sum(x => x.Amount));
            })
            .ToList();

        var byPayer = list.GroupBy(x => x.Payer).OrderBy(g => g.Key)
            .Select(g => new PayerTotal(g.Key,
                g.Where(x => !x.FromPatient).Sum(x => x.Amount),
                g.Where(x => x.FromPatient).Sum(x => x.Amount)))
            .ToList();

        return (perDay, byPayer);
    }
}
