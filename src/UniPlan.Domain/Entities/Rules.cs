namespace UniPlan.Domain.Entities;

/// <summary>
/// One GPA band and its maximum credit hours per semester (FR-CRD-01, FR-CRD-05).
/// Example: 1.50 (inclusive) to 2.00 (inclusive) => 15 hours.
/// </summary>
public class GpaCreditRule
{
    public int Id { get; set; }
    public decimal MinGpa { get; set; }
    public bool MinInclusive { get; set; } = true;
    public decimal MaxGpa { get; set; }
    public bool MaxInclusive { get; set; } = true;
    public int MaxCreditHours { get; set; }

    public bool Contains(decimal gpa) =>
        (MinInclusive ? gpa >= MinGpa : gpa > MinGpa) &&
        (MaxInclusive ? gpa <= MaxGpa : gpa < MaxGpa);
}

/// <summary>Single-row table with system-wide academic settings.</summary>
public class AcademicSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    /// <summary>Credit-hour limit for a student who has no GPA yet (first semester).</summary>
    public int NoGpaMaxCreditHours { get; set; } = 18;
}
