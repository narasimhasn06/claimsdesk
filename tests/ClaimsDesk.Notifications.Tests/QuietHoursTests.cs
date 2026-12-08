using ClaimsDesk.Notifications.Api.Sms;
using Xunit;

public class QuietHoursTests
{
    private static DateTime Utc(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, DateTimeKind.Utc);

    [Fact] public void No_quiet_hours_means_send_now() => Assert.Null(QuietHours.ReleaseAt(Utc(7, 12), null, null, "UTC"));
    [Fact] public void Equal_start_and_end_mean_no_quiet_hours() => Assert.Null(QuietHours.ReleaseAt(Utc(7, 12), 9, 9, "UTC"));
    [Fact] public void Outside_a_window_that_wraps_midnight_sends_now() => Assert.Null(QuietHours.ReleaseAt(Utc(7, 12), 21, 8, "UTC"));
    [Fact] public void The_end_hour_itself_is_allowed() => Assert.Null(QuietHours.ReleaseAt(Utc(7, 8), 21, 8, "UTC"));

    [Fact] public void The_start_hour_itself_is_quiet() =>
        Assert.Equal<DateTime?>(Utc(8, 8), QuietHours.ReleaseAt(Utc(7, 21), 21, 8, "UTC"));

    [Fact] public void Late_evening_waits_until_next_morning() =>
        Assert.Equal<DateTime?>(Utc(8, 8), QuietHours.ReleaseAt(Utc(7, 22), 21, 8, "UTC"));

    [Fact] public void Small_hours_wait_until_the_same_morning() =>
        Assert.Equal<DateTime?>(Utc(7, 8), QuietHours.ReleaseAt(Utc(7, 3), 21, 8, "UTC"));

    [Fact] public void A_window_inside_one_day_releases_at_its_end() =>
        Assert.Equal<DateTime?>(Utc(7, 14), QuietHours.ReleaseAt(Utc(7, 13), 12, 14, "UTC"));

    [Fact] public void A_window_inside_one_day_is_open_afterwards() => Assert.Null(QuietHours.ReleaseAt(Utc(7, 15), 12, 14, "UTC"));

    [Fact] public void The_patients_time_zone_decides()
    {
        // 22:00 UTC is 03:30 on Dec 8 in Kolkata, so a 21-to-8 window is open until 08:00 there = 02:30 UTC.
        Assert.Equal<DateTime?>(Utc(8, 2, 30), QuietHours.ReleaseAt(Utc(7, 22), 21, 8, "Asia/Kolkata"));
        // The same instant is 17:00 in New York: not quiet.
        Assert.Null(QuietHours.ReleaseAt(Utc(7, 22), 21, 8, "America/New_York"));
    }

    [Fact] public void A_blank_zone_means_UTC() =>
        Assert.Equal<DateTime?>(Utc(8, 8), QuietHours.ReleaseAt(Utc(7, 22), 21, 8, ""));

    [Theory]
    [InlineData("Asia/Kolkata", true)]
    [InlineData("America/New_York", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("Mars/Base", false)]
    public void Zone_validation(string? id, bool expected) => Assert.Equal(expected, QuietHours.IsValidZone(id));
}