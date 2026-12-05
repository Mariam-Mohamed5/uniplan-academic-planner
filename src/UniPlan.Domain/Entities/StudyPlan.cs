namespace UniPlan.Domain.Entities;

/// <summary>A program's list of courses distributed across semesters.</summary>
public class StudyPlan
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ProgramName { get; set; } = string.Empty;
    public int TotalCreditHours { get; set; }
    public int SemesterCount { get; set; } = 8;
    public bool IsActive { get; set; } = true;

    public ICollection<StudyPlanCourse> Courses { get; set; } = new List<StudyPlanCourse>();
}

/// <summary>Assigns a course to a semester of a study plan. Removing a course from the plan sets IsActive = false.</summary>
public class StudyPlanCourse
{
    public int StudyPlanId { get; set; }
    public StudyPlan StudyPlan { get; set; } = null!;
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;

    /// <summary>Plan semester, 1..SemesterCount.</summary>
    public int SemesterNumber { get; set; }

    public bool IsActive { get; set; } = true;
}
