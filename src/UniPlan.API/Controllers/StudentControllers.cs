using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniPlan.API.Common;
using UniPlan.Application.Abstractions;
using UniPlan.Application.DTOs;
using UniPlan.Application.Services;

namespace UniPlan.API.Controllers;

/// <summary>The signed-in student's own academic data. A student can only ever see their own record.</summary>
[Route("api/v1/students/me")]
[Tags("Student – Profile")]
[Authorize(Roles = Roles.Student)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
public sealed class StudentsController(IStudentAcademicService academic) : ApiControllerBase
{
    /// <summary>Profile: basic data, program, GPA, passed and outstanding courses, current registrations (FR-PRO-01..06).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<StudentProfileDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> Profile(CancellationToken ct) => Run(async () => OkData(await academic.GetProfileAsync(UserId, ct)));

    /// <summary>Dashboard summary (FR-PRO-07).</summary>
    [HttpGet("dashboard")]
    [ProducesResponseType(typeof(ApiResponse<DashboardDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> Dashboard(CancellationToken ct) => Run(async () => OkData(await academic.GetDashboardAsync(UserId, ct)));

    /// <summary>Study plan grouped by semester, with each course's status and lock reasons (SRS 3.3).</summary>
    [HttpGet("study-plan")]
    [ProducesResponseType(typeof(ApiResponse<StudyPlanDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> StudyPlan(CancellationToken ct) => Run(async () => OkData(await academic.GetStudyPlanAsync(UserId, ct)));

    /// <summary>Earned and remaining credit hours, completion percentage, completed and outstanding courses (SRS 3.9).</summary>
    [HttpGet("progress")]
    [ProducesResponseType(typeof(ApiResponse<ProgressDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> Progress(CancellationToken ct) => Run(async () => OkData(await academic.GetProgressAsync(UserId, ct)));
}

/// <summary>Course catalog of the current semester (SRS 3.4).</summary>
[Route("api/v1/courses")]
[Tags("Student – Courses")]
[Authorize(Roles = Roles.Student)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
public sealed class CoursesController(ICourseCatalogService catalog) : ApiControllerBase
{
    /// <summary>Offered courses with sections, lecture times, remaining seats, prerequisites and the student's status.</summary>
    /// <param name="search">Part of a course code or title.</param>
    /// <param name="semester">Plan semester (1–8); 0 or empty for all.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<CatalogCourseDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> List([FromQuery] string? search, [FromQuery] int? semester, CancellationToken ct) => Run(async () =>
        OkData(await catalog.GetOfferedCoursesAsync(UserId, search, semester, ct)));

    /// <summary>One course of the student's plan with its sections and status.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<CatalogCourseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(int id, CancellationToken ct) => Run(async () => OkData(await catalog.GetCourseAsync(UserId, id, ct)));
}

/// <summary>Course registration and dropping (SRS 3.5, 3.7). All rules are enforced here, never only in the browser.</summary>
[Route("api/v1/registrations")]
[Tags("Student – Registrations")]
[Authorize(Roles = Roles.Student)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
public sealed class RegistrationsController(IRegistrationService registrations) : ApiControllerBase
{
    /// <summary>Active registrations in the current semester.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RegisteredCourseDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> Current(CancellationToken ct) => Run(async () => OkData(await registrations.GetCurrentAsync(UserId, ct)));

    /// <summary>Registration history: course, section, semester, date, status and drop date (FR-REG-09).</summary>
    [HttpGet("history")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RegistrationHistoryDto>>), StatusCodes.Status200OK)]
    public Task<IActionResult> History(CancellationToken ct) => Run(async () => OkData(await registrations.GetHistoryAsync(UserId, ct)));

    /// <summary>Checks every registration condition without registering (used before the confirmation dialog).</summary>
    [HttpPost("check")]
    [ProducesResponseType(typeof(ApiResponse<RegistrationCheckDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Check(RegisterCourseRequest request, CancellationToken ct) => Run(async () =>
        OkData(await registrations.CheckAsync(UserId, request.SectionId, ct)));

    /// <summary>Registers in one section (one course per operation).</summary>
    /// <response code="201">Registered.</response>
    /// <response code="422">
    /// REGISTRATION_REJECTED. <c>error.message</c> is the first reason; <c>error.details.failures</c> lists every failed
    /// condition (NOT_OFFERED, REGISTRATION_CLOSED, PREREQUISITES_NOT_MET, ALREADY_REGISTERED, SECTION_FULL_OR_CLOSED,
    /// CREDIT_LIMIT_EXCEEDED, TIME_CONFLICT, ...).
    /// </response>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<RegisteredCourseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Register(RegisterCourseRequest request, CancellationToken ct) => Run(async () =>
    {
        var result = await registrations.RegisterAsync(UserId, request, ct);
        return CreatedData(result, $"Registered for {result.Code}.");
    });

    /// <summary>Drops a course during the drop period. The record is kept with status Dropped.</summary>
    /// <response code="422">DROP_CLOSED, NOT_ACTIVE or NOT_CURRENT_SEMESTER.</response>
    [HttpPost("{id:int}/drop")]
    [ProducesResponseType(typeof(ApiResponse<RegistrationHistoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Drop(int id, CancellationToken ct) => Run(async () =>
    {
        var result = await registrations.DropAsync(UserId, id, ct);
        return OkData(result, $"Dropped {result.Code}.");
    });
}

/// <summary>Weekly schedule (SRS 3.8).</summary>
[Route("api/v1/schedule")]
[Tags("Student – Schedule")]
[Authorize(Roles = Roles.Student)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
public sealed class ScheduleController(IScheduleService schedule) : ApiControllerBase
{
    /// <summary>Lecture meetings of the student's active registrations: course, day, start, end and room.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<WeeklyScheduleDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> Weekly(CancellationToken ct) => Run(async () => OkData(await schedule.GetWeeklyScheduleAsync(UserId, ct)));
}
