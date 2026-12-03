using System.Globalization;

namespace YoutubeUtils;

/// <summary>
/// Formats timestamps in Indian Standard Time (IST) for console and email output.
/// </summary>
public static class IndianTime
{
    private static readonly TimeZoneInfo Ist = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");

    /// <summary>
    /// Formats a clock timestamp (e.g. the current time) as <c>HH:mm:ss</c> in IST.
    /// </summary>
    public static string Clock(DateTimeOffset value) =>
        TimeZoneInfo.ConvertTime(value, Ist).ToString("HH:mm:ss");

    /// <summary>
    /// Converts a YouTube RFC 3339 timestamp (UTC) to IST and formats it as an
    /// absolute, human-readable date/time, e.g. <c>03 Dec 2026, 19:37 IST</c>.
    /// Returns "unknown time" for a null/blank value, or the raw string when it cannot be parsed.
    /// </summary>
    public static string PublishedAt(string? value)
    {
        if (!TryParse(value, out var ist))
        {
            return Fallback(value);
        }

        return ist.ToString("dd MMM yyyy, HH:mm 'IST'", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Converts a YouTube RFC 3339 timestamp (UTC) to IST and formats it as a
    /// relative ("humane") string, e.g. <c>just now</c>, <c>5m ago</c>,
    /// <c>2h ago</c>, <c>yesterday</c>, <c>3d ago</c>. Older than a week falls
    /// back to an absolute date. Returns the same fallbacks as <see cref="PublishedAt"/>.
    /// </summary>
    public static string Humane(string? value)
    {
        if (!TryParse(value, out var ist))
        {
            return Fallback(value);
        }

        var delta = NowIst() - ist;

        if (delta < TimeSpan.FromSeconds(60))
        {
            return "just now";
        }

        if (delta < TimeSpan.FromHours(1))
        {
            return $"{(int)delta.TotalMinutes}m ago";
        }

        if (delta < TimeSpan.FromHours(24))
        {
            return $"{(int)delta.TotalHours}h ago";
        }

        if (delta < TimeSpan.FromHours(48))
        {
            return "yesterday";
        }

        if (delta < TimeSpan.FromDays(7))
        {
            return $"{(int)delta.TotalDays}d ago";
        }

        return ist.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
    }

    private static bool TryParse(string? value, out DateTimeOffset ist)
    {
        ist = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            return false;
        }

        ist = TimeZoneInfo.ConvertTime(parsed, Ist);
        return true;
    }

    private static string Fallback(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "unknown time" : value;

    private static DateTimeOffset NowIst() =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.Now, Ist);
}
