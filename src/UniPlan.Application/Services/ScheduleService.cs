using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Domain.Rules;

namespace UniPlan.Application.Services;

public interface IScheduleService
{
    Task<WeeklyScheduleDto> GetWeeklyScheduleAsync(Guid userId, CancellationToken ct = default);
}

/// <summary>Weekly schedule built from active registrations, so it always reflects registering and dropping (SRS 3.8).</summary>
public sealed class ScheduleService(SnapshotLoader loader) : IScheduleService
{
    public async Task<WeeklyScheduleDto> GetWeeklyScheduleAsync(Guid userId, CancellationToken ct = default)
    {
        var s = await loader.LoadAsync(userId, ct);
        var entries = s.ActiveRegistrations
            .SelectMany(r => r.Section.Meetings.Select(m => (r, m)))
            .OrderBy(x => ScheduleRules.DayOrder(x.m.Day)).ThenBy(x => x.m.StartTime)
            .Select(x => new ScheduleEntryDto(
                x.r.Id, x.r.CourseId, x.r.CourseCodeSnapshot, x.r.CourseTitleSnapshot, x.r.SectionNameSnapshot,
                DayFormat.ToShort(x.m.Day), DayFormat.ToText(x.m.StartTime), DayFormat.ToText(x.m.EndTime),
                x.r.Section.Room, x.r.Section.Instructor))
            .ToList();
        return new WeeklyScheduleDto(s.CurrentSemester?.Name, s.RegisteredCreditHours, entries);
    }
}
