namespace UniPlan.Domain.Entities;

/// <summary>An academic subject. Courses are disabled, never deleted, so past registrations stay valid (FR-ADM-14).</summary>
public class Course
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int CreditHours { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }

    /// <summary>Courses that must be passed before this one.</summary>
    public ICollection<CoursePrerequisite> Prerequisites { get; set; } = new List<CoursePrerequisite>();

    /// <summary>Courses that require this one.</summary>
    public ICollection<CoursePrerequisite> RequiredBy { get; set; } = new List<CoursePrerequisite>();

    public ICollection<StudyPlanCourse> StudyPlanCourses { get; set; } = new List<StudyPlanCourse>();
    public ICollection<Section> Sections { get; set; } = new List<Section>();
}

/// <summary>Simple prerequisite: <see cref="PrerequisiteCourseId"/> must be passed before <see cref="CourseId"/>.</summary>
public class CoursePrerequisite
{
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int PrerequisiteCourseId { get; set; }
    public Course PrerequisiteCourse { get; set; } = null!;
}
