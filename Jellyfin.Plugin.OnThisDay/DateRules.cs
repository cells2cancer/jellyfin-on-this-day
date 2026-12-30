using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.OnThisDay;

/// <summary>
/// The date logic, kept free of Jellyfin types so it can be tested on its own.
/// </summary>
public static class DateRules
{
    private const RegexOptions Options = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    private const string MonthNames =
        "jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?";

    // 2015-12-30, 2015.12.30, 2015_12_30, 2015 12 30
    private static readonly Regex _yearFirst = new(
        @"(?<!\d)(?<y>(?:19|20)\d{2})[-._ ](?<m>0?[1-9]|1[0-2])[-._ ](?<d>0?[1-9]|[12]\d|3[01])(?!\d)",
        Options);

    // 20151230, 20151230_101500, 20151230101500
    private static readonly Regex _yearFirstCompact = new(
        @"(?<!\d)(?<y>(?:19|20)\d{2})(?<m>0[1-9]|1[0-2])(?<d>0[1-9]|[12]\d|3[01])(?:\d{6})?(?!\d)",
        Options);

    // Dec 30 2015, December 30th, 2015
    private static readonly Regex _monthNameFirst = new(
        @"(?<![a-z])(?<mon>" + MonthNames + @")\.?[-._ ]*(?<d>0?[1-9]|[12]\d|3[01])(?:st|nd|rd|th)?,?[-._ ]+(?<y>(?:19|20)\d{2})(?!\d)",
        Options);

    // 30 Dec 2015, 30th of December 2015
    private static readonly Regex _dayMonthName = new(
        @"(?<!\d)(?<d>0?[1-9]|[12]\d|3[01])(?:st|nd|rd|th)?[-._ ]*(?:of[-._ ]+)?(?<mon>" + MonthNames + @")\.?,?[-._ ]+(?<y>(?:19|20)\d{2})(?!\d)",
        Options);

    // 12-30-2015 or 30-12-2015
    private static readonly Regex _yearLast = new(
        @"(?<!\d)(?<a>0?[1-9]|[12]\d|3[01])[-._ ](?<b>0?[1-9]|[12]\d|3[01])[-._ ](?<y>(?:19|20)\d{2})(?!\d)",
        Options);

    private static readonly Dictionary<string, int> _monthNumbers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jan"] = 1, ["feb"] = 2, ["mar"] = 3, ["apr"] = 4, ["may"] = 5, ["jun"] = 6,
        ["jul"] = 7, ["aug"] = 8, ["sep"] = 9, ["oct"] = 10, ["nov"] = 11, ["dec"] = 12
    };

    /// <summary>
    /// Gets a value indicating whether dates such as 03-04-2015 are read month first on this server.
    /// </summary>
    public static bool ServerPutsMonthFirst
    {
        get
        {
            var pattern = CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern;
            var month = pattern.IndexOf('M', StringComparison.Ordinal);
            var day = pattern.IndexOf('d', StringComparison.Ordinal);
            return month >= 0 && (day < 0 || month < day);
        }
    }

    /// <summary>
    /// Works out the calendar day of a date Jellyfin stored.
    /// A release date is saved as midnight; a recording time is a real moment and is read in the server's time zone.
    /// </summary>
    /// <param name="stored">The stored date.</param>
    /// <param name="zone">The server's time zone.</param>
    /// <param name="releaseDatesOnly">Only accept dates that have no time of day, which is how real release dates are saved.</param>
    /// <returns>The calendar day, or null.</returns>
    public static DateOnly? FromStoredDate(DateTime? stored, TimeZoneInfo zone, bool releaseDatesOnly)
    {
        if (stored is null || stored.Value.Year < 1850)
        {
            return null;
        }

        var value = stored.Value;
        var utc = value.Kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);

        if (utc.TimeOfDay == TimeSpan.Zero)
        {
            return DateOnly.FromDateTime(utc);
        }

        // A release date read as local midnight lands on a quarter hour in UTC. A time stamped into a file almost never does.
        if (releaseDatesOnly && (utc.Second != 0 || utc.Millisecond != 0 || utc.Minute % 15 != 0))
        {
            return null;
        }

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
    }

    /// <summary>
    /// Gets the calendar day of a file time in the server's time zone.
    /// </summary>
    /// <param name="fileTimeUtc">The file time.</param>
    /// <param name="zone">The server's time zone.</param>
    /// <returns>The calendar day, or null.</returns>
    public static DateOnly? FromFileTime(DateTime fileTimeUtc, TimeZoneInfo zone)
    {
        if (fileTimeUtc.Year < 1971)
        {
            return null;
        }

        var utc = fileTimeUtc.Kind == DateTimeKind.Local
            ? fileTimeUtc.ToUniversalTime()
            : DateTime.SpecifyKind(fileTimeUtc, DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
    }

    /// <summary>
    /// Finds a date written in a file's name, such as "2015-12-30 Christmas.mp4" or "VID_20151230_101500.mp4".
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <param name="today">Today; later dates are ignored.</param>
    /// <param name="monthFirst">Whether 03-04-2015 means March 4.</param>
    /// <returns>The date, or null.</returns>
    public static DateOnly? FromFileName(string? path, DateOnly today, bool monthFirst)
    {
        var name = LastSegment(path);
        if (name is null)
        {
            return null;
        }

        // Drop the extension (".mp4"), but not the end of a date such as "2015.12.30".
        var dot = name.LastIndexOf('.');
        if (dot > 0 && name.Length - dot <= 6 && HasLetter(name, dot + 1))
        {
            name = name[..dot];
        }

        return FromText(name, today, monthFirst);
    }

    /// <summary>
    /// Finds a date written in the name of the folder a file is in, such as "2015-12-30 Christmas".
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <param name="today">Today; later dates are ignored.</param>
    /// <param name="monthFirst">Whether 03-04-2015 means March 4.</param>
    /// <returns>The date, or null.</returns>
    public static DateOnly? FromFolderName(string? path, DateOnly today, bool monthFirst)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var trimmed = path.TrimEnd('/', '\\');
        var cut = trimmed.LastIndexOfAny(['/', '\\']);
        return cut <= 0 ? null : FromText(LastSegment(trimmed[..cut]), today, monthFirst);
    }

    /// <summary>
    /// Finds the first full date written in a piece of text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="today">Today; later dates are ignored.</param>
    /// <param name="monthFirst">Whether 03-04-2015 means March 4.</param>
    /// <returns>The date, or null.</returns>
    public static DateOnly? FromText(string? text, DateOnly today, bool monthFirst)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        foreach (Match match in _yearFirst.Matches(text))
        {
            if (TryBuild(Number(match, "y"), Number(match, "m"), Number(match, "d"), today, out var date))
            {
                return date;
            }
        }

        foreach (Match match in _yearFirstCompact.Matches(text))
        {
            if (TryBuild(Number(match, "y"), Number(match, "m"), Number(match, "d"), today, out var date))
            {
                return date;
            }
        }

        foreach (Match match in _monthNameFirst.Matches(text))
        {
            if (TryBuild(Number(match, "y"), MonthNumber(match), Number(match, "d"), today, out var date))
            {
                return date;
            }
        }

        foreach (Match match in _dayMonthName.Matches(text))
        {
            if (TryBuild(Number(match, "y"), MonthNumber(match), Number(match, "d"), today, out var date))
            {
                return date;
            }
        }

        foreach (Match match in _yearLast.Matches(text))
        {
            var a = Number(match, "a");
            var b = Number(match, "b");
            int month;
            int day;
            if (a > 12 && b <= 12)
            {
                day = a;
                month = b;
            }
            else if (b > 12 && a <= 12)
            {
                month = a;
                day = b;
            }
            else if (a <= 12 && b <= 12)
            {
                month = monthFirst ? a : b;
                day = monthFirst ? b : a;
            }
            else
            {
                continue;
            }

            if (TryBuild(Number(match, "y"), month, day, today, out var date))
            {
                return date;
            }
        }

        return null;
    }

    /// <summary>
    /// Decides whether a date falls on today's month and day in an earlier year.
    /// On February 28 of a year without a leap day, February 29 counts too.
    /// </summary>
    /// <param name="date">The date to test.</param>
    /// <param name="today">Today.</param>
    /// <returns>True if it is an anniversary today.</returns>
    public static bool IsOnThisDay(DateOnly date, DateOnly today)
    {
        if (date.Year >= today.Year)
        {
            return false;
        }

        if (date.Month == today.Month && date.Day == today.Day)
        {
            return true;
        }

        return date.Month == 2 && date.Day == 29
            && today.Month == 2 && today.Day == 28
            && !DateTime.IsLeapYear(today.Year);
    }

    /// <summary>
    /// Writes "1 year ago" or "30 years ago".
    /// </summary>
    /// <param name="years">The number of years.</param>
    /// <returns>The label.</returns>
    public static string YearsAgoLabel(int years)
    {
        return years == 1
            ? "1 year ago"
            : years.ToString(CultureInfo.InvariantCulture) + " years ago";
    }

    private static string? LastSegment(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var trimmed = path.TrimEnd('/', '\\');
        var cut = trimmed.LastIndexOfAny(['/', '\\']);
        var segment = cut >= 0 ? trimmed[(cut + 1)..] : trimmed;
        return segment.Length == 0 ? null : segment;
    }

    private static bool HasLetter(string text, int start)
    {
        for (var i = start; i < text.Length; i++)
        {
            if (char.IsLetter(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static int Number(Match match, string group)
    {
        return int.Parse(match.Groups[group].Value, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    private static int MonthNumber(Match match)
    {
        var name = match.Groups["mon"].Value;
        return name.Length >= 3 && _monthNumbers.TryGetValue(name[..3], out var month) ? month : 0;
    }

    private static bool TryBuild(int year, int month, int day, DateOnly today, out DateOnly date)
    {
        date = default;
        if (year < 1900 || month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return false;
        }

        date = new DateOnly(year, month, day);
        return date <= today;
    }
}
