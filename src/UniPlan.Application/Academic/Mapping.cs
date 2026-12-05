using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Rules;

namespace UniPlan.Application.Academic;

/// <summary>Entity-to-DTO mapping shared by services. Entities are never returned by the API.</summary>
public static class Mapping
{
    public static IReadOnlyList<MeetingDto> ToDtos(IEnumerable<LectureSchedule> meetings) =>
        meetings.OrderBy(m => ScheduleRules.DayOrder(m.Day)).ThenBy(m => m.StartTime)
            .Select(m => new MeetingDto(DayFormat.ToShort(m.Day), DayFormat.ToText(m.StartTime), DayFormat.ToText(m.EndTime)))
            .ToList();

    public static SectionDto ToDto(this Section s) => new(
        s.Id, s.Name, s.Capacity, s.EnrolledCount, s.SeatsLeft, s.IsOpen, s.Instructor, s.Room,
        ToDtos(s.Meetings), ScheduleRules.Describe(s.Meetings));

    public static IReadOnlyList<string> PrerequisiteCodes(this Course c) =>
        c.Prerequisites.Select(p => p.PrerequisiteCourse.Code).OrderBy(x => x, StringComparer.Ordinal).ToList();

    public static SemesterInfoDto ToDto(this Semester s, DateOnly today) => new(
        s.Id, s.Name, s.Season.ToString(), s.Year, s.IsCurrent, s.RegistrationStart, s.RegistrationEnd,
        s.DropStart, s.DropEnd, s.IsRegistrationOpen(today), s.IsDropOpen(today));

    /// <param name="section">Section to describe; defaults to the loaded navigation.</param>
    public static RegisteredCourseDto ToRegisteredDto(this Registration r, Section? section = null)
    {
        var s = section ?? r.Section;
        return new(r.Id, r.CourseId, r.CourseCodeSnapshot, r.CourseTitleSnapshot, r.CreditHoursSnapshot, r.SectionId,
            r.SectionNameSnapshot, s.Instructor, s.Room, ToDtos(s.Meetings), ScheduleRules.Describe(s.Meetings), r.RegisteredAtUtc);
    }

    /// <param name="semesterName">Semester name; defaults to the loaded navigation.</param>
    public static RegistrationHistoryDto ToHistoryDto(this Registration r, string? semesterName = null) => new(
        r.Id, r.CourseId, r.CourseCodeSnapshot, r.CourseTitleSnapshot, r.SectionNameSnapshot, r.SemesterId,
        semesterName ?? r.Semester.Name, r.CreditHoursSnapshot, r.Status.ToString(), r.RegisteredAtUtc, r.DroppedAtUtc, r.CompletedAtUtc);

    public static AdminRegistrationDto ToAdminDto(this Registration r) => new(
        r.Id, r.StudentProfileId, r.StudentProfile.StudentNumber, r.StudentProfile.FullName, r.StudentProfile.Email,
        r.CourseId, r.CourseCodeSnapshot, r.CourseTitleSnapshot, r.SectionId, r.SectionNameSnapshot, r.SemesterId,
        r.Semester.Name, r.CreditHoursSnapshot, r.Status.ToString(), r.RegisteredAtUtc, r.DroppedAtUtc, r.CompletedAtUtc);

    public static CourseBriefDto ToBrief(this Course c, int? semester) => new(c.Id, c.Code, c.Title, semester, c.CreditHours);
}
