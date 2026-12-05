using Microsoft.EntityFrameworkCore;
using UniPlan.Application.Abstractions;
using UniPlan.Application.Common;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;

namespace UniPlan.Infrastructure.Persistence.Repositories;

// All queries are LINQ-to-Entities (parameterized SQL); no string-built SQL anywhere (SQL injection protection).

internal sealed class StudentRepository(UniPlanDbContext db) : IStudentRepository
{
    private IQueryable<StudentProfile> WithRecords() =>
        db.StudentProfiles.Include(s => s.CourseRecords).ThenInclude(r => r.Course);

    public Task<StudentProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        WithRecords().FirstOrDefaultAsync(s => s.UserId == userId, ct);

    public Task<StudentProfile?> GetByIdAsync(int id, CancellationToken ct = default) =>
        WithRecords().FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<bool> StudentNumberExistsAsync(string studentNumber, CancellationToken ct = default) =>
        db.StudentProfiles.AnyAsync(s => s.StudentNumber == studentNumber, ct);

    public async Task<PagedResult<StudentSummaryRow>> SearchAsync(string? query, int? currentSemesterId, PageRequest page, CancellationToken ct = default)
    {
        var q = db.StudentProfiles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
            q = q.Where(s => s.FullName.Contains(query) || s.Email.Contains(query) || s.StudentNumber.Contains(query));

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(s => s.FullName).ThenBy(s => s.Id)
            .Skip(page.Skip).Take(page.SafePageSize)
            .Select(s => new StudentSummaryRow(
                s.Id, s.StudentNumber, s.FullName, s.Email, s.CurrentSemesterNumber, s.Gpa,
                s.CourseRecords.Where(r => r.Result == CourseRecordResult.Passed).Sum(r => r.Course.CreditHours),
                s.Registrations.Count(r => r.Status == RegistrationStatus.Active && r.SemesterId == currentSemesterId)))
            .ToListAsync(ct);
        return new PagedResult<StudentSummaryRow>(items, page.SafePage, page.SafePageSize, total);
    }

    public async Task AddAsync(StudentProfile student, CancellationToken ct = default) =>
        await db.StudentProfiles.AddAsync(student, ct);

    public Task LockForUpdateAsync(int studentId, CancellationToken ct = default) =>
        db.StudentProfiles.Where(s => s.Id == studentId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.OperationSequence, s => s.OperationSequence + 1), ct);

    public void RemoveCourseRecord(StudentCourseRecord record) => db.StudentCourseRecords.Remove(record);
}

internal sealed class CourseRepository(UniPlanDbContext db) : ICourseRepository
{
    private IQueryable<Course> WithDetails() => db.Courses
        .Include(c => c.Prerequisites).ThenInclude(p => p.PrerequisiteCourse)
        .Include(c => c.StudyPlanCourses)
        .AsSplitQuery();

    public Task<List<Course>> GetAllWithDetailsAsync(CancellationToken ct = default) =>
        WithDetails().AsNoTrackingWithIdentityResolution().ToListAsync(ct);

    public Task<Course?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default) =>
        WithDetails().FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<bool> CodeExistsAsync(string code, int? excludeId, CancellationToken ct = default) =>
        db.Courses.AnyAsync(c => c.Code == code && (excludeId == null || c.Id != excludeId), ct);

    public Task<List<Course>> GetByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct = default) =>
        db.Courses.Where(c => codes.Contains(c.Code)).ToListAsync(ct);

    public async Task AddAsync(Course course, CancellationToken ct = default) => await db.Courses.AddAsync(course, ct);

    public void RemovePrerequisite(CoursePrerequisite prerequisite) => db.CoursePrerequisites.Remove(prerequisite);
}

internal sealed class StudyPlanRepository(UniPlanDbContext db) : IStudyPlanRepository
{
    public Task<StudyPlan?> GetDefaultAsync(CancellationToken ct = default) =>
        db.StudyPlans.Where(p => p.IsActive).OrderBy(p => p.Id).FirstOrDefaultAsync(ct);

    public Task<StudyPlan?> GetByIdAsync(int id, CancellationToken ct = default) =>
        db.StudyPlans.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<List<StudyPlan>> GetAllAsync(CancellationToken ct = default) =>
        db.StudyPlans.OrderBy(p => p.Id).ToListAsync(ct);

    public Task<List<StudyPlanCourse>> GetActivePlanCoursesAsync(int studyPlanId, CancellationToken ct = default) =>
        db.StudyPlanCourses
            .Where(p => p.StudyPlanId == studyPlanId && p.IsActive)
            .Include(p => p.Course).ThenInclude(c => c.Prerequisites).ThenInclude(x => x.PrerequisiteCourse)
            .AsSplitQuery()
            .AsNoTrackingWithIdentityResolution()
            .ToListAsync(ct);

    public Task<StudyPlanCourse?> GetPlanCourseAsync(int studyPlanId, int courseId, CancellationToken ct = default) =>
        db.StudyPlanCourses.FirstOrDefaultAsync(p => p.StudyPlanId == studyPlanId && p.CourseId == courseId, ct);

    public async Task AddPlanCourseAsync(StudyPlanCourse planCourse, CancellationToken ct = default) =>
        await db.StudyPlanCourses.AddAsync(planCourse, ct);
}

internal sealed class SemesterRepository(UniPlanDbContext db) : ISemesterRepository
{
    public Task<Semester?> GetCurrentAsync(CancellationToken ct = default) =>
        db.Semesters.FirstOrDefaultAsync(s => s.IsCurrent, ct);

    public Task<Semester?> GetByIdAsync(int id, CancellationToken ct = default) =>
        db.Semesters.FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<List<Semester>> GetAllAsync(CancellationToken ct = default) =>
        db.Semesters.OrderBy(s => s.Year).ThenBy(s => s.RegistrationStart).ToListAsync(ct);

    public Task<bool> NameExistsAsync(string name, int? excludeId, CancellationToken ct = default) =>
        db.Semesters.AnyAsync(s => s.Name == name && (excludeId == null || s.Id != excludeId), ct);

    public async Task AddAsync(Semester semester, CancellationToken ct = default) => await db.Semesters.AddAsync(semester, ct);
}

internal sealed class SectionRepository(UniPlanDbContext db) : ISectionRepository
{
    public Task<List<Section>> GetBySemesterAsync(int semesterId, int? courseId = null, CancellationToken ct = default) =>
        db.Sections
            .Where(s => s.SemesterId == semesterId && (courseId == null || s.CourseId == courseId))
            .Include(s => s.Course)
            .Include(s => s.Semester)
            .Include(s => s.Meetings)
            .AsSplitQuery()
            .AsNoTrackingWithIdentityResolution()
            .ToListAsync(ct);

    public Task<Section?> GetByIdAsync(int id, CancellationToken ct = default) =>
        db.Sections.Include(s => s.Course).Include(s => s.Semester).Include(s => s.Meetings)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<bool> NameExistsAsync(int courseId, int semesterId, string name, int? excludeId, CancellationToken ct = default) =>
        db.Sections.AnyAsync(s => s.CourseId == courseId && s.SemesterId == semesterId && s.Name == name
                                  && (excludeId == null || s.Id != excludeId), ct);

    public Task<bool> HasAnyRegistrationAsync(int sectionId, CancellationToken ct = default) =>
        db.Registrations.AnyAsync(r => r.SectionId == sectionId, ct);

    public async Task AddAsync(Section section, CancellationToken ct = default) => await db.Sections.AddAsync(section, ct);

    public void Remove(Section section) => db.Sections.Remove(section);

    public void RemoveMeeting(LectureSchedule meeting) => db.LectureSchedules.Remove(meeting);

    /// <summary>
    /// Single UPDATE ... WHERE EnrolledCount &lt; Capacity. SQL Server evaluates the condition under an
    /// update lock on the row, so two requests can never both take the last seat.
    /// </summary>
    public async Task<bool> TryReserveSeatAsync(int sectionId, CancellationToken ct = default) =>
        await db.Sections
            .Where(s => s.Id == sectionId && s.IsOpen && s.EnrolledCount < s.Capacity)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.EnrolledCount, s => s.EnrolledCount + 1), ct) == 1;

    public Task ReleaseSeatAsync(int sectionId, CancellationToken ct = default) =>
        db.Sections
            .Where(s => s.Id == sectionId && s.EnrolledCount > 0)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.EnrolledCount, s => s.EnrolledCount - 1), ct);

    public async Task<bool> TrySetCapacityAsync(int sectionId, int capacity, CancellationToken ct = default) =>
        await db.Sections
            .Where(s => s.Id == sectionId && s.EnrolledCount <= capacity)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Capacity, capacity), ct) == 1;
}

internal sealed class RegistrationRepository(UniPlanDbContext db) : IRegistrationRepository
{
    private IQueryable<Registration> ActiveWithSchedule() => db.Registrations
        .Where(r => r.Status == RegistrationStatus.Active)
        .Include(r => r.Course).ThenInclude(c => c.Prerequisites).ThenInclude(p => p.PrerequisiteCourse)
        .Include(r => r.Section).ThenInclude(s => s.Meetings)
        .AsSplitQuery();

    public Task<List<Registration>> GetActiveForStudentAsync(int studentId, int semesterId, CancellationToken ct = default) =>
        ActiveWithSchedule().Where(r => r.StudentProfileId == studentId && r.SemesterId == semesterId).ToListAsync(ct);

    public Task<List<Registration>> GetActiveForStudentsAsync(IReadOnlyCollection<int> studentIds, int semesterId, CancellationToken ct = default) =>
        ActiveWithSchedule().Where(r => studentIds.Contains(r.StudentProfileId) && r.SemesterId == semesterId).ToListAsync(ct);

    public Task<List<Registration>> GetHistoryForStudentAsync(int studentId, CancellationToken ct = default) =>
        db.Registrations.AsNoTracking().Include(r => r.Semester)
            .Where(r => r.StudentProfileId == studentId)
            .OrderByDescending(r => r.RegisteredAtUtc)
            .ToListAsync(ct);

    public Task<Registration?> GetByIdAsync(int id, CancellationToken ct = default) =>
        db.Registrations.Include(r => r.Section).FirstOrDefaultAsync(r => r.Id == id, ct);

    public Task<List<Registration>> GetActiveForCourseAsync(int courseId, int semesterId, CancellationToken ct = default) =>
        db.Registrations.Include(r => r.StudentProfile)
            .Where(r => r.CourseId == courseId && r.SemesterId == semesterId && r.Status == RegistrationStatus.Active)
            .ToListAsync(ct);

    public Task<List<Registration>> GetActiveForSectionAsync(int sectionId, CancellationToken ct = default) =>
        db.Registrations.AsNoTracking().Include(r => r.StudentProfile)
            .Where(r => r.SectionId == sectionId && r.Status == RegistrationStatus.Active)
            .ToListAsync(ct);

    public Task<bool> AnyActiveForCourseAsync(int courseId, CancellationToken ct = default) =>
        db.Registrations.AnyAsync(r => r.CourseId == courseId && r.Status == RegistrationStatus.Active, ct);

    public async Task<PagedResult<Registration>> SearchAsync(RegistrationSearch search, CancellationToken ct = default)
    {
        var q = db.Registrations.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search.StudentQuery))
        {
            var term = search.StudentQuery;
            q = q.Where(r => r.StudentProfile.FullName.Contains(term) || r.StudentProfile.Email.Contains(term)
                             || r.StudentProfile.StudentNumber.Contains(term) || r.CourseCodeSnapshot.Contains(term));
        }
        if (search.SemesterId is { } sem) q = q.Where(r => r.SemesterId == sem);
        if (search.SectionId is { } sec) q = q.Where(r => r.SectionId == sec);
        if (search.StudentId is { } stu) q = q.Where(r => r.StudentProfileId == stu);

        var total = await q.CountAsync(ct);
        var items = await q.Include(r => r.StudentProfile).Include(r => r.Semester)
            .OrderByDescending(r => r.RegisteredAtUtc).ThenByDescending(r => r.Id)
            .Skip(search.Page.Skip).Take(search.Page.SafePageSize)
            .ToListAsync(ct);
        return new PagedResult<Registration>(items, search.Page.SafePage, search.Page.SafePageSize, total);
    }

    public async Task AddAsync(Registration registration, CancellationToken ct = default) =>
        await db.Registrations.AddAsync(registration, ct);
}

internal sealed class AcademicRulesRepository(UniPlanDbContext db) : IAcademicRulesRepository
{
    public Task<List<GpaCreditRule>> GetCreditRulesAsync(CancellationToken ct = default) =>
        db.GpaCreditRules.AsNoTracking().OrderBy(r => r.MinGpa).ToListAsync(ct);

    public async Task<AcademicSettings> GetSettingsAsync(CancellationToken ct = default) =>
        await db.AcademicSettings.FirstOrDefaultAsync(s => s.Id == AcademicSettings.SingletonId, ct)
        ?? throw new InvalidOperationException("AcademicSettings row is missing. Run the database seeder.");

    public async Task ReplaceCreditRulesAsync(IReadOnlyCollection<GpaCreditRule> rules, CancellationToken ct = default)
    {
        await db.GpaCreditRules.ExecuteDeleteAsync(ct);
        await db.GpaCreditRules.AddRangeAsync(rules, ct);
    }
}

internal sealed class PasswordResetOtpRepository(UniPlanDbContext db) : IPasswordResetOtpRepository
{
    public Task<PasswordResetOtp?> GetLatestAsync(Guid userId, CancellationToken ct = default) =>
        db.PasswordResetOtps.Where(o => o.UserId == userId)
            .OrderByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id)
            .FirstOrDefaultAsync(ct);

    public Task<int> CountCreatedSinceAsync(Guid userId, DateTime sinceUtc, CancellationToken ct = default) =>
        db.PasswordResetOtps.CountAsync(o => o.UserId == userId && o.CreatedAtUtc >= sinceUtc, ct);

    public Task<List<PasswordResetOtp>> GetOpenAsync(Guid userId, CancellationToken ct = default) =>
        db.PasswordResetOtps.Where(o => o.UserId == userId && o.ConsumedAtUtc == null && o.InvalidatedAtUtc == null).ToListAsync(ct);

    public async Task<int> RegisterFailedAttemptAsync(int otpId, CancellationToken ct = default)
    {
        await db.PasswordResetOtps.Where(o => o.Id == otpId)
            .ExecuteUpdateAsync(u => u.SetProperty(o => o.FailedAttempts, o => o.FailedAttempts + 1), ct);
        return await db.PasswordResetOtps.Where(o => o.Id == otpId).Select(o => o.FailedAttempts).FirstAsync(ct);
    }

    public async Task AddAsync(PasswordResetOtp otp, CancellationToken ct = default) => await db.PasswordResetOtps.AddAsync(otp, ct);
}
