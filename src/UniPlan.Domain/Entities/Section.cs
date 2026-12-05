namespace UniPlan.Domain.Entities;

/// <summary>A specific offering of a course in a semester, with a capacity and lecture times.</summary>
public class Section
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int SemesterId { get; set; }
    public Semester Semester { get; set; } = null!;

    /// <summary>Section label, e.g. "A".</summary>
    public string Name { get; set; } = string.Empty;

    public int Capacity { get; set; }

    /// <summary>Number of active registrations. Changed only through atomic database updates.</summary>
    public int EnrolledCount { get; set; }

    public string Instructor { get; set; } = string.Empty;
    public string? Room { get; set; }

    /// <summary>A closed section accepts no new registrations (FR-ADM-16).</summary>
    public bool IsOpen { get; set; } = true;

    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<LectureSchedule> Meetings { get; set; } = new List<LectureSchedule>();

    public int SeatsLeft => Math.Max(0, Capacity - EnrolledCount);

    public bool CanAcceptRegistration => IsOpen && EnrolledCount < Capacity;
}

/// <summary>One weekly lecture meeting of a section.</summary>
public class LectureSchedule
{
    public int Id { get; set; }
    public int SectionId { get; set; }
    public Section Section { get; set; } = null!;
    public DayOfWeek Day { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
}
