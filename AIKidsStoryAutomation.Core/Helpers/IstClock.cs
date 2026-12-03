namespace AIKidsStoryAutomation.Core.Helpers;

/// <summary>
/// Centralized Indian Standard Time (IST = UTC+05:30) clock helper.
/// </summary>
public static class IstClock
{
    public static readonly TimeSpan IstOffset = TimeSpan.FromHours(5.5);

    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    /// <summary>
    /// Current DateTime in Indian Standard Time (IST).
    /// </summary>
    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, IstTimeZone);

    /// <summary>
    /// Converts a DateTime already representing IST into a DateTimeOffset with +05:30 offset (for YouTube API).
    /// </summary>
    public static DateTimeOffset ToIstOffset(DateTime istDateTime)
    {
        if (istDateTime < new DateTime(1900, 1, 1))
            istDateTime = Now;

        var unspecified = DateTime.SpecifyKind(istDateTime, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, IstOffset);
    }

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
        catch { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
    }
}
