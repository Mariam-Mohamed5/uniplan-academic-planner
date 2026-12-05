using UniPlan.Domain.Entities;
using UniPlan.Domain.Rules;

namespace UniPlan.Application.Academic;

/// <summary>
/// Everything needed to evaluate one student's academic situation in the current semester.
/// Built once per request; all status and eligibility rules run on it without further database access.
/// </summary>
public sealed record StudentAcademicSnapshot
{
    public required int StudentId { get; init; }
    public required string FullName { get; init; }
    public required int StudentSemester { get; init; }
    public required decimal? Gpa { get; init; }
    public required StudyPlan Plan { get; init; }

    /// <summary>Active plan courses with Course and prerequisites loaded.</summary>
    public required IReadOnlyList<StudyPlanCourse> PlanCourses { get; init; }

    /// <summary>Passed courses (plan or not) keyed by course id.</summary>
    public required IReadOnlyDictionary<int, Course> PassedCourses { get; init; }

    public required Semester? CurrentSemester { get; init; }

    /// <summary>Active registrations in the current semester, with Course and Section.Meetings.</summary>
    public required IReadOnlyList<Registration> ActiveRegistrations { get; init; }

    /// <summary>All sections of the current semester, with Meetings.</summary>
    public required IReadOnlyList<Section> CurrentSections { get; init; }

    public required IReadOnlyList<GpaCreditRule> CreditRules { get; init; }
    public required int NoGpaMaxCreditHours { get; init; }
    public required DateOnly Today { get; init; }

    public int MaxCreditHours => CreditLimitPolicy.GetMaxCreditHours(Gpa, CreditRules, NoGpaMaxCreditHours);

    public int RegisteredCreditHours => ActiveRegistrations.Sum(r => r.CreditHoursSnapshot);

    /// <summary>Earned hours count passed courses only, never current registrations (FR-PRG-06).</summary>
    public int PassedCreditHours => PassedCourses.Values.Sum(c => c.CreditHours);

    public int TotalCreditHours => Plan.TotalCreditHours;

    public int RemainingCreditHours => Math.Max(0, TotalCreditHours - PassedCreditHours);

    public int ProgressPercent => TotalCreditHours <= 0
        ? 0
        : Math.Min(100, (int)Math.Round(PassedCreditHours * 100.0 / TotalCreditHours, MidpointRounding.AwayFromZero));

    public bool IsRegistrationOpen => CurrentSemester?.IsRegistrationOpen(Today) == true;

    public bool IsDropOpen => CurrentSemester?.IsDropOpen(Today) == true;
}
