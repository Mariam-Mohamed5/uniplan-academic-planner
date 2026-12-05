using UniPlan.Domain.Entities;

namespace UniPlan.Domain.Rules;

/// <summary>Lecture-time conflict detection (FR-VAL-07, BR-05).</summary>
public static class ScheduleRules
{
    public static readonly TimeOnly EarliestStart = new(7, 0);
    public static readonly TimeOnly LatestEnd = new(21, 0);

    public static bool Overlaps(LectureSchedule a, LectureSchedule b) =>
        a.Day == b.Day && a.StartTime < b.EndTime && b.StartTime < a.EndTime;

    public static bool Overlaps(IEnumerable<LectureSchedule> a, IEnumerable<LectureSchedule> b)
    {
        var bl = b as IReadOnlyCollection<LectureSchedule> ?? b.ToList();
        return a.Any(x => bl.Any(y => Overlaps(x, y)));
    }

    public static string ShortDay(DayOfWeek d) => d.ToString()[..3];

    /// <summary>Formats meetings like "Sun, Tue 08:00–10:00" (or one group per distinct time).</summary>
    public static string Describe(IEnumerable<LectureSchedule> meetings)
    {
        var groups = meetings
            .OrderBy(m => m.StartTime).ThenBy(m => DayOrder(m.Day))
            .GroupBy(m => (m.StartTime, m.EndTime))
            .Select(g => string.Join(", ", g.OrderBy(m => DayOrder(m.Day)).Select(m => ShortDay(m.Day)))
                         + " " + g.Key.StartTime.ToString("HH:mm") + "–" + g.Key.EndTime.ToString("HH:mm"));
        return string.Join("; ", groups);
    }

    /// <summary>Sorting with Sunday first (Egyptian/UAE academic week).</summary>
    public static int DayOrder(DayOfWeek d) => (int)d;
}
