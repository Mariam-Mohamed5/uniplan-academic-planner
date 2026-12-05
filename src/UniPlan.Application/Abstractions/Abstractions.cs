using UniPlan.Application.Common;
using UniPlan.Domain.Entities;

namespace UniPlan.Application.Abstractions;

/// <summary>Time source. <see cref="Today"/> is the calendar date in the university's time zone.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
    DateOnly Today { get; }
}

/// <summary>Commits changes and runs work inside a database transaction.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction (retried as a whole on transient failures).
    /// The transaction commits only if <paramref name="work"/> completes without throwing.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default);
}

public interface IStudentRepository
{
    /// <summary>Tracked profile with passed course records and their courses.</summary>
    Task<StudentProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default);

    Task<StudentProfile?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<bool> StudentNumberExistsAsync(string studentNumber, CancellationToken ct = default);
    Task<PagedResult<StudentSummaryRow>> SearchAsync(string? query, int? currentSemesterId, PageRequest page, CancellationToken ct = default);
    Task AddAsync(StudentProfile student, CancellationToken ct = default);

    /// <summary>
    /// Takes an exclusive row lock on the student until the current transaction ends, serializing
    /// registration and drop operations of the same student.
    /// </summary>
    Task LockForUpdateAsync(int studentId, CancellationToken ct = default);

    void RemoveCourseRecord(StudentCourseRecord record);
}

/// <summary>Read model for the admin student list.</summary>
public sealed record StudentSummaryRow(
    int Id, string StudentNumber, string FullName, string Email, int CurrentSemesterNumber,
    decimal? Gpa, int PassedCreditHours, int ActiveRegistrations);

public interface ICourseRepository
{
    /// <summary>All courses with prerequisites and plan assignments (read-only).</summary>
    Task<List<Course>> GetAllWithDetailsAsync(CancellationToken ct = default);

    /// <summary>Tracked course with prerequisites and plan assignments.</summary>
    Task<Course?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default);

    Task<bool> CodeExistsAsync(string code, int? excludeId, CancellationToken ct = default);
    Task<List<Course>> GetByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct = default);
    Task AddAsync(Course course, CancellationToken ct = default);
    void RemovePrerequisite(CoursePrerequisite prerequisite);
}

public interface IStudyPlanRepository
{
    Task<StudyPlan?> GetDefaultAsync(CancellationToken ct = default);
    Task<StudyPlan?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<List<StudyPlan>> GetAllAsync(CancellationToken ct = default);

    /// <summary>Active plan courses with Course and Course.Prerequisites.PrerequisiteCourse loaded.</summary>
    Task<List<StudyPlanCourse>> GetActivePlanCoursesAsync(int studyPlanId, CancellationToken ct = default);

    Task<StudyPlanCourse?> GetPlanCourseAsync(int studyPlanId, int courseId, CancellationToken ct = default);
    Task AddPlanCourseAsync(StudyPlanCourse planCourse, CancellationToken ct = default);
}

public interface ISemesterRepository
{
    Task<Semester?> GetCurrentAsync(CancellationToken ct = default);
    Task<Semester?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<List<Semester>> GetAllAsync(CancellationToken ct = default);
    Task<bool> NameExistsAsync(string name, int? excludeId, CancellationToken ct = default);
    Task AddAsync(Semester semester, CancellationToken ct = default);
}

public interface ISectionRepository
{
    /// <summary>Sections of a semester with Course and Meetings (read-only).</summary>
    Task<List<Section>> GetBySemesterAsync(int semesterId, int? courseId = null, CancellationToken ct = default);

    /// <summary>Tracked section with Course, Semester and Meetings.</summary>
    Task<Section?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<bool> NameExistsAsync(int courseId, int semesterId, string name, int? excludeId, CancellationToken ct = default);
    Task<bool> HasAnyRegistrationAsync(int sectionId, CancellationToken ct = default);
    Task AddAsync(Section section, CancellationToken ct = default);
    void Remove(Section section);
    void RemoveMeeting(LectureSchedule meeting);

    /// <summary>Atomically takes one seat if the section is open and not full. Returns false otherwise (BR-11).</summary>
    Task<bool> TryReserveSeatAsync(int sectionId, CancellationToken ct = default);

    /// <summary>Atomically gives back one seat.</summary>
    Task ReleaseSeatAsync(int sectionId, CancellationToken ct = default);

    /// <summary>Atomically sets capacity only if it is not below the current enrolment (FR-ADM-16).</summary>
    Task<bool> TrySetCapacityAsync(int sectionId, int capacity, CancellationToken ct = default);
}

public interface IRegistrationRepository
{
    /// <summary>Active registrations of a student in a semester, with Course and Section.Meetings.</summary>
    Task<List<Registration>> GetActiveForStudentAsync(int studentId, int semesterId, CancellationToken ct = default);

    /// <summary>Active registrations of several students in a semester, with Course and Section.Meetings.</summary>
    Task<List<Registration>> GetActiveForStudentsAsync(IReadOnlyCollection<int> studentIds, int semesterId, CancellationToken ct = default);

    /// <summary>All registrations of a student (any status), with Semester.</summary>
    Task<List<Registration>> GetHistoryForStudentAsync(int studentId, CancellationToken ct = default);

    /// <summary>Tracked registration with Section.</summary>
    Task<Registration?> GetByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Active registrations of a course in a semester, with StudentProfile.</summary>
    Task<List<Registration>> GetActiveForCourseAsync(int courseId, int semesterId, CancellationToken ct = default);

    /// <summary>Active registrations of a section, with StudentProfile.</summary>
    Task<List<Registration>> GetActiveForSectionAsync(int sectionId, CancellationToken ct = default);

    Task<bool> AnyActiveForCourseAsync(int courseId, CancellationToken ct = default);
    Task<PagedResult<Registration>> SearchAsync(RegistrationSearch search, CancellationToken ct = default);
    Task AddAsync(Registration registration, CancellationToken ct = default);
}

public sealed record RegistrationSearch(
    string? StudentQuery, int? SemesterId, int? SectionId, int? StudentId, PageRequest Page);

public interface IAcademicRulesRepository
{
    Task<List<GpaCreditRule>> GetCreditRulesAsync(CancellationToken ct = default);
    Task<AcademicSettings> GetSettingsAsync(CancellationToken ct = default);
    Task ReplaceCreditRulesAsync(IReadOnlyCollection<GpaCreditRule> rules, CancellationToken ct = default);
}

public interface IPasswordResetOtpRepository
{
    Task<PasswordResetOtp?> GetLatestAsync(Guid userId, CancellationToken ct = default);
    Task<int> CountCreatedSinceAsync(Guid userId, DateTime sinceUtc, CancellationToken ct = default);

    /// <summary>OTPs that are not consumed or invalidated (tracked).</summary>
    Task<List<PasswordResetOtp>> GetOpenAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Atomically adds one failed attempt and returns the new count.</summary>
    Task<int> RegisterFailedAttemptAsync(int otpId, CancellationToken ct = default);

    Task AddAsync(PasswordResetOtp otp, CancellationToken ct = default);
}
