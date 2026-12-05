using UniPlan.Application.Abstractions;
using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;

namespace UniPlan.Application.Services;

public interface IRegistrationService
{
    /// <summary>Dry run of every registration condition, used by the confirmation dialog (FR-REG-02).</summary>
    Task<RegistrationCheckDto> CheckAsync(Guid userId, int sectionId, CancellationToken ct = default);

    Task<RegisteredCourseDto> RegisterAsync(Guid userId, RegisterCourseRequest request, CancellationToken ct = default);
    Task<RegistrationHistoryDto> DropAsync(Guid userId, int registrationId, CancellationToken ct = default);
    Task<IReadOnlyList<RegisteredCourseDto>> GetCurrentAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<RegistrationHistoryDto>> GetHistoryAsync(Guid userId, CancellationToken ct = default);
}

/// <summary>
/// Registration and dropping (SRS 3.5, 3.7). Every write runs in one transaction that first locks the
/// student row (same-student requests run one at a time) and then takes the seat with an atomic
/// conditional update (different students can never overbook a section). BR-10, BR-11, NFR-03.
/// </summary>
public sealed class RegistrationService(
    SnapshotLoader loader,
    IStudentRepository students,
    ISectionRepository sections,
    IRegistrationRepository registrations,
    IUnitOfWork uow,
    IClock clock) : IRegistrationService
{
    public async Task<RegistrationCheckDto> CheckAsync(Guid userId, int sectionId, CancellationToken ct = default)
    {
        var s = await loader.LoadAsync(userId, ct);
        var section = await FindSectionAsync(s, sectionId, ct);
        var failures = new AcademicEvaluator(s).CheckRegistration(section);
        return ToCheckDto(s, section, failures);
    }

    public async Task<RegisteredCourseDto> RegisterAsync(Guid userId, RegisterCourseRequest request, CancellationToken ct = default)
    {
        if (request is null || request.SectionId <= 0)
            throw new RequestValidationException("sectionId", "Choose a section first.");

        return await uow.ExecuteInTransactionAsync(async token =>
        {
            var student = await loader.GetStudentAsync(userId, token);
            await students.LockForUpdateAsync(student.Id, token);

            // Load after the lock so the checks see the latest committed registrations.
            var s = await loader.LoadAsync(student, token);
            var section = await FindSectionAsync(s, request.SectionId, token);
            var failures = new AcademicEvaluator(s).CheckRegistration(section);
            if (failures.Count > 0) throw Rejected(failures);

            if (!await sections.TryReserveSeatAsync(section.Id, token))
                throw Rejected(new[] { new ReasonDto(ReasonCodes.SectionFull, $"Section {section.Name} of {section.Course.Code} is full or closed.") });

            var now = clock.UtcNow;
            var registration = new Registration
            {
                StudentProfileId = student.Id,
                SectionId = section.Id,
                CourseId = section.CourseId,
                SemesterId = section.SemesterId,
                Status = RegistrationStatus.Active,
                CourseCodeSnapshot = section.Course.Code,
                CourseTitleSnapshot = section.Course.Title,
                SectionNameSnapshot = section.Name,
                CreditHoursSnapshot = section.Course.CreditHours,
                RegisteredAtUtc = now
            };
            registration.Events.Add(new RegistrationEvent { Action = RegistrationAction.Registered, OccurredAtUtc = now, PerformedByUserId = userId });
            await registrations.AddAsync(registration, token);
            await uow.SaveChangesAsync(token);

            return registration.ToRegisteredDto(section);
        }, ct);
    }

    public async Task<RegistrationHistoryDto> DropAsync(Guid userId, int registrationId, CancellationToken ct = default)
    {
        return await uow.ExecuteInTransactionAsync(async token =>
        {
            var student = await loader.GetStudentAsync(userId, token);
            await students.LockForUpdateAsync(student.Id, token);

            var registration = await registrations.GetByIdAsync(registrationId, token);
            // Another student's registration is reported as not found (BR-08, FR-AUTH-06).
            if (registration is null || registration.StudentProfileId != student.Id)
                throw new NotFoundException("Registration not found.");
            if (registration.Status != RegistrationStatus.Active)
                throw new BusinessRuleException("NOT_ACTIVE", $"{registration.CourseCodeSnapshot} is not an active registration.");

            var s = await loader.LoadAsync(student, token);
            if (s.CurrentSemester is null || registration.SemesterId != s.CurrentSemester.Id)
                throw new BusinessRuleException("NOT_CURRENT_SEMESTER", "Only registrations of the current semester can be dropped.");
            if (!s.IsDropOpen)
                throw new BusinessRuleException("DROP_CLOSED", "The drop period is not open.");

            registration.Drop(clock.UtcNow, userId);
            await sections.ReleaseSeatAsync(registration.SectionId, token);
            await uow.SaveChangesAsync(token);

            return registration.ToHistoryDto(s.CurrentSemester.Name);
        }, ct);
    }

    public async Task<IReadOnlyList<RegisteredCourseDto>> GetCurrentAsync(Guid userId, CancellationToken ct = default)
    {
        var s = await loader.LoadAsync(userId, ct);
        return s.ActiveRegistrations.OrderBy(r => r.CourseCodeSnapshot, StringComparer.Ordinal).Select(r => r.ToRegisteredDto()).ToList();
    }

    public async Task<IReadOnlyList<RegistrationHistoryDto>> GetHistoryAsync(Guid userId, CancellationToken ct = default)
    {
        var student = await loader.GetStudentAsync(userId, ct);
        var history = await registrations.GetHistoryForStudentAsync(student.Id, ct);
        return history.OrderByDescending(r => r.RegisteredAtUtc).ThenByDescending(r => r.Id).Select(r => r.ToHistoryDto()).ToList();
    }

    private async Task<Section> FindSectionAsync(StudentAcademicSnapshot s, int sectionId, CancellationToken ct) =>
        s.CurrentSections.FirstOrDefault(x => x.Id == sectionId)
        ?? await sections.GetByIdAsync(sectionId, ct)
        ?? throw new NotFoundException("Section not found.");

    private static BusinessRuleException Rejected(IReadOnlyList<ReasonDto> failures) =>
        new("REGISTRATION_REJECTED", failures[0].Message, new { failures });

    private static RegistrationCheckDto ToCheckDto(StudentAcademicSnapshot s, Section section, IReadOnlyList<ReasonDto> failures) =>
        new(failures.Count == 0, failures, section.CourseId, section.Course.Code, section.Course.Title, section.Course.CreditHours,
            section.ToDto(), s.RegisteredCreditHours, s.RegisteredCreditHours + section.Course.CreditHours, s.MaxCreditHours);
}
