using UniPlan.Domain.Enums;

namespace UniPlan.Domain.Entities;

/// <summary>An academic term (e.g. "Fall 2026") with its registration and drop windows.</summary>
public class Semester
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public TermSeason Season { get; set; }
    public int Year { get; set; }
    public bool IsCurrent { get; set; }

    public DateOnly RegistrationStart { get; set; }
    public DateOnly RegistrationEnd { get; set; }
    public DateOnly DropStart { get; set; }
    public DateOnly DropEnd { get; set; }

    public ICollection<Section> Sections { get; set; } = new List<Section>();

    public bool IsRegistrationOpen(DateOnly today) => today >= RegistrationStart && today <= RegistrationEnd;

    public bool IsDropOpen(DateOnly today) => today >= DropStart && today <= DropEnd;

    /// <summary>
    /// Plan semesters that normally run in this term: odd plan semesters in Fall, even ones in Spring.
    /// Used only to warn a student whose plan semester does not match the term.
    /// </summary>
    public bool IsRegularTermFor(int planSemesterNumber) => Season switch
    {
        TermSeason.Fall => planSemesterNumber % 2 == 1,
        TermSeason.Spring => planSemesterNumber % 2 == 0,
        _ => true
    };
}
