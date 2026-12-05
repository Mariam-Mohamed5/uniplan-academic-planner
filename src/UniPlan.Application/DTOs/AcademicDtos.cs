namespace UniPlan.Application.DTOs;

/// <param name="Day">Sun, Mon, Tue, Wed, Thu, Fri or Sat.</param>
/// <param name="Start">HH:mm, e.g. 08:00</param>
/// <param name="End">HH:mm, e.g. 10:00</param>
public sealed record MeetingDto(string Day, string Start, string End);

public sealed record SectionDto(
    int Id, string Name, int Capacity, int Enrolled, int SeatsLeft, bool IsOpen,
    string Instructor, string? Room, IReadOnlyList<MeetingDto> Meetings, string Schedule);

/// <summary>Why a course is locked or a registration was rejected.</summary>
public sealed record ReasonDto(string Code, string Message);

/// <param name="Status">Completed, Registered, Available, Locked or NotOffered.</param>
public sealed record PlanCourseDto(
    int Id, string Code, string Title, int CreditHours, int Semester,
    IReadOnlyList<string> Prerequisites, string Status, IReadOnlyList<ReasonDto> Reasons);

public sealed record StudyPlanSemesterDto(int Number, int CreditHours, IReadOnlyList<PlanCourseDto> Courses);

public sealed record StudyPlanDto(
    int StudyPlanId, string Name, string ProgramName, int TotalCreditHours, int StudentSemester,
    IReadOnlyList<StudyPlanSemesterDto> Semesters);

public sealed record CatalogCourseDto(
    int Id, string Code, string Title, int CreditHours, int Semester, IReadOnlyList<string> Prerequisites,
    string Status, IReadOnlyList<ReasonDto> Reasons, int? RegistrationId, string? RegisteredSectionName,
    IReadOnlyList<SectionDto> Sections);

public sealed record SemesterInfoDto(
    int Id, string Name, string Season, int Year, bool IsCurrent,
    DateOnly RegistrationStart, DateOnly RegistrationEnd, DateOnly DropStart, DateOnly DropEnd,
    bool IsRegistrationOpen, bool IsDropOpen);

public sealed record DashboardDto(
    string StudentName, string ProgramName, SemesterInfoDto? CurrentSemester, decimal? Gpa,
    int CurrentSemesterNumber, bool IsSemesterInTerm, int PassedCreditHours, int TotalCreditHours,
    int RemainingCreditHours, int RegisteredCourses, int RegisteredCreditHours, int MaxCreditHours,
    int AvailableCreditHours, int ProgressPercent, IReadOnlyList<string> RegistrationIssues);

public sealed record CourseBriefDto(int Id, string Code, string Title, int? Semester, int CreditHours);

public sealed record ProgressDto(
    int TotalCreditHours, int PassedCreditHours, int RemainingCreditHours, int ProgressPercent,
    IReadOnlyList<CourseBriefDto> CompletedCourses, IReadOnlyList<CourseBriefDto> OutstandingCourses);

public sealed record RegisteredCourseDto(
    int RegistrationId, int CourseId, string Code, string Title, int CreditHours, int SectionId,
    string SectionName, string Instructor, string? Room, IReadOnlyList<MeetingDto> Meetings, string Schedule,
    DateTime RegisteredAtUtc);

public sealed record StudentProfileDto(
    int Id, string StudentNumber, string FullName, string Email, string ProgramName, string StudyPlanName,
    int TotalCreditHours, int CurrentSemesterNumber, decimal? Gpa, int MaxCreditHours, int PassedCreditHours,
    int RemainingCreditHours, int ProgressPercent, IReadOnlyList<CourseBriefDto> PassedCourses,
    IReadOnlyList<CourseBriefDto> OutstandingCourses, IReadOnlyList<RegisteredCourseDto> CurrentRegistrations);

/// <param name="Status">Active, Dropped or Completed.</param>
public sealed record RegistrationHistoryDto(
    int RegistrationId, int CourseId, string Code, string Title, string SectionName, int SemesterId,
    string SemesterName, int CreditHours, string Status, DateTime RegisteredAtUtc, DateTime? DroppedAtUtc,
    DateTime? CompletedAtUtc);

/// <param name="SectionId">Section to register in. One course per operation (FR-REG-08).</param>
public sealed record RegisterCourseRequest(int SectionId);

public sealed record RegistrationCheckDto(
    bool Eligible, IReadOnlyList<ReasonDto> Failures, int CourseId, string CourseCode, string CourseTitle,
    int CreditHours, SectionDto Section, int RegisteredCreditHours, int CreditHoursAfter, int MaxCreditHours);

public sealed record ScheduleEntryDto(
    int RegistrationId, int CourseId, string Code, string Title, string SectionName, string Day,
    string Start, string End, string? Room, string Instructor);

public sealed record WeeklyScheduleDto(string? SemesterName, int TotalCreditHours, IReadOnlyList<ScheduleEntryDto> Entries);
