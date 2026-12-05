using UniPlan.Application.DTOs;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;
using UniPlan.Domain.Rules;

namespace UniPlan.Application.Academic;

/// <summary>Stable codes for lock reasons and registration rejections.</summary>
public static class ReasonCodes
{
    public const string NotInPlan = "NOT_IN_STUDY_PLAN";
    public const string NotOffered = "NOT_OFFERED";
    public const string RegistrationClosed = "REGISTRATION_CLOSED";
    public const string AlreadyPassed = "ALREADY_PASSED";
    public const string AlreadyRegistered = "ALREADY_REGISTERED";
    public const string PrerequisitesNotMet = "PREREQUISITES_NOT_MET";
    public const string SectionFull = "SECTION_FULL_OR_CLOSED";
    public const string TimeConflict = "TIME_CONFLICT";
    public const string CreditLimit = "CREDIT_LIMIT_EXCEEDED";
}

public sealed record CourseEvaluation(CourseStatus Status, IReadOnlyList<ReasonDto> Reasons);

/// <summary>
/// Pure business rules for course status (SRS 3.3) and registration eligibility (SRS 3.5).
/// Messages match the wording used by the frontend, so its Arabic translations keep working.
/// </summary>
public sealed class AcademicEvaluator
{
    private readonly StudentAcademicSnapshot _s;
    private readonly Dictionary<int, StudyPlanCourse> _planByCourse;
    private readonly ILookup<int, Section> _sectionsByCourse;

    public AcademicEvaluator(StudentAcademicSnapshot snapshot)
    {
        _s = snapshot;
        _planByCourse = snapshot.PlanCourses.ToDictionary(p => p.CourseId);
        _sectionsByCourse = snapshot.CurrentSections.ToLookup(x => x.CourseId);
    }

    public StudentAcademicSnapshot Snapshot => _s;

    public bool IsPassed(int courseId) => _s.PassedCourses.ContainsKey(courseId);

    public Registration? ActiveRegistrationFor(int courseId) =>
        _s.ActiveRegistrations.FirstOrDefault(r => r.CourseId == courseId);

    public IEnumerable<Section> SectionsOf(int courseId) => _sectionsByCourse[courseId];

    /// <summary>Offered = an active plan course with at least one section in the current semester.</summary>
    public bool IsOffered(StudyPlanCourse pc) =>
        _s.CurrentSemester is not null && pc.IsActive && pc.Course.IsActive && _sectionsByCourse[pc.CourseId].Any();

    /// <summary>
    /// Unmet conditions = prerequisites not passed. A course from a later year of the plan is allowed
    /// as long as its prerequisites are passed and the credit-hour limit is respected.
    /// </summary>
    public IReadOnlyList<ReasonDto> UnmetRequirements(Course course)
    {
        var reasons = new List<ReasonDto>();
        var missing = course.Prerequisites
            .Where(p => !IsPassed(p.PrerequisiteCourseId))
            .Select(p => p.PrerequisiteCourse.Code)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToList();
        if (missing.Count > 0)
            reasons.Add(new ReasonDto(ReasonCodes.PrerequisitesNotMet, "Needs " + string.Join(", ", missing)));
        return reasons;
    }

    /// <summary>Course status for the study plan and catalog (SRS 3.3.1).</summary>
    public CourseEvaluation Evaluate(StudyPlanCourse pc)
    {
        if (IsPassed(pc.CourseId)) return new(CourseStatus.Completed, Array.Empty<ReasonDto>());
        if (ActiveRegistrationFor(pc.CourseId) is not null) return new(CourseStatus.Registered, Array.Empty<ReasonDto>());

        var unmet = UnmetRequirements(pc.Course);
        if (!IsOffered(pc))
        {
            var reasons = new List<ReasonDto> { new(ReasonCodes.NotOffered, "Not offered this semester") };
            reasons.AddRange(unmet);
            return new(CourseStatus.NotOffered, reasons);
        }
        return unmet.Count > 0 ? new(CourseStatus.Locked, unmet) : new(CourseStatus.Available, Array.Empty<ReasonDto>());
    }

    /// <summary>
    /// Runs every registration condition (FR-VAL-01..07 plus plan rules) and returns all failures, in a fixed order.
    /// An empty list means the registration may proceed; seat availability is re-checked atomically when saving.
    /// </summary>
    public IReadOnlyList<ReasonDto> CheckRegistration(Section section)
    {
        var failures = new List<ReasonDto>();
        _planByCourse.TryGetValue(section.CourseId, out var pc);
        // The plan course carries the loaded prerequisite graph.
        var course = pc?.Course ?? section.Course;

        if (pc is null)
            failures.Add(new(ReasonCodes.NotInPlan, "This course is not in your study plan."));

        var offered = _s.CurrentSemester is not null && section.SemesterId == _s.CurrentSemester.Id && course.IsActive;
        if (!offered)
            failures.Add(new(ReasonCodes.NotOffered, "This course is not offered this semester."));

        if (!_s.IsRegistrationOpen)
            failures.Add(new(ReasonCodes.RegistrationClosed, "Registration is closed."));

        if (IsPassed(course.Id))
            failures.Add(new(ReasonCodes.AlreadyPassed, $"You have already passed {course.Code}."));

        if (ActiveRegistrationFor(course.Id) is not null)
            failures.Add(new(ReasonCodes.AlreadyRegistered, $"You are already registered in {course.Code}."));

        var unmet = UnmetRequirements(course);
        if (unmet.Count > 0)
        {
            var needs = course.Prerequisites.Where(p => !IsPassed(p.PrerequisiteCourseId))
                .Select(p => p.PrerequisiteCourse.Code).OrderBy(c => c, StringComparer.Ordinal).ToList();
            failures.Add(new(ReasonCodes.PrerequisitesNotMet, $"Not available yet. Needs {string.Join(", ", needs)}."));
        }

        if (!section.CanAcceptRegistration)
            failures.Add(new(ReasonCodes.SectionFull, $"Section {section.Name} of {course.Code} is full or closed."));

        var clash = _s.ActiveRegistrations
            .Where(r => r.CourseId != course.Id)
            .FirstOrDefault(r => ScheduleRules.Overlaps(r.Section.Meetings, section.Meetings));
        if (clash is not null)
            failures.Add(new(ReasonCodes.TimeConflict,
                $"Time clash with {clash.CourseCodeSnapshot} ({ScheduleRules.Describe(clash.Section.Meetings)})."));

        if (_s.RegisteredCreditHours + course.CreditHours > _s.MaxCreditHours)
            failures.Add(new(ReasonCodes.CreditLimit,
                $"That would pass your limit of {_s.MaxCreditHours} credit hours. Drop a course first."));

        return failures;
    }

    /// <summary>
    /// Active registrations that no longer satisfy the rules for the student's current record,
    /// e.g. after an administrator changed the GPA or semester. Courses in <paramref name="ignoreCourseIds"/> are skipped.
    /// </summary>
    public IReadOnlyList<string> RegistrationIssues(IReadOnlySet<int>? ignoreCourseIds = null)
    {
        var issues = new List<string>();
        var regs = _s.ActiveRegistrations
            .Where(r => !IsPassed(r.CourseId) && (ignoreCourseIds is null || !ignoreCourseIds.Contains(r.CourseId)))
            .ToList();
        foreach (var r in regs)
        {
            _planByCourse.TryGetValue(r.CourseId, out var pc);
            var needs = (pc?.Course ?? r.Course).Prerequisites.Where(p => !IsPassed(p.PrerequisiteCourseId))
                .Select(p => p.PrerequisiteCourse.Code).OrderBy(c => c, StringComparer.Ordinal).ToList();
            if (needs.Count > 0) issues.Add($"{r.CourseCodeSnapshot} needs {string.Join(", ", needs)}");
        }
        if (regs.Sum(r => r.CreditHoursSnapshot) > _s.MaxCreditHours)
            issues.Add($"Registered hours are above the limit of {_s.MaxCreditHours}");
        return issues;
    }
}
