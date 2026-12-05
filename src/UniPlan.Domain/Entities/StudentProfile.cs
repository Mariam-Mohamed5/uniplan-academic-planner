using UniPlan.Domain.Enums;

namespace UniPlan.Domain.Entities;

/// <summary>Academic record of a student. Linked one-to-one with an identity account through <see cref="UserId"/>.</summary>
public class StudentProfile
{
    public int Id { get; set; }

    /// <summary>Identity user id (AspNetUsers.Id).</summary>
    public Guid UserId { get; set; }

    public string StudentNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;

    /// <summary>Normalized (lower-case) university email, copied from the identity account at sign-up.</summary>
    public string Email { get; set; } = string.Empty;

    public int StudyPlanId { get; set; }
    public StudyPlan StudyPlan { get; set; } = null!;

    /// <summary>The student's semester within the study plan (1..8).</summary>
    public int CurrentSemesterNumber { get; set; } = 1;

    /// <summary>Cumulative GPA on a 0.00–4.00 scale; null for a new student without a GPA.</summary>
    public decimal? Gpa { get; set; }

    /// <summary>
    /// Incremented inside every registration/drop transaction. The update takes a row lock,
    /// which serializes concurrent operations of the same student (credit limit and time clash checks).
    /// </summary>
    public int OperationSequence { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public ICollection<StudentCourseRecord> CourseRecords { get; set; } = new List<StudentCourseRecord>();
    public ICollection<Registration> Registrations { get; set; } = new List<Registration>();
}

/// <summary>A course result on the student's academic record (passed courses, FR-PRO-04).</summary>
public class StudentCourseRecord
{
    public int Id { get; set; }
    public int StudentProfileId { get; set; }
    public StudentProfile StudentProfile { get; set; } = null!;
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public CourseRecordResult Result { get; set; } = CourseRecordResult.Passed;
    public DateTime RecordedAtUtc { get; set; }
}
