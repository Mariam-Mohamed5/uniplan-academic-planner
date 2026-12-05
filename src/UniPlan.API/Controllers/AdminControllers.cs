using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniPlan.API.Common;
using UniPlan.Application.Abstractions;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Services;
using UniPlan.Application.Services.Admin;
using UniPlan.Infrastructure.Email;
using UniPlan.Infrastructure.Security;
using System.Security.Claims;

namespace UniPlan.API.Controllers.Admin;

[Authorize(Roles = Roles.Admin)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
public abstract class AdminControllerBase : ApiControllerBase
{
}

/// <summary>Courses, prerequisites and study-plan membership.</summary>
[Route("api/v1/admin/courses")]
[Tags("Admin – Courses")]
public sealed class AdminCoursesController(IAdminCourseService courses) : AdminControllerBase
{
    /// <summary>All courses (including disabled and not-in-plan) with their current-semester sections.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<AdminCourseDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> List([FromQuery] string? search, [FromQuery] int? semester, CancellationToken ct) => Run(async () =>
        OkData(await courses.GetCoursesAsync(search, semester, ct)));

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<AdminCourseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(int id, CancellationToken ct) => Run(async () => OkData(await courses.GetCourseAsync(id, ct)));

    /// <summary>Adds a course. Duplicate codes, unknown or self prerequisites are rejected.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<AdminCourseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Create(CourseUpsertRequest request, CancellationToken ct) => Run(async () =>
        CreatedData(await courses.CreateCourseAsync(request, ct), $"Saved {request.Code.Trim().ToUpperInvariant()}."));

    /// <summary>Edits a course. Changes that would break existing registrations are rejected (BR-12).</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<AdminCourseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Update(int id, CourseUpsertRequest request, CancellationToken ct) => Run(async () =>
    {
        var result = await courses.UpdateCourseAsync(id, request, ct);
        return OkData(result, $"Saved {result.Code}.");
    });

    /// <summary>Enables or disables a course. Disabling keeps all historical records.</summary>
    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(typeof(ApiResponse<AdminCourseDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> SetStatus(int id, CourseStatusRequest request, CancellationToken ct) => Run(async () =>
    {
        var result = await courses.SetActiveAsync(id, request.IsActive, ct);
        return OkData(result, (result.IsActive ? "Enabled " : "Disabled ") + result.Code + ".");
    });

    /// <summary>Replaces the prerequisites of a course. Cycles and self references are rejected.</summary>
    [HttpPut("{id:int}/prerequisites")]
    [ProducesResponseType(typeof(ApiResponse<AdminCourseDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> SetPrerequisites(int id, PrerequisitesRequest request, CancellationToken ct) => Run(async () =>
        OkData(await courses.SetPrerequisitesAsync(id, request.Prerequisites, ct)));

    /// <summary>Adds the course to, or removes it from, the study plan and sets its plan semester.</summary>
    [HttpPut("{id:int}/plan")]
    [ProducesResponseType(typeof(ApiResponse<AdminCourseDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> AssignToPlan(int id, PlanAssignmentRequest request, CancellationToken ct) => Run(async () =>
    {
        var result = await courses.AssignToPlanAsync(id, request, ct);
        return OkData(result, (result.InPlan ? "Added to the plan: " : "Removed from the plan: ") + result.Code + ".");
    });
}

/// <summary>Sections, capacity and lecture times.</summary>
[Route("api/v1/admin/sections")]
[Tags("Admin – Sections")]
public sealed class AdminSectionsController(IAdminSectionService sections) : AdminControllerBase
{
    /// <summary>Sections of a semester (default: current), optionally of one course, with enrolment and seats.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<AdminSectionDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> List([FromQuery] int? semesterId, [FromQuery] int? courseId, CancellationToken ct) => Run(async () =>
        OkData(await sections.GetSectionsAsync(semesterId, courseId, ct)));

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<AdminSectionDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> Get(int id, CancellationToken ct) => Run(async () => OkData(await sections.GetSectionAsync(id, ct)));

    /// <summary>Creates a section (default: in the current semester).</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<AdminSectionDto>), StatusCodes.Status201Created)]
    public Task<IActionResult> Create(SectionUpsertRequest request, CancellationToken ct) => Run(async () =>
        CreatedData(await sections.CreateAsync(request, ct)));

    /// <summary>Edits a section. Capacity cannot go below enrolment; new times cannot clash for enrolled students.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<AdminSectionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Update(int id, SectionUpsertRequest request, CancellationToken ct) => Run(async () =>
        OkData(await sections.UpdateAsync(id, request, ct)));

    /// <summary>Changes capacity atomically (never below the number of enrolled students).</summary>
    [HttpPatch("{id:int}/capacity")]
    [ProducesResponseType(typeof(ApiResponse<AdminSectionDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> SetCapacity(int id, CapacityRequest request, CancellationToken ct) => Run(async () =>
    {
        var result = await sections.SetCapacityAsync(id, request.Capacity, ct);
        return OkData(result, $"Capacity updated for {result.CourseCode}.");
    });

    /// <summary>Opens or closes a section to new registrations.</summary>
    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(typeof(ApiResponse<AdminSectionDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> SetStatus(int id, SectionStatusRequest request, CancellationToken ct) => Run(async () =>
    {
        var r = await sections.SetOpenAsync(id, request.IsOpen, ct);
        return OkData(r, $"Section {r.Section.Name} of {r.CourseCode} is now {(r.Section.IsOpen ? "open" : "closed")}.");
    });

    /// <summary>Deletes a section that has never had a registration; otherwise close it instead.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Delete(int id, CancellationToken ct) => Run(async () =>
    {
        await sections.DeleteAsync(id, ct);
        return NoContent();
    });

    /// <summary>Students actively registered in the section.</summary>
    [HttpGet("{id:int}/students")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<SectionStudentDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> Students(int id, CancellationToken ct) => Run(async () => OkData(await sections.GetStudentsAsync(id, ct)));
}

/// <summary>Semesters, registration/drop periods, GPA credit-hour rules and study plans.</summary>
[Route("api/v1/admin")]
[Tags("Admin – Semester and rules")]
public sealed class AdminSettingsController(IAdminSettingsService settings) : AdminControllerBase
{
    [HttpGet("semesters")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<SemesterInfoDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> Semesters(CancellationToken ct) => Run(async () => OkData(await settings.GetSemestersAsync(ct)));

    [HttpPost("semesters")]
    [ProducesResponseType(typeof(ApiResponse<SemesterInfoDto>), StatusCodes.Status201Created)]
    public Task<IActionResult> CreateSemester(SemesterUpsertRequest request, CancellationToken ct) => Run(async () =>
        CreatedData(await settings.CreateSemesterAsync(request, ct)));

    /// <summary>Edits name and the registration and drop periods.</summary>
    [HttpPut("semesters/{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<SemesterInfoDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> UpdateSemester(int id, SemesterUpsertRequest request, CancellationToken ct) => Run(async () =>
        OkData(await settings.UpdateSemesterAsync(id, request, ct), "Settings saved."));

    /// <summary>Makes this the current semester.</summary>
    [HttpPost("semesters/{id:int}/set-current")]
    [ProducesResponseType(typeof(ApiResponse<SemesterInfoDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> SetCurrent(int id, CancellationToken ct) => Run(async () => OkData(await settings.SetCurrentSemesterAsync(id, ct)));

    [HttpGet("credit-rules")]
    [ProducesResponseType(typeof(ApiResponse<CreditRulesDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> CreditRules(CancellationToken ct) => Run(async () => OkData(await settings.GetCreditRulesAsync(ct)));

    /// <summary>Replaces the GPA bands. They must cover 0.00–4.00 with no gaps or overlaps.</summary>
    [HttpPut("credit-rules")]
    [ProducesResponseType(typeof(ApiResponse<CreditRulesDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> UpdateCreditRules(CreditRulesDto request, CancellationToken ct) => Run(async () =>
        OkData(await settings.UpdateCreditRulesAsync(request, ct), "Settings saved."));

    [HttpGet("study-plans")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<StudyPlanAdminDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> StudyPlans(CancellationToken ct) => Run(async () => OkData(await settings.GetStudyPlansAsync(ct)));

    /// <summary>Edits plan name, program and total required credit hours.</summary>
    [HttpPut("study-plans/{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<StudyPlanAdminDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> UpdateStudyPlan(int id, UpdateStudyPlanRequest request, CancellationToken ct) => Run(async () =>
        OkData(await settings.UpdateStudyPlanAsync(id, request, ct)));
}

/// <summary>Student records and registrations.</summary>
[Route("api/v1/admin")]
[Tags("Admin – Students and registrations")]
public sealed class AdminStudentsController(IAdminStudentService students, IAuthService auth) : AdminControllerBase
{
    /// <summary>Searches students by name, email or student number.</summary>
    [HttpGet("students")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<AdminStudentDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> Search([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) => Run(async () =>
        OkData(await students.SearchAsync(search, new PageRequest(page, pageSize), ct)));

    [HttpGet("students/{id:int}/record")]
    [ProducesResponseType(typeof(ApiResponse<AcademicRecordDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> Record(int id, CancellationToken ct) => Run(async () => OkData(await students.GetRecordAsync(id, ct)));

    /// <summary>Updates semester, GPA and passed courses.</summary>
    /// <response code="409">RECORD_CHANGE_NEEDS_CONFIRMATION with <c>details.warnings</c>; resend with <c>confirmWarnings: true</c>.</response>
    [HttpPut("students/{id:int}/record")]
    [ProducesResponseType(typeof(ApiResponse<AcademicRecordDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public Task<IActionResult> UpdateRecord(int id, UpdateAcademicRecordRequest request, CancellationToken ct) => Run(async () =>
        OkData(await students.UpdateRecordAsync(id, request, UserId, ct), "Record saved."));

    /// <summary>All registrations of one student (any status).</summary>
    [HttpGet("students/{id:int}/registrations")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<AdminRegistrationDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> StudentRegistrations(int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 100, CancellationToken ct = default) => Run(async () =>
        OkData(await students.SearchRegistrationsAsync(null, null, null, id, new PageRequest(page, pageSize), ct)));

    /// <summary>Registrations filtered by student/course text, semester and section.</summary>
    [HttpGet("registrations")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<AdminRegistrationDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> Registrations([FromQuery] string? search, [FromQuery] int? semesterId, [FromQuery] int? sectionId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) => Run(async () =>
        OkData(await students.SearchRegistrationsAsync(search, semesterId, sectionId, null, new PageRequest(page, pageSize), ct)));

    /// <summary>Creates another administrator account (the only way besides the startup seed).</summary>
    [HttpPost("users/admins")]
    [ProducesResponseType(typeof(ApiResponse<UserDto>), StatusCodes.Status201Created)]
    public Task<IActionResult> CreateAdmin(CreateAdminRequest request, CancellationToken ct) => Run(async () =>
        CreatedData(await auth.CreateAdminAsync(request, ct)));
}

public sealed record TestEmailRequest(string? To);

public sealed record EmailStatusDto(bool Configured, string? Host, string? Sender);

/// <summary>Email used to send password-reset codes: settings and diagnostics.</summary>
[Route("api/v1/admin/email")]
[Tags("Admin – Email")]
public sealed class AdminEmailController(IEmailSender sender, IEmailSettingsService settings, ILogger<AdminEmailController> logger) : AdminControllerBase
{
    /// <summary>Whether a mail server is configured (no secrets are returned).</summary>
    [HttpGet("status")]
    [ProducesResponseType(typeof(ApiResponse<EmailStatusDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> Status(CancellationToken ct) => Run(async () =>
    {
        var e = await settings.GetAsync(ct);
        return OkData(new EmailStatusDto(e.Configured, e.Host, e.FromAddress ?? e.Username));
    });

    /// <summary>Current settings (the password is never returned, only whether one is stored).</summary>
    [HttpGet("settings")]
    [ProducesResponseType(typeof(ApiResponse<EmailSettingsDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> GetSettings(CancellationToken ct) => Run(async () => OkData(await settings.GetAsync(ct)));

    /// <summary>Saves the mail server from the website. The password is stored encrypted; leave it empty to keep the stored one.</summary>
    [HttpPut("settings")]
    [ProducesResponseType(typeof(ApiResponse<EmailSettingsDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> SaveSettings(UpdateEmailSettingsRequest request, CancellationToken ct) => Run(async () =>
        OkData(await settings.SaveAsync(request, ct), "Email settings saved."));

    /// <summary>Removes the website settings (appsettings / user-secrets are used again, if any).</summary>
    [HttpDelete("settings")]
    [ProducesResponseType(typeof(ApiResponse<EmailSettingsDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> ClearSettings(CancellationToken ct) => Run(async () => OkData(await settings.ClearAsync(ct)));

    /// <summary>Sends a test email right away (default: to the signed-in admin) and reports SMTP errors.</summary>
    /// <response code="422">EMAIL_FAILED with the SMTP error (wrong host, port, user, app password...).</response>
    [HttpPost("test")]
    [ProducesResponseType(typeof(ApiResponse<MessageResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Test(TestEmailRequest request, CancellationToken ct) => Run(async () =>
    {
        var to = string.IsNullOrWhiteSpace(request.To) ? User.FindFirstValue(UniPlanClaims.Email) : request.To.Trim();
        if (string.IsNullOrWhiteSpace(to) || !to.Contains('@'))
            throw new RequestValidationException("to", "Enter a valid email address.");
        try
        {
            await sender.SendAsync(new Application.Abstractions.EmailMessage(to, "UniPlan test email",
                "This is a test email from UniPlan. Email delivery works.",
                "<p>This is a test email from <b>UniPlan</b>. Email delivery works.</p>"), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not AppException)
        {
            logger.LogWarning("Test email failed: {Type}: {Message}", ex.GetType().Name, ex.Message);
            throw new BusinessRuleException("EMAIL_FAILED", $"Email could not be sent: {ex.Message}");
        }
        return OkData(new MessageResponse($"Test email sent to {to}."));
    });
}
