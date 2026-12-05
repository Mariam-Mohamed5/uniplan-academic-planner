using UniPlan.Application.Academic;
using UniPlan.Application.DTOs;

namespace UniPlan.Application.Services;

public interface IStudentAcademicService
{
    Task<StudentProfileDto> GetProfileAsync(Guid userId, CancellationToken ct = default);
    Task<DashboardDto> GetDashboardAsync(Guid userId, CancellationToken ct = default);
    Task<StudyPlanDto> GetStudyPlanAsync(Guid userId, CancellationToken ct = default);
    Task<ProgressDto> GetProgressAsync(Guid userId, CancellationToken ct = default);
}

/// <summary>Student profile, dashboard, study plan and progress (SRS 3.2, 3.3, 3.9). Read-only.</summary>
public sealed class StudentAcademicService(SnapshotLoader loader) : IStudentAcademicService
{
    public async Task<StudentProfileDto> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var student = await loader.GetStudentAsync(userId, ct);
        var s = await loader.LoadAsync(student, ct);
        var progress = BuildProgress(s);
        return new StudentProfileDto(
            student.Id, student.StudentNumber, student.FullName, student.Email, s.Plan.ProgramName, s.Plan.Name,
            s.TotalCreditHours, s.StudentSemester, s.Gpa, s.MaxCreditHours, s.PassedCreditHours,
            s.RemainingCreditHours, s.ProgressPercent, progress.CompletedCourses, progress.OutstandingCourses,
            s.ActiveRegistrations.OrderBy(r => r.CourseCodeSnapshot).Select(r => r.ToRegisteredDto()).ToList());
    }

    public async Task<DashboardDto> GetDashboardAsync(Guid userId, CancellationToken ct = default)
    {
        var s = await loader.LoadAsync(userId, ct);
        var evaluator = new AcademicEvaluator(s);
        return new DashboardDto(
            s.FullName, s.Plan.ProgramName, s.CurrentSemester?.ToDto(s.Today), s.Gpa, s.StudentSemester,
            s.CurrentSemester?.IsRegularTermFor(s.StudentSemester) ?? true,
            s.PassedCreditHours, s.TotalCreditHours, s.RemainingCreditHours, s.ActiveRegistrations.Count,
            s.RegisteredCreditHours, s.MaxCreditHours, Math.Max(0, s.MaxCreditHours - s.RegisteredCreditHours),
            s.ProgressPercent, evaluator.RegistrationIssues());
    }

    public async Task<StudyPlanDto> GetStudyPlanAsync(Guid userId, CancellationToken ct = default)
    {
        var s = await loader.LoadAsync(userId, ct);
        var evaluator = new AcademicEvaluator(s);
        var semesters = Enumerable.Range(1, Math.Max(1, s.Plan.SemesterCount)).Select(n =>
        {
            var courses = s.PlanCourses.Where(pc => pc.SemesterNumber == n)
                .OrderBy(pc => pc.Course.Code, StringComparer.Ordinal)
                .Select(pc =>
                {
                    var e = evaluator.Evaluate(pc);
                    return new PlanCourseDto(pc.CourseId, pc.Course.Code, pc.Course.Title, pc.Course.CreditHours,
                        pc.SemesterNumber, pc.Course.PrerequisiteCodes(), e.Status.ToString(), e.Reasons);
                }).ToList();
            return new StudyPlanSemesterDto(n, courses.Sum(c => c.CreditHours), courses);
        }).ToList();
        return new StudyPlanDto(s.Plan.Id, s.Plan.Name, s.Plan.ProgramName, s.TotalCreditHours, s.StudentSemester, semesters);
    }

    public async Task<ProgressDto> GetProgressAsync(Guid userId, CancellationToken ct = default) =>
        BuildProgress(await loader.LoadAsync(userId, ct));

    private static ProgressDto BuildProgress(StudentAcademicSnapshot s)
    {
        var planSemester = s.PlanCourses.ToDictionary(p => p.CourseId, p => p.SemesterNumber);
        var completed = s.PassedCourses.Values
            .Select(c => c.ToBrief(planSemester.TryGetValue(c.Id, out var n) ? n : null))
            .OrderBy(c => c.Semester ?? 99).ThenBy(c => c.Code, StringComparer.Ordinal).ToList();
        var outstanding = s.PlanCourses.Where(p => !s.PassedCourses.ContainsKey(p.CourseId))
            .Select(p => p.Course.ToBrief(p.SemesterNumber))
            .OrderBy(c => c.Semester).ThenBy(c => c.Code, StringComparer.Ordinal).ToList();
        return new ProgressDto(s.TotalCreditHours, s.PassedCreditHours, s.RemainingCreditHours, s.ProgressPercent, completed, outstanding);
    }
}
