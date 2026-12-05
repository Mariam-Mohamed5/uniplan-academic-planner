using UniPlan.Application.Abstractions;
using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Validation;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;

namespace UniPlan.Application.Services.Admin;

public interface IAdminStudentService
{
    Task<PagedResult<AdminStudentDto>> SearchAsync(string? query, PageRequest page, CancellationToken ct = default);
    Task<AcademicRecordDto> GetRecordAsync(int studentId, CancellationToken ct = default);
    Task<AcademicRecordDto> UpdateRecordAsync(int studentId, UpdateAcademicRecordRequest request, Guid adminUserId, CancellationToken ct = default);
    Task<PagedResult<AdminRegistrationDto>> SearchRegistrationsAsync(string? studentQuery, int? semesterId, int? sectionId, int? studentId, PageRequest page, CancellationToken ct = default);
}

/// <summary>Student records and registrations for administrators (FR-ADM-18, "Viewing/Searching students").</summary>
public sealed class AdminStudentService(
    IStudentRepository students,
    ICourseRepository courses,
    ISemesterRepository semesters,
    ISectionRepository sections,
    IRegistrationRepository registrations,
    SnapshotLoader loader,
    IUnitOfWork uow,
    IClock clock) : IAdminStudentService
{
    public async Task<PagedResult<AdminStudentDto>> SearchAsync(string? query, PageRequest page, CancellationToken ct = default)
    {
        var current = await semesters.GetCurrentAsync(ct);
        var result = await students.SearchAsync(query?.Trim(), current?.Id, page, ct);
        return new PagedResult<AdminStudentDto>(
            result.Items.Select(r => new AdminStudentDto(r.Id, r.StudentNumber, r.FullName, r.Email, r.CurrentSemesterNumber,
                r.Gpa, r.PassedCreditHours, r.ActiveRegistrations)).ToList(),
            result.Page, result.PageSize, result.TotalCount);
    }

    public async Task<AcademicRecordDto> GetRecordAsync(int studentId, CancellationToken ct = default)
    {
        var student = await students.GetByIdAsync(studentId, ct) ?? throw new NotFoundException("Student not found.");
        var s = await loader.LoadAsync(student, ct);
        return ToRecord(student, s.MaxCreditHours);
    }

    /// <summary>
    /// Changes semester, GPA and passed courses. Active registrations of newly passed courses become Completed;
    /// registrations that would break the rules are reported and need <c>ConfirmWarnings</c>. Nothing is deleted.
    /// </summary>
    public async Task<AcademicRecordDto> UpdateRecordAsync(int studentId, UpdateAcademicRecordRequest request, Guid adminUserId, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new UpdateAcademicRecordValidator(), request);

        return await uow.ExecuteInTransactionAsync(async token =>
        {
            var student = await students.GetByIdAsync(studentId, token) ?? throw new NotFoundException("Student not found.");
            await students.LockForUpdateAsync(student.Id, token);

            var codes = request.PassedCourseCodes.Select(c => c.Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct().ToList();
            var passedCourses = await courses.GetByCodesAsync(codes, token);
            var unknown = codes.Except(passedCourses.Select(c => c.Code), StringComparer.OrdinalIgnoreCase).ToList();
            if (unknown.Count > 0)
                throw new RequestValidationException("passedCourseCodes", $"Unknown course: {string.Join(", ", unknown)}");

            var current = await loader.LoadAsync(student, token);
            var proposed = current with
            {
                StudentSemester = request.CurrentSemesterNumber,
                Gpa = request.Gpa,
                PassedCourses = passedCourses.ToDictionary(c => c.Id)
            };
            var toComplete = proposed.ActiveRegistrations.Where(r => proposed.PassedCourses.ContainsKey(r.CourseId)).ToList();
            var warnings = toComplete.Select(r => $"{r.CourseCodeSnapshot} will be marked Completed")
                .Concat(new AcademicEvaluator(proposed).RegistrationIssues())
                .ToList();
            if (warnings.Count > 0 && !request.ConfirmWarnings)
                throw new ConflictException("RECORD_CHANGE_NEEDS_CONFIRMATION",
                    "This change affects current registrations. No record will be deleted.", new { warnings });

            var now = clock.UtcNow;
            student.CurrentSemesterNumber = request.CurrentSemesterNumber;
            student.Gpa = request.Gpa;

            var wanted = passedCourses.Select(c => c.Id).ToHashSet();
            foreach (var record in student.CourseRecords.Where(r => r.Result == CourseRecordResult.Passed && !wanted.Contains(r.CourseId)).ToList())
            {
                student.CourseRecords.Remove(record);
                students.RemoveCourseRecord(record);
            }
            var existing = student.CourseRecords.Where(r => r.Result == CourseRecordResult.Passed).Select(r => r.CourseId).ToHashSet();
            foreach (var course in passedCourses.Where(c => !existing.Contains(c.Id)))
                student.CourseRecords.Add(new StudentCourseRecord { CourseId = course.Id, Course = course, Result = CourseRecordResult.Passed, RecordedAtUtc = now });

            foreach (var r in toComplete)
            {
                r.Complete(now, adminUserId);
                await sections.ReleaseSeatAsync(r.SectionId, token);
            }
            await uow.SaveChangesAsync(token);

            var refreshed = await loader.LoadAsync(student, token);
            return ToRecord(student, refreshed.MaxCreditHours);
        }, ct);
    }

    public async Task<PagedResult<AdminRegistrationDto>> SearchRegistrationsAsync(
        string? studentQuery, int? semesterId, int? sectionId, int? studentId, PageRequest page, CancellationToken ct = default)
    {
        var result = await registrations.SearchAsync(new RegistrationSearch(studentQuery?.Trim(), semesterId, sectionId, studentId, page), ct);
        return new PagedResult<AdminRegistrationDto>(result.Items.Select(r => r.ToAdminDto()).ToList(), result.Page, result.PageSize, result.TotalCount);
    }

    private static AcademicRecordDto ToRecord(StudentProfile s, int maxCredits) => new(
        s.Id, s.StudentNumber, s.FullName, s.Email, s.CurrentSemesterNumber, s.Gpa, maxCredits,
        s.CourseRecords.Where(r => r.Result == CourseRecordResult.Passed && r.Course is not null)
            .Select(r => r.Course.Code).OrderBy(c => c, StringComparer.Ordinal).ToList());
}
