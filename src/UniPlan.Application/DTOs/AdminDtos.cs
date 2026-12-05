namespace UniPlan.Application.DTOs;

/// <summary>Course as seen by an administrator, with its sections in the current semester.</summary>
public sealed record AdminCourseDto(
    int Id, string Code, string Title, int CreditHours, int? PlanSemester, bool InPlan, bool IsActive,
    bool IsOffered, IReadOnlyList<string> Prerequisites, IReadOnlyList<SectionDto> Sections);

/// <param name="Code">Letters, digits and dashes. Cannot be changed after creation. Example: CS999</param>
/// <param name="PlanSemester">Study plan semester, 1–8.</param>
/// <param name="InPlan">Whether the course belongs to the study plan.</param>
/// <param name="IsActive">False disables the course without touching past registrations.</param>
/// <param name="Prerequisites">Course codes that must be passed first.</param>
public sealed record CourseUpsertRequest(
    string Code, string Title, int CreditHours, int PlanSemester, bool InPlan, bool IsActive,
    IReadOnlyList<string>? Prerequisites);

public sealed record CourseStatusRequest(bool IsActive);

public sealed record PrerequisitesRequest(IReadOnlyList<string> Prerequisites);

/// <param name="SemesterNumber">Plan semester 1–8.</param>
/// <param name="InPlan">Add to (true) or remove from (false) the study plan.</param>
public sealed record PlanAssignmentRequest(int SemesterNumber, bool InPlan);

public sealed record StudyPlanAdminDto(
    int Id, string Name, string ProgramName, int TotalCreditHours, int SemesterCount, int CourseCount, int PlanCreditHours);

public sealed record UpdateStudyPlanRequest(string Name, string ProgramName, int TotalCreditHours);

/// <param name="SemesterId">Defaults to the current semester.</param>
/// <param name="Name">Section label. Example: A</param>
public sealed record SectionUpsertRequest(
    int CourseId, int? SemesterId, string Name, int Capacity, string Instructor, string? Room, bool IsOpen,
    IReadOnlyList<MeetingDto> Meetings);

public sealed record CapacityRequest(int Capacity);

public sealed record SectionStatusRequest(bool IsOpen);

public sealed record AdminSectionDto(
    SectionDto Section, int CourseId, string CourseCode, string CourseTitle, int SemesterId, string SemesterName);

public sealed record SectionStudentDto(int StudentId, string StudentNumber, string FullName, string Email, DateTime RegisteredAtUtc);

/// <param name="Season">Fall, Spring or Summer.</param>
public sealed record SemesterUpsertRequest(
    string Name, string Season, int Year, DateOnly RegistrationStart, DateOnly RegistrationEnd,
    DateOnly DropStart, DateOnly DropEnd);

/// <summary>One GPA band. Example: { minGpa: 1.5, minInclusive: true, maxGpa: 2.0, maxInclusive: true, maxCreditHours: 15 }</summary>
public sealed record CreditRuleDto(decimal MinGpa, bool MinInclusive, decimal MaxGpa, bool MaxInclusive, int MaxCreditHours);

/// <param name="Rules">Bands that together cover 0.00–4.00 with no gaps or overlaps.</param>
/// <param name="NoGpaMaxCreditHours">Limit for students without a GPA yet.</param>
public sealed record CreditRulesDto(IReadOnlyList<CreditRuleDto> Rules, int NoGpaMaxCreditHours);

public sealed record AdminStudentDto(
    int Id, string StudentNumber, string FullName, string Email, int CurrentSemesterNumber, decimal? Gpa,
    int PassedCreditHours, int ActiveRegistrations);

public sealed record AcademicRecordDto(
    int StudentId, string StudentNumber, string FullName, string Email, int CurrentSemesterNumber, decimal? Gpa,
    int MaxCreditHours, IReadOnlyList<string> PassedCourseCodes);

/// <param name="ConfirmWarnings">
/// Set to true to save even when the change affects current registrations. Without it the API answers
/// 409 RECORD_CHANGE_NEEDS_CONFIRMATION with the list of warnings.
/// </param>
public sealed record UpdateAcademicRecordRequest(
    int CurrentSemesterNumber, decimal? Gpa, IReadOnlyList<string> PassedCourseCodes, bool ConfirmWarnings = false);

public sealed record AdminRegistrationDto(
    int Id, int StudentId, string StudentNumber, string StudentName, string StudentEmail, int CourseId,
    string CourseCode, string CourseTitle, int SectionId, string SectionName, int SemesterId, string SemesterName,
    int CreditHours, string Status, DateTime RegisteredAtUtc, DateTime? DroppedAtUtc, DateTime? CompletedAtUtc);

/// <param name="Source">"website" (saved by an admin), "appsettings" (configuration / user-secrets) or "none".</param>
/// <param name="HasPassword">True when a password is stored; the password itself is never returned.</param>
public sealed record EmailSettingsDto(
    bool Configured, string Source, string? Host, int Port, string Security, string? Username,
    string? FromAddress, string FromName, bool HasPassword, DateTime? UpdatedAtUtc);

/// <param name="Host">SMTP server. Gmail: smtp.gmail.com, Outlook: smtp.office365.com</param>
/// <param name="Port">Usually 587.</param>
/// <param name="Security">StartTls (usual), SslOnConnect, Auto or None.</param>
/// <param name="Username">Mailbox used to sign in, e.g. yourname@gmail.com</param>
/// <param name="Password">App Password. Leave empty to keep the stored one.</param>
/// <param name="FromAddress">Sender address; defaults to Username.</param>
public sealed record UpdateEmailSettingsRequest(
    string Host, int Port, string Security, string? Username, string? Password, string? FromAddress, string? FromName);
