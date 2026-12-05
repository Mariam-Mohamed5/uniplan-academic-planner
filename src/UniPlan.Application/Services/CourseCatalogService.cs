using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;

namespace UniPlan.Application.Services;

public interface ICourseCatalogService
{
    /// <summary>Courses offered in the current semester (FR-CAT-01..06), filtered by code/title and plan semester.</summary>
    Task<IReadOnlyList<CatalogCourseDto>> GetOfferedCoursesAsync(Guid userId, string? search, int? planSemester, CancellationToken ct = default);

    Task<CatalogCourseDto> GetCourseAsync(Guid userId, int courseId, CancellationToken ct = default);
}

public sealed class CourseCatalogService(SnapshotLoader loader) : ICourseCatalogService
{
    public async Task<IReadOnlyList<CatalogCourseDto>> GetOfferedCoursesAsync(
        Guid userId, string? search, int? planSemester, CancellationToken ct = default)
    {
        var s = await loader.LoadAsync(userId, ct);
        var evaluator = new AcademicEvaluator(s);
        var term = search?.Trim();

        return s.PlanCourses
            .Where(evaluator.IsOffered)
            .Where(pc => planSemester is null or 0 || pc.SemesterNumber == planSemester)
            .Where(pc => string.IsNullOrEmpty(term)
                         || pc.Course.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                         || pc.Course.Title.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(pc => pc.SemesterNumber).ThenBy(pc => pc.Course.Code, StringComparer.Ordinal)
            .Select(pc => Build(evaluator, pc))
            .ToList();
    }

    public async Task<CatalogCourseDto> GetCourseAsync(Guid userId, int courseId, CancellationToken ct = default)
    {
        var s = await loader.LoadAsync(userId, ct);
        var evaluator = new AcademicEvaluator(s);
        var pc = s.PlanCourses.FirstOrDefault(p => p.CourseId == courseId)
                 ?? throw new NotFoundException("Course not found in your study plan.");
        return Build(evaluator, pc);
    }

    private static CatalogCourseDto Build(AcademicEvaluator evaluator, Domain.Entities.StudyPlanCourse pc)
    {
        var e = evaluator.Evaluate(pc);
        var reg = evaluator.ActiveRegistrationFor(pc.CourseId);
        var sections = evaluator.SectionsOf(pc.CourseId).OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => x.ToDto()).ToList();
        return new CatalogCourseDto(pc.CourseId, pc.Course.Code, pc.Course.Title, pc.Course.CreditHours, pc.SemesterNumber,
            pc.Course.PrerequisiteCodes(), e.Status.ToString(), e.Reasons, reg?.Id, reg?.SectionNameSnapshot, sections);
    }
}
