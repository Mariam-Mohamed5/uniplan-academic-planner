using UniPlan.Application.Abstractions;
using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Validation;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;
using UniPlan.Domain.Rules;

namespace UniPlan.Application.Services.Admin;

public interface IAdminSettingsService
{
    Task<IReadOnlyList<SemesterInfoDto>> GetSemestersAsync(CancellationToken ct = default);
    Task<SemesterInfoDto> CreateSemesterAsync(SemesterUpsertRequest request, CancellationToken ct = default);
    Task<SemesterInfoDto> UpdateSemesterAsync(int id, SemesterUpsertRequest request, CancellationToken ct = default);
    Task<SemesterInfoDto> SetCurrentSemesterAsync(int id, CancellationToken ct = default);
    Task<CreditRulesDto> GetCreditRulesAsync(CancellationToken ct = default);
    Task<CreditRulesDto> UpdateCreditRulesAsync(CreditRulesDto request, CancellationToken ct = default);
    Task<IReadOnlyList<StudyPlanAdminDto>> GetStudyPlansAsync(CancellationToken ct = default);
    Task<StudyPlanAdminDto> UpdateStudyPlanAsync(int id, UpdateStudyPlanRequest request, CancellationToken ct = default);
}

/// <summary>Current semester, registration/drop periods, GPA credit rules and study plan totals (FR-ADM-06, 11–13, 17).</summary>
public sealed class AdminSettingsService(
    ISemesterRepository semesters,
    IAcademicRulesRepository rules,
    IStudyPlanRepository plans,
    IUnitOfWork uow,
    IClock clock) : IAdminSettingsService
{
    public async Task<IReadOnlyList<SemesterInfoDto>> GetSemestersAsync(CancellationToken ct = default) =>
        (await semesters.GetAllAsync(ct))
        .OrderBy(s => s.Year).ThenBy(s => s.RegistrationStart)
        .Select(s => s.ToDto(clock.Today)).ToList();

    public async Task<SemesterInfoDto> CreateSemesterAsync(SemesterUpsertRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new SemesterUpsertValidator(), request);
        var name = request.Name.Trim();
        if (await semesters.NameExistsAsync(name, null, ct))
            throw new ConflictException("DUPLICATE_SEMESTER", $"A semester named {name} already exists.");
        var semester = new Semester { Name = name, IsCurrent = false };
        Apply(semester, request);
        await semesters.AddAsync(semester, ct);
        await uow.SaveChangesAsync(ct);
        return semester.ToDto(clock.Today);
    }

    public async Task<SemesterInfoDto> UpdateSemesterAsync(int id, SemesterUpsertRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new SemesterUpsertValidator(), request);
        var semester = await semesters.GetByIdAsync(id, ct) ?? throw new NotFoundException("Semester not found.");
        var name = request.Name.Trim();
        if (await semesters.NameExistsAsync(name, id, ct))
            throw new ConflictException("DUPLICATE_SEMESTER", $"A semester named {name} already exists.");
        semester.Name = name;
        Apply(semester, request);
        await uow.SaveChangesAsync(ct);
        return semester.ToDto(clock.Today);
    }

    public async Task<SemesterInfoDto> SetCurrentSemesterAsync(int id, CancellationToken ct = default)
    {
        return await uow.ExecuteInTransactionAsync(async token =>
        {
            var all = await semesters.GetAllAsync(token);
            var target = all.FirstOrDefault(s => s.Id == id) ?? throw new NotFoundException("Semester not found.");
            // Two saves: the unique "one current semester" index must never see two current rows.
            foreach (var s in all.Where(s => s.IsCurrent && s.Id != id)) s.IsCurrent = false;
            await uow.SaveChangesAsync(token);
            target.IsCurrent = true;
            await uow.SaveChangesAsync(token);
            return target.ToDto(clock.Today);
        }, ct);
    }

    public async Task<CreditRulesDto> GetCreditRulesAsync(CancellationToken ct = default)
    {
        var list = await rules.GetCreditRulesAsync(ct);
        var settings = await rules.GetSettingsAsync(ct);
        return new CreditRulesDto(
            list.OrderBy(r => r.MinGpa).ThenBy(r => r.MinInclusive ? 0 : 1)
                .Select(r => new CreditRuleDto(r.MinGpa, r.MinInclusive, r.MaxGpa, r.MaxInclusive, r.MaxCreditHours)).ToList(),
            settings.NoGpaMaxCreditHours);
    }

    public async Task<CreditRulesDto> UpdateCreditRulesAsync(CreditRulesDto request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new CreditRulesValidator(), request);
        var newRules = request.Rules.Select(r => new GpaCreditRule
        {
            MinGpa = r.MinGpa, MinInclusive = r.MinInclusive, MaxGpa = r.MaxGpa, MaxInclusive = r.MaxInclusive,
            MaxCreditHours = r.MaxCreditHours
        }).ToList();
        var errors = CreditLimitPolicy.Validate(newRules);
        if (errors.Count > 0) throw new RequestValidationException(new Dictionary<string, string[]> { ["rules"] = errors.ToArray() });

        await uow.ExecuteInTransactionAsync(async token =>
        {
            await rules.ReplaceCreditRulesAsync(newRules, token);
            var settings = await rules.GetSettingsAsync(token);
            settings.NoGpaMaxCreditHours = request.NoGpaMaxCreditHours;
            await uow.SaveChangesAsync(token);
            return true;
        }, ct);
        return await GetCreditRulesAsync(ct);
    }

    public async Task<IReadOnlyList<StudyPlanAdminDto>> GetStudyPlansAsync(CancellationToken ct = default)
    {
        var result = new List<StudyPlanAdminDto>();
        foreach (var p in await plans.GetAllAsync(ct))
            result.Add(await ToDtoAsync(p, ct));
        return result;
    }

    public async Task<StudyPlanAdminDto> UpdateStudyPlanAsync(int id, UpdateStudyPlanRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new UpdateStudyPlanValidator(), request);
        var plan = await plans.GetByIdAsync(id, ct) ?? throw new NotFoundException("Study plan not found.");
        plan.Name = request.Name.Trim();
        plan.ProgramName = request.ProgramName.Trim();
        plan.TotalCreditHours = request.TotalCreditHours;
        await uow.SaveChangesAsync(ct);
        return await ToDtoAsync(plan, ct);
    }

    private async Task<StudyPlanAdminDto> ToDtoAsync(StudyPlan p, CancellationToken ct)
    {
        var courses = await plans.GetActivePlanCoursesAsync(p.Id, ct);
        return new StudyPlanAdminDto(p.Id, p.Name, p.ProgramName, p.TotalCreditHours, p.SemesterCount, courses.Count,
            courses.Sum(c => c.Course.CreditHours));
    }

    private static void Apply(Semester s, SemesterUpsertRequest r)
    {
        s.Season = Enum.Parse<TermSeason>(r.Season, true);
        s.Year = r.Year;
        s.RegistrationStart = r.RegistrationStart;
        s.RegistrationEnd = r.RegistrationEnd;
        s.DropStart = r.DropStart;
        s.DropEnd = r.DropEnd;
    }
}
