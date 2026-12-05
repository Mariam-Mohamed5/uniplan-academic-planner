using UniPlan.Domain.Enums;

namespace UniPlan.Domain.Entities;

/// <summary>
/// A student's registration in a section. Never deleted; dropping changes the status (FR-REG-07).
/// Course and section details are copied at registration time so later edits cannot corrupt history (BR-12).
/// </summary>
public class Registration
{
    public int Id { get; set; }
    public int StudentProfileId { get; set; }
    public StudentProfile StudentProfile { get; set; } = null!;
    public int SectionId { get; set; }
    public Section Section { get; set; } = null!;
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int SemesterId { get; set; }
    public Semester Semester { get; set; } = null!;

    public RegistrationStatus Status { get; set; } = RegistrationStatus.Active;

    public string CourseCodeSnapshot { get; set; } = string.Empty;
    public string CourseTitleSnapshot { get; set; } = string.Empty;
    public string SectionNameSnapshot { get; set; } = string.Empty;
    public int CreditHoursSnapshot { get; set; }

    public DateTime RegisteredAtUtc { get; set; }
    public DateTime? DroppedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public ICollection<RegistrationEvent> Events { get; set; } = new List<RegistrationEvent>();

    public void Drop(DateTime nowUtc, Guid? byUserId)
    {
        if (Status != RegistrationStatus.Active)
            throw new InvalidOperationException("Only an active registration can be dropped.");
        Status = RegistrationStatus.Dropped;
        DroppedAtUtc = nowUtc;
        Events.Add(new RegistrationEvent { Action = RegistrationAction.Dropped, OccurredAtUtc = nowUtc, PerformedByUserId = byUserId });
    }

    public void Complete(DateTime nowUtc, Guid? byUserId)
    {
        if (Status != RegistrationStatus.Active)
            throw new InvalidOperationException("Only an active registration can be completed.");
        Status = RegistrationStatus.Completed;
        CompletedAtUtc = nowUtc;
        Events.Add(new RegistrationEvent { Action = RegistrationAction.Completed, OccurredAtUtc = nowUtc, PerformedByUserId = byUserId });
    }
}

/// <summary>Registration history (audit trail).</summary>
public class RegistrationEvent
{
    public long Id { get; set; }
    public int RegistrationId { get; set; }
    public Registration Registration { get; set; } = null!;
    public RegistrationAction Action { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public Guid? PerformedByUserId { get; set; }
}
