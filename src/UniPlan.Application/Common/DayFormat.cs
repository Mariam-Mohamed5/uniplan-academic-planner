using System.Globalization;

namespace UniPlan.Application.Common;

/// <summary>API day/time formats: days as "Sun".."Sat", times as "HH:mm".</summary>
public static class DayFormat
{
    private static readonly Dictionary<string, DayOfWeek> Days = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sun"] = DayOfWeek.Sunday, ["Mon"] = DayOfWeek.Monday, ["Tue"] = DayOfWeek.Tuesday,
        ["Wed"] = DayOfWeek.Wednesday, ["Thu"] = DayOfWeek.Thursday, ["Fri"] = DayOfWeek.Friday,
        ["Sat"] = DayOfWeek.Saturday
    };

    public static bool TryParseDay(string? value, out DayOfWeek day)
    {
        day = default;
        return value is not null && Days.TryGetValue(value.Trim(), out day);
    }

    public static DayOfWeek ParseDay(string value) =>
        TryParseDay(value, out var d) ? d : throw new RequestValidationException("day", $"Unknown day '{value}'.");

    public static string ToShort(DayOfWeek day) => day.ToString()[..3];

    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    public static TimeOnly ParseTime(string value) =>
        TryParseTime(value, out var t) ? t : throw new RequestValidationException("time", $"Time '{value}' must use HH:mm.");

    public static string ToText(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
}
