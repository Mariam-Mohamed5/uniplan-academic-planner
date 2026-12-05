using UniPlan.Application.Abstractions;
using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Validation;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Rules;

namespace UniPlan.Application.Services.Admin;

public interface IAdminSectionService
{
    Task<IReadOnlyList<AdminSectionDto>> GetSectionsAsync(int? semesterId, int? courseId, CancellationToken ct = default);
    Task<AdminSectionDto> GetSectionAsync(int id, CancellationToken ct = default);
    Task<AdminSectionDto> CreateAsync(SectionUpsertRequest request, CancellationToken ct = default);
    Task<AdminSectionDto> UpdateAsync(int id, SectionUpsertRequest request, CancellationToken ct = default);
    Task<AdminSectionDto> SetCapacityAsync(int id, int capacity, CancellationToken ct = default);
    Task<AdminSectionDto> SetOpenAsync(int id, bool isOpen, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<SectionStudentDto>> GetStudentsAsync(int id, CancellationToken ct = default);
}

/// <summary>Sections, capacity and lecture times (FR-ADM-07..10, 16). Existing registrations are protected (BR-12).</summary>
public sealed class AdminSectionService(
    ISectionRepository sections,
    ICourseRepository courses,
    ISemesterRepository semesters,
    IRegistrationRepository registrations,
    IUnitOfWork uow) : IAdminSectionService
{
    public async Task<IReadOnlyList<AdminSectionDto>> GetSectionsAsync(int? semesterId, int? courseId, CancellationToken ct = default)
    {
        var semester = semesterId is { } id
            ? await semesters.GetByIdAsync(id, ct) ?? throw new NotFoundException("Semester not found.")
            : await semesters.GetCurrentAsync(ct);
        if (semester is null) return Array.Empty<AdminSectionDto>();
        var list = await sections.GetBySemesterAsync(semester.Id, courseId, ct);
        return list.OrderBy(s => s.Course.Code, StringComparer.Ordinal).ThenBy(s => s.Name, StringComparer.Ordinal)
            .Select(s => ToDto(s, semester)).ToList();
    }

    public async Task<AdminSectionDto> GetSectionAsync(int id, CancellationToken ct = default)
    {
        var s = await sections.GetByIdAsync(id, ct) ?? throw new NotFoundException("Section not found.");
        return ToDto(s, s.Semester);
    }

    public async Task<AdminSectionDto> CreateAsync(SectionUpsertRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new SectionUpsertValidator(), request);
        var course = await courses.GetByIdWithDetailsAsync(request.CourseId, ct) ?? throw new NotFoundException("Course not found.");
        var semester = request.SemesterId is { } sid
            ? await semesters.GetByIdAsync(sid, ct) ?? throw new NotFoundException("Semester not found.")
            : await semesters.GetCurrentAsync(ct) ?? throw new BusinessRuleException("NO_CURRENT_SEMESTER", "Set the current semester first.");
        var name = request.Name.Trim().ToUpperInvariant();
        if (await sections.NameExistsAsync(course.Id, semester.Id, name, null, ct))
            throw new ConflictException("DUPLICATE_SECTION", $"Section {name} of {course.Code} already exists in {semester.Name}.");

        var section = new Section
        {
            CourseId = course.Id,
            SemesterId = semester.Id,
            Name = name,
            Capacity = request.Capacity,
            EnrolledCount = 0,
            Instructor = request.Instructor.Trim(),
            Room = string.IsNullOrWhiteSpace(request.Room) ? null : request.Room.Trim(),
            IsOpen = request.IsOpen
        };
        foreach (var m in ParseMeetings(request.Meetings)) section.Meetings.Add(m);
        await sections.AddAsync(section, ct);
        await uow.SaveChangesAsync(ct);
        return await GetSectionAsync(section.Id, ct);
    }

    public async Task<AdminSectionDto> UpdateAsync(int id, SectionUpsertRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new SectionUpsertValidator(), request);
        var section = await sections.GetByIdAsync(id, ct) ?? throw new NotFoundException("Section not found.");
        if (request.CourseId != section.CourseId)
            throw new RequestValidationException("courseId", "A section cannot be moved to another course.");
        if (request.SemesterId is { } sid && sid != section.SemesterId)
            throw new RequestValidationException("semesterId", "A section cannot be moved to another semester.");

        var name = request.Name.Trim().ToUpperInvariant();
        if (name != section.Name && await sections.HasAnyRegistrationAsync(section.Id, ct))
            throw new BusinessRuleException("SECTION_IN_USE", "This section has registration records. Its name cannot change.");
        if (await sections.NameExistsAsync(section.CourseId, section.SemesterId, name, section.Id, ct))
            throw new ConflictException("DUPLICATE_SECTION", $"Section {name} of {section.Course.Code} already exists.");
        if (request.Capacity < section.EnrolledCount)
            throw new BusinessRuleException("CAPACITY_BELOW_ENROLLED", $"Capacity cannot be below the {section.EnrolledCount} enrolled students.");

        var newMeetings = ParseMeetings(request.Meetings);
        if (!SameTimes(section.Meetings, newMeetings))
            await EnsureNoClashForEnrolledAsync(section, newMeetings, ct);

        section.Name = name;
        section.Capacity = request.Capacity;
        section.Instructor = request.Instructor.Trim();
        section.Room = string.IsNullOrWhiteSpace(request.Room) ? null : request.Room.Trim();
        section.IsOpen = request.IsOpen;
        foreach (var old in section.Meetings.ToList())
        {
            section.Meetings.Remove(old);
            sections.RemoveMeeting(old);
        }
        foreach (var m in newMeetings) section.Meetings.Add(m);

        // RowVersion makes this fail with 409 if a registration changed the section meanwhile.
        await uow.SaveChangesAsync(ct);
        return await GetSectionAsync(id, ct);
    }

    public async Task<AdminSectionDto> SetCapacityAsync(int id, int capacity, CancellationToken ct = default)
    {
        if (capacity is < 1 or > 1000) throw new RequestValidationException("capacity", "Capacity must be a whole number of at least 1.");
        if (!await sections.TrySetCapacityAsync(id, capacity, ct))
        {
            var s = await sections.GetByIdAsync(id, ct) ?? throw new NotFoundException("Section not found.");
            throw new BusinessRuleException("CAPACITY_BELOW_ENROLLED", $"Capacity cannot be below the {s.EnrolledCount} enrolled students.");
        }
        return await FreshAsync(id, ct);
    }

    public async Task<AdminSectionDto> SetOpenAsync(int id, bool isOpen, CancellationToken ct = default)
    {
        var s = await sections.GetByIdAsync(id, ct) ?? throw new NotFoundException("Section not found.");
        s.IsOpen = isOpen;
        await uow.SaveChangesAsync(ct);
        return await FreshAsync(id, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var s = await sections.GetByIdAsync(id, ct) ?? throw new NotFoundException("Section not found.");
        if (await sections.HasAnyRegistrationAsync(id, ct))
            throw new BusinessRuleException("SECTION_IN_USE", "This section has registration records. Close it instead.");
        sections.Remove(s);
        await uow.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SectionStudentDto>> GetStudentsAsync(int id, CancellationToken ct = default)
    {
        _ = await sections.GetByIdAsync(id, ct) ?? throw new NotFoundException("Section not found.");
        var regs = await registrations.GetActiveForSectionAsync(id, ct);
        return regs.OrderBy(r => r.StudentProfile.FullName)
            .Select(r => new SectionStudentDto(r.StudentProfileId, r.StudentProfile.StudentNumber, r.StudentProfile.FullName, r.StudentProfile.Email, r.RegisteredAtUtc))
            .ToList();
    }

    private async Task<AdminSectionDto> FreshAsync(int id, CancellationToken ct)
    {
        // Atomic updates bypass the change tracker; read the row again.
        var list = await sections.GetBySemesterAsync((await sections.GetByIdAsync(id, ct))!.SemesterId, null, ct);
        var s = list.First(x => x.Id == id);
        return ToDto(s, s.Semester);
    }

    private static AdminSectionDto ToDto(Section s, Semester semester) =>
        new(s.ToDto(), s.CourseId, s.Course.Code, s.Course.Title, s.SemesterId, semester.Name);

    internal static List<LectureSchedule> ParseMeetings(IEnumerable<MeetingDto> meetings) =>
        meetings.Select(m => new LectureSchedule
        {
            Day = DayFormat.ParseDay(m.Day),
            StartTime = DayFormat.ParseTime(m.Start),
            EndTime = DayFormat.ParseTime(m.End)
        }).ToList();

    private static bool SameTimes(IEnumerable<LectureSchedule> a, IEnumerable<LectureSchedule> b)
    {
        static string Key(IEnumerable<LectureSchedule> x) =>
            string.Join("|", x.Select(m => $"{(int)m.Day}{m.StartTime:HHmm}{m.EndTime:HHmm}").OrderBy(k => k, StringComparer.Ordinal));
        return Key(a) == Key(b);
    }

    private async Task EnsureNoClashForEnrolledAsync(Section section, IReadOnlyCollection<LectureSchedule> newMeetings, CancellationToken ct)
    {
        var enrolled = await registrations.GetActiveForSectionAsync(section.Id, ct);
        if (enrolled.Count == 0) return;
        var studentIds = enrolled.Select(r => r.StudentProfileId).Distinct().ToList();
        var all = await registrations.GetActiveForStudentsAsync(studentIds, section.SemesterId, ct);
        foreach (var r in enrolled)
        {
            var clash = all.Any(o => o.StudentProfileId == r.StudentProfileId && o.SectionId != section.Id
                                     && ScheduleRules.Overlaps(o.Section.Meetings, newMeetings));
            if (clash)
                throw new BusinessRuleException("TIME_CONFLICT", $"This time would clash with another course of {r.StudentProfile.Email}.");
        }
    }
}
