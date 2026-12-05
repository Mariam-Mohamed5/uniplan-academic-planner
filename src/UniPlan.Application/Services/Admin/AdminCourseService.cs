using UniPlan.Application.Abstractions;
using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Validation;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Rules;

namespace UniPlan.Application.Services.Admin;

public interface IAdminCourseService
{
    Task<IReadOnlyList<AdminCourseDto>> GetCoursesAsync(string? search, int? planSemester, CancellationToken ct = default);
    Task<AdminCourseDto> GetCourseAsync(int id, CancellationToken ct = default);
    Task<AdminCourseDto> CreateCourseAsync(CourseUpsertRequest request, CancellationToken ct = default);
    Task<AdminCourseDto> UpdateCourseAsync(int id, CourseUpsertRequest request, CancellationToken ct = default);
    Task<AdminCourseDto> SetActiveAsync(int id, bool isActive, CancellationToken ct = default);
    Task<AdminCourseDto> SetPrerequisitesAsync(int id, IReadOnlyList<string> prerequisites, CancellationToken ct = default);
    Task<AdminCourseDto> AssignToPlanAsync(int id, PlanAssignmentRequest request, CancellationToken ct = default);
}

/// <summary>Course, prerequisite and study-plan management (FR-ADM-01..06, 14, 15). Courses are never deleted.</summary>
public sealed class AdminCourseService(
    ICourseRepository courses,
    IStudyPlanRepository plans,
    ISemesterRepository semesters,
    ISectionRepository sections,
    IRegistrationRepository registrations,
    IStudentRepository students,
    IAcademicRulesRepository rules,
    IUnitOfWork uow,
    IClock clock) : IAdminCourseService
{
    public async Task<IReadOnlyList<AdminCourseDto>> GetCoursesAsync(string? search, int? planSemester, CancellationToken ct = default)
    {
        var plan = await DefaultPlanAsync(ct);
        var all = await courses.GetAllWithDetailsAsync(ct);
        var current = await semesters.GetCurrentAsync(ct);
        var secs = current is null ? new List<Section>() : await sections.GetBySemesterAsync(current.Id, null, ct);
        var term = search?.Trim();
        return all
            .Where(c => string.IsNullOrEmpty(term)
                        || c.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || c.Title.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Select(c => ToDto(c, plan.Id, secs))
            .Where(d => planSemester is null or 0 || d.PlanSemester == planSemester)
            .OrderBy(d => d.PlanSemester ?? 99).ThenBy(d => d.Code, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<AdminCourseDto> GetCourseAsync(int id, CancellationToken ct = default)
    {
        var plan = await DefaultPlanAsync(ct);
        var course = await courses.GetByIdWithDetailsAsync(id, ct) ?? throw new NotFoundException("Course not found.");
        return ToDto(course, plan.Id, await CurrentSectionsAsync(id, ct));
    }

    public async Task<AdminCourseDto> CreateCourseAsync(CourseUpsertRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new CourseUpsertValidator(), request);
        var plan = await DefaultPlanAsync(ct);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await courses.CodeExistsAsync(code, null, ct))
            throw new ConflictException("DUPLICATE_COURSE_CODE", "Course code already exists.");

        var all = await courses.GetAllWithDetailsAsync(ct);
        var prereqs = ResolvePrerequisites(request.Prerequisites, code, all);
        if (request.InPlan) EnsurePrerequisitesInPlan(prereqs, plan.Id);

        var now = clock.UtcNow;
        var course = new Course
        {
            Code = code,
            Title = request.Title.Trim(),
            CreditHours = request.CreditHours,
            IsActive = request.IsActive,
            CreatedAtUtc = now
        };
        foreach (var p in prereqs) course.Prerequisites.Add(new CoursePrerequisite { Course = course, PrerequisiteCourseId = p.Id });
        course.StudyPlanCourses.Add(new StudyPlanCourse
        {
            StudyPlanId = plan.Id, Course = course, SemesterNumber = request.PlanSemester, IsActive = request.InPlan
        });
        await courses.AddAsync(course, ct);
        await uow.SaveChangesAsync(ct);
        return await GetCourseAsync(course.Id, ct);
    }

    public async Task<AdminCourseDto> UpdateCourseAsync(int id, CourseUpsertRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new CourseUpsertValidator(), request);
        var plan = await DefaultPlanAsync(ct);
        var course = await courses.GetByIdWithDetailsAsync(id, ct) ?? throw new NotFoundException("Course not found.");
        if (!string.Equals(course.Code, request.Code.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new RequestValidationException("code", "Course code cannot be changed.");

        var all = await courses.GetAllWithDetailsAsync(ct);
        var prereqs = ResolvePrerequisites(request.Prerequisites, course.Code, all);
        EnsureNoCycle(course, prereqs, all);
        if (request.InPlan) EnsurePrerequisitesInPlan(prereqs, plan.Id);

        var planCourse = course.StudyPlanCourses.FirstOrDefault(p => p.StudyPlanId == plan.Id);
        var wasInPlan = planCourse?.IsActive == true;
        var current = await semesters.GetCurrentAsync(ct);
        var active = current is null ? new List<Registration>() : await registrations.GetActiveForCourseAsync(id, current.Id, ct);

        if (wasInPlan && !request.InPlan) await EnsureCanLeavePlanAsync(course, plan.Id, ct);
        if (wasInPlan && planCourse!.SemesterNumber != request.PlanSemester && active.Count > 0)
            throw new BusinessRuleException("COURSE_IN_USE", $"Students are registered in {course.Code} this semester.");
        if (request.CreditHours > course.CreditHours && active.Count > 0)
            await EnsureCreditIncreaseFitsAsync(active, request.CreditHours - course.CreditHours, current!.Id, ct);

        course.Title = request.Title.Trim();
        course.CreditHours = request.CreditHours;
        course.IsActive = request.IsActive;
        course.UpdatedAtUtc = clock.UtcNow;
        ReplacePrerequisites(course, prereqs);
        if (planCourse is null)
            await plans.AddPlanCourseAsync(new StudyPlanCourse { StudyPlanId = plan.Id, CourseId = course.Id, SemesterNumber = request.PlanSemester, IsActive = request.InPlan }, ct);
        else
        {
            planCourse.SemesterNumber = request.PlanSemester;
            planCourse.IsActive = request.InPlan;
        }

        // Live registrations follow the course; dropped and completed ones keep their historical snapshot (BR-12).
        foreach (var r in active)
        {
            r.CourseTitleSnapshot = course.Title;
            r.CreditHoursSnapshot = course.CreditHours;
        }
        await uow.SaveChangesAsync(ct);
        return await GetCourseAsync(id, ct);
    }

    public async Task<AdminCourseDto> SetActiveAsync(int id, bool isActive, CancellationToken ct = default)
    {
        var course = await courses.GetByIdWithDetailsAsync(id, ct) ?? throw new NotFoundException("Course not found.");
        course.IsActive = isActive;
        course.UpdatedAtUtc = clock.UtcNow;
        await uow.SaveChangesAsync(ct);
        return await GetCourseAsync(id, ct);
    }

    public async Task<AdminCourseDto> SetPrerequisitesAsync(int id, IReadOnlyList<string> prerequisites, CancellationToken ct = default)
    {
        var plan = await DefaultPlanAsync(ct);
        var course = await courses.GetByIdWithDetailsAsync(id, ct) ?? throw new NotFoundException("Course not found.");
        var all = await courses.GetAllWithDetailsAsync(ct);
        var prereqs = ResolvePrerequisites(prerequisites, course.Code, all);
        EnsureNoCycle(course, prereqs, all);
        if (course.StudyPlanCourses.Any(p => p.StudyPlanId == plan.Id && p.IsActive)) EnsurePrerequisitesInPlan(prereqs, plan.Id);
        ReplacePrerequisites(course, prereqs);
        course.UpdatedAtUtc = clock.UtcNow;
        await uow.SaveChangesAsync(ct);
        return await GetCourseAsync(id, ct);
    }

    public async Task<AdminCourseDto> AssignToPlanAsync(int id, PlanAssignmentRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new PlanAssignmentValidator(), request);
        var plan = await DefaultPlanAsync(ct);
        var course = await courses.GetByIdWithDetailsAsync(id, ct) ?? throw new NotFoundException("Course not found.");
        var planCourse = course.StudyPlanCourses.FirstOrDefault(p => p.StudyPlanId == plan.Id);
        var wasInPlan = planCourse?.IsActive == true;

        if (request.InPlan && !wasInPlan)
        {
            var prereqIds = course.Prerequisites.Select(p => p.PrerequisiteCourseId).ToHashSet();
            var all = await courses.GetAllWithDetailsAsync(ct);
            EnsurePrerequisitesInPlan(all.Where(c => prereqIds.Contains(c.Id)).ToList(), plan.Id);
        }
        if (!request.InPlan && wasInPlan)
            await EnsureCanLeavePlanAsync(course, plan.Id, ct);
        if (wasInPlan && request.InPlan && planCourse!.SemesterNumber != request.SemesterNumber
            && await registrations.AnyActiveForCourseAsync(course.Id, ct))
            throw new BusinessRuleException("COURSE_IN_USE", $"Students are registered in {course.Code} this semester.");

        if (planCourse is null)
            await plans.AddPlanCourseAsync(new StudyPlanCourse { StudyPlanId = plan.Id, CourseId = course.Id, SemesterNumber = request.SemesterNumber, IsActive = request.InPlan }, ct);
        else
        {
            planCourse.SemesterNumber = request.SemesterNumber;
            planCourse.IsActive = request.InPlan;
        }
        await uow.SaveChangesAsync(ct);
        return await GetCourseAsync(id, ct);
    }

    // ---- helpers ----

    private async Task<StudyPlan> DefaultPlanAsync(CancellationToken ct) =>
        await plans.GetDefaultAsync(ct) ?? throw new BusinessRuleException("NO_STUDY_PLAN", "No active study plan is configured.");

    private async Task<List<Section>> CurrentSectionsAsync(int courseId, CancellationToken ct)
    {
        var current = await semesters.GetCurrentAsync(ct);
        return current is null ? new List<Section>() : await sections.GetBySemesterAsync(current.Id, courseId, ct);
    }

    private static AdminCourseDto ToDto(Course c, int planId, IReadOnlyCollection<Section> currentSections)
    {
        var pc = c.StudyPlanCourses.FirstOrDefault(p => p.StudyPlanId == planId);
        var secs = currentSections.Where(s => s.CourseId == c.Id).OrderBy(s => s.Name, StringComparer.Ordinal).Select(s => s.ToDto()).ToList();
        var inPlan = pc?.IsActive == true;
        return new AdminCourseDto(c.Id, c.Code, c.Title, c.CreditHours, pc?.SemesterNumber, inPlan, c.IsActive,
            c.IsActive && inPlan && secs.Count > 0, c.PrerequisiteCodes(), secs);
    }

    private static List<Course> ResolvePrerequisites(IReadOnlyList<string>? codes, string ownCode, IReadOnlyCollection<Course> all)
    {
        var wanted = (codes ?? Array.Empty<string>())
            .Select(c => c.Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct().ToList();
        var byCode = all.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var result = new List<Course>();
        foreach (var code in wanted)
        {
            if (string.Equals(code, ownCode, StringComparison.OrdinalIgnoreCase))
                throw new RequestValidationException("prerequisites", "A course cannot be its own prerequisite.");
            if (!byCode.TryGetValue(code, out var c))
                throw new RequestValidationException("prerequisites", $"Unknown prerequisite: {code}");
            result.Add(c);
        }
        return result;
    }

    /// <summary>Adding "course requires p" creates a cycle when p already (transitively) requires course.</summary>
    internal static void EnsureNoCycle(Course course, IReadOnlyCollection<Course> prereqs, IReadOnlyCollection<Course> all)
    {
        var graph = all.ToDictionary(c => c.Id, c => c.Prerequisites.Select(p => p.PrerequisiteCourseId).ToList());
        foreach (var p in prereqs)
        {
            var stack = new Stack<int>(new[] { p.Id });
            var seen = new HashSet<int>();
            while (stack.Count > 0)
            {
                var id = stack.Pop();
                if (id == course.Id) throw new RequestValidationException("prerequisites", "This would create a circular prerequisite.");
                if (!seen.Add(id) || !graph.TryGetValue(id, out var next)) continue;
                foreach (var n in next) stack.Push(n);
            }
        }
    }

    private static void EnsurePrerequisitesInPlan(IEnumerable<Course> prereqs, int planId)
    {
        var missing = prereqs.FirstOrDefault(p => !p.StudyPlanCourses.Any(x => x.StudyPlanId == planId && x.IsActive));
        if (missing is not null)
            throw new BusinessRuleException("PREREQUISITE_NOT_IN_PLAN", $"Add the prerequisite {missing.Code} to the plan first.");
    }

    private async Task EnsureCanLeavePlanAsync(Course course, int planId, CancellationToken ct)
    {
        if (await registrations.AnyActiveForCourseAsync(course.Id, ct))
            throw new BusinessRuleException("COURSE_IN_USE", $"Students are registered in {course.Code} this semester.");
        var all = await courses.GetAllWithDetailsAsync(ct);
        var dependant = all.Where(c => c.StudyPlanCourses.Any(x => x.StudyPlanId == planId && x.IsActive))
            .FirstOrDefault(c => c.Prerequisites.Any(p => p.PrerequisiteCourseId == course.Id));
        if (dependant is not null)
            throw new BusinessRuleException("COURSE_IS_PREREQUISITE", $"{course.Code} is a prerequisite of {dependant.Code}.");
    }

    private async Task EnsureCreditIncreaseFitsAsync(IReadOnlyList<Registration> active, int extra, int semesterId, CancellationToken ct)
    {
        var creditRules = await rules.GetCreditRulesAsync(ct);
        var settings = await rules.GetSettingsAsync(ct);
        var studentIds = active.Select(r => r.StudentProfileId).Distinct().ToList();
        var all = await registrations.GetActiveForStudentsAsync(studentIds, semesterId, ct);
        foreach (var studentId in studentIds)
        {
            var student = await students.GetByIdAsync(studentId, ct);
            if (student is null) continue;
            var limit = CreditLimitPolicy.GetMaxCreditHours(student.Gpa, creditRules, settings.NoGpaMaxCreditHours);
            var total = all.Where(r => r.StudentProfileId == studentId).Sum(r => r.CreditHoursSnapshot) + extra;
            if (total > limit)
                throw new BusinessRuleException("CREDIT_LIMIT_EXCEEDED", $"This would put {student.Email} above the credit-hour limit.");
        }
    }

    private void ReplacePrerequisites(Course course, IReadOnlyCollection<Course> prereqs)
    {
        var wanted = prereqs.Select(p => p.Id).ToHashSet();
        foreach (var existing in course.Prerequisites.Where(p => !wanted.Contains(p.PrerequisiteCourseId)).ToList())
        {
            course.Prerequisites.Remove(existing);
            courses.RemovePrerequisite(existing);
        }
        foreach (var id in wanted.Where(id => course.Prerequisites.All(p => p.PrerequisiteCourseId != id)))
            course.Prerequisites.Add(new CoursePrerequisite { CourseId = course.Id, PrerequisiteCourseId = id });
    }
}
