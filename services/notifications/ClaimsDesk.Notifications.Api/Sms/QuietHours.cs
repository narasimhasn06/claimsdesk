namespace ClaimsDesk.Notifications.Api.Sms;

public static class QuietHours
{
    public static bool IsValidZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return true;          // blank means UTC
        try { TimeZoneInfo.FindSystemTimeZoneById(id); return true; }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return false; }
    }

    private static TimeZoneInfo Zone(string? id) =>
        !string.IsNullOrWhiteSpace(id) && IsValidZone(id) ? TimeZoneInfo.FindSystemTimeZoneById(id) : TimeZoneInfo.Utc;

    // null: fine to send now. Otherwise the UTC time the quiet period ends.
    public static DateTime? ReleaseAt(DateTime utcNow, int? startHour, int? endHour, string? timeZone)
    {
        if (startHour is not int start || endHour is not int end || start == end) return null;
        var zone = Zone(timeZone);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), zone);
        var quiet = start < end ? local.Hour >= start && local.Hour < end
                                : local.Hour >= start || local.Hour < end;      // a window that wraps past midnight
        if (!quiet) return null;

        var release = DateTime.SpecifyKind(local.Date.AddHours(end), DateTimeKind.Unspecified);
        if (release <= local) release = release.AddDays(1);
        try { return TimeZoneInfo.ConvertTimeToUtc(release, zone); }
        catch (ArgumentException) { return TimeZoneInfo.ConvertTimeToUtc(release.AddHours(1), zone); }   // an hour skipped by a clock change
    }
}