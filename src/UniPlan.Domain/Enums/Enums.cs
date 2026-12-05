namespace UniPlan.Domain.Enums;

/// <summary>Season of an academic semester (term).</summary>
public enum TermSeason
{
    Fall = 1,
    Spring = 2,
    Summer = 3
}

/// <summary>Lifecycle of a registration record. Records are never deleted (FR-REG-07).</summary>
public enum RegistrationStatus
{
    Active = 1,
    Dropped = 2,
    Completed = 3
}

/// <summary>Audit actions written to the registration history.</summary>
public enum RegistrationAction
{
    Registered = 1,
    Dropped = 2,
    Completed = 3
}

/// <summary>Result recorded for a course a student has taken.</summary>
public enum CourseRecordResult
{
    Passed = 1,
    Failed = 2
}

/// <summary>Course status shown on the study plan and catalog (SRS 3.3.1).</summary>
public enum CourseStatus
{
    Completed = 1,
    Registered = 2,
    Available = 3,
    Locked = 4,
    NotOffered = 5
}
