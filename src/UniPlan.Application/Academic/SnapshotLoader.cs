using UniPlan.Application.Abstractions;
using UniPlan.Application.Common;
using UniPlan.Domain.Entities;

namespace UniPlan.Application.Academic;

/// <summary>Loads a <see cref="StudentAcademicSnapshot"/> from the repositories.</summary>
public sealed class SnapshotLoader(
    IStudentRepository students,
    IStudyPlanRepository plans,
    ISemesterRepository semesters,
    ISectionRepository sections,
    IRegistrationRepository registrations,
    IAcademicRulesRepository rules,
    IClock clock)
{
    public async Task<StudentProfile> GetStudentAsync(Guid userId, CancellationToken ct) =>
        await students.GetByUserIdAsync(userId, ct)
        ?? throw new NotFoundException("No student profile is linked to this account.");

    public async Task<StudentAcademicSnapshot> LoadAsync(Guid userId, CancellationToken ct)
    {
        var student = await GetStudentAsync(userId, ct);
        return await LoadAsync(student, ct);
    }

    public async Task<StudentAcademicSnapshot> LoadAsync(StudentProfile student, CancellationToken ct)
    {
        var plan = await plans.GetByIdAsync(student.StudyPlanId, ct)
                   ?? throw new NotFoundException("The student's study plan was not found.");
        var planCourses = await plans.GetActivePlanCoursesAsync(plan.Id, ct);
        var current = await semesters.GetCurrentAsync(ct);
        var active = current is null
            ? new List<Registration>()
            : await registrations.GetActiveForStudentAsync(student.Id, current.Id, ct);
        var currentSections = current is null
            ? new List<Section>()
            : await sections.GetBySemesterAsync(current.Id, null, ct);
        var creditRules = await rules.GetCreditRulesAsync(ct);
        var settings = await rules.GetSettingsAsync(ct);

        var passed = student.CourseRecords
            .Where(r => r.Result == Domain.Enums.CourseRecordResult.Passed)
            .GroupBy(r => r.CourseId)
            .ToDictionary(g => g.Key, g => g.First().Course);

        return new StudentAcademicSnapshot
        {
            StudentId = student.Id,
            FullName = student.FullName,
            StudentSemester = student.CurrentSemesterNumber,
            Gpa = student.Gpa,
            Plan = plan,
            PlanCourses = planCourses,
            PassedCourses = passed,
            CurrentSemester = current,
            ActiveRegistrations = active,
            CurrentSections = currentSections,
            CreditRules = creditRules,
            NoGpaMaxCreditHours = settings.NoGpaMaxCreditHours,
            Today = clock.Today
        };
    }
}
