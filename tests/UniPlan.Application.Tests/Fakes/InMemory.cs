using System.Security.Cryptography;
using System.Text;
using UniPlan.Application.Abstractions;
using UniPlan.Application.Common;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;

namespace UniPlan.Application.Tests.Fakes;

/// <summary>In-memory stand-in for the database. Seat changes are atomic, like the SQL implementation.</summary>
public sealed class InMemoryDb
{
    public readonly object Gate = new();
    public List<Course> Courses { get; } = new();
    public List<StudyPlan> Plans { get; } = new();
    public List<Semester> Semesters { get; } = new();
    public List<Section> Sections { get; } = new();
    public List<StudentProfile> Students { get; } = new();
    public List<Registration> Registrations { get; } = new();
    public List<GpaCreditRule> Rules { get; } = new();
    public AcademicSettings Settings { get; } = new() { NoGpaMaxCreditHours = 18 };
    public List<PasswordResetOtp> Otps { get; } = new();
    private int _ids = 1000;
    public int NextId() => Interlocked.Increment(ref _ids);
}

public sealed class FakeClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 10, 1, 9, 0, 0, DateTimeKind.Utc);
    public DateOnly Today => DateOnly.FromDateTime(UtcNow);
}

public sealed class FakeUnitOfWork(InMemoryDb db) : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        lock (db.Gate)
        {
            Saves++;
            foreach (var r in db.Registrations.Where(r => r.Id == 0)) r.Id = db.NextId();
            foreach (var o in db.Otps.Where(o => o.Id == 0)) o.Id = db.NextId();
        }
        return Task.CompletedTask;
    }

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default) => work(ct);
}

public sealed class FakeStudents(InMemoryDb db) : IStudentRepository
{
    public Task<StudentProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        Task.FromResult(db.Students.FirstOrDefault(s => s.UserId == userId));
    public Task<StudentProfile?> GetByIdAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(db.Students.FirstOrDefault(s => s.Id == id));
    public Task<bool> StudentNumberExistsAsync(string n, CancellationToken ct = default) =>
        Task.FromResult(db.Students.Any(s => s.StudentNumber == n));
    public Task<PagedResult<StudentSummaryRow>> SearchAsync(string? q, int? sem, PageRequest p, CancellationToken ct = default) =>
        throw new NotSupportedException();
    public Task AddAsync(StudentProfile s, CancellationToken ct = default) { s.Id = db.NextId(); db.Students.Add(s); return Task.CompletedTask; }
    public Task LockForUpdateAsync(int id, CancellationToken ct = default) => Task.CompletedTask;
    public void RemoveCourseRecord(StudentCourseRecord r) { }
}

public sealed class FakeCourses(InMemoryDb db) : ICourseRepository
{
    public Task<List<Course>> GetAllWithDetailsAsync(CancellationToken ct = default) => Task.FromResult(db.Courses.ToList());
    public Task<Course?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default) => Task.FromResult(db.Courses.FirstOrDefault(c => c.Id == id));
    public Task<bool> CodeExistsAsync(string code, int? ex, CancellationToken ct = default) =>
        Task.FromResult(db.Courses.Any(c => c.Code == code && c.Id != ex));
    public Task<List<Course>> GetByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct = default) =>
        Task.FromResult(db.Courses.Where(c => codes.Contains(c.Code)).ToList());
    public Task AddAsync(Course c, CancellationToken ct = default) { c.Id = db.NextId(); db.Courses.Add(c); return Task.CompletedTask; }
    public void RemovePrerequisite(CoursePrerequisite p) { }
}

public sealed class FakePlans(InMemoryDb db) : IStudyPlanRepository
{
    public Task<StudyPlan?> GetDefaultAsync(CancellationToken ct = default) => Task.FromResult(db.Plans.FirstOrDefault());
    public Task<StudyPlan?> GetByIdAsync(int id, CancellationToken ct = default) => Task.FromResult(db.Plans.FirstOrDefault(p => p.Id == id));
    public Task<List<StudyPlan>> GetAllAsync(CancellationToken ct = default) => Task.FromResult(db.Plans.ToList());
    public Task<List<StudyPlanCourse>> GetActivePlanCoursesAsync(int planId, CancellationToken ct = default) =>
        Task.FromResult(db.Courses.SelectMany(c => c.StudyPlanCourses).Where(p => p.StudyPlanId == planId && p.IsActive).ToList());
    public Task<StudyPlanCourse?> GetPlanCourseAsync(int planId, int courseId, CancellationToken ct = default) =>
        Task.FromResult(db.Courses.SelectMany(c => c.StudyPlanCourses).FirstOrDefault(p => p.StudyPlanId == planId && p.CourseId == courseId));
    public Task AddPlanCourseAsync(StudyPlanCourse pc, CancellationToken ct = default)
    {
        var c = db.Courses.First(x => x.Id == pc.CourseId);
        pc.Course = c;
        c.StudyPlanCourses.Add(pc);
        return Task.CompletedTask;
    }
}

public sealed class FakeSemesters(InMemoryDb db) : ISemesterRepository
{
    public Task<Semester?> GetCurrentAsync(CancellationToken ct = default) => Task.FromResult(db.Semesters.FirstOrDefault(s => s.IsCurrent));
    public Task<Semester?> GetByIdAsync(int id, CancellationToken ct = default) => Task.FromResult(db.Semesters.FirstOrDefault(s => s.Id == id));
    public Task<List<Semester>> GetAllAsync(CancellationToken ct = default) => Task.FromResult(db.Semesters.ToList());
    public Task<bool> NameExistsAsync(string name, int? ex, CancellationToken ct = default) => Task.FromResult(db.Semesters.Any(s => s.Name == name && s.Id != ex));
    public Task AddAsync(Semester s, CancellationToken ct = default) { s.Id = db.NextId(); db.Semesters.Add(s); return Task.CompletedTask; }
}

public sealed class FakeSections(InMemoryDb db) : ISectionRepository
{
    public Task<List<Section>> GetBySemesterAsync(int semesterId, int? courseId = null, CancellationToken ct = default)
    {
        lock (db.Gate)
            return Task.FromResult(db.Sections.Where(s => s.SemesterId == semesterId && (courseId == null || s.CourseId == courseId))
                .Select(Copy).ToList());
    }

    public Task<Section?> GetByIdAsync(int id, CancellationToken ct = default) => Task.FromResult(db.Sections.FirstOrDefault(s => s.Id == id));
    public Task<bool> NameExistsAsync(int c, int s, string n, int? ex, CancellationToken ct = default) =>
        Task.FromResult(db.Sections.Any(x => x.CourseId == c && x.SemesterId == s && x.Name == n && x.Id != ex));
    public Task<bool> HasAnyRegistrationAsync(int id, CancellationToken ct = default) => Task.FromResult(db.Registrations.Any(r => r.SectionId == id));
    public Task AddAsync(Section s, CancellationToken ct = default) { s.Id = db.NextId(); db.Sections.Add(s); return Task.CompletedTask; }
    public void Remove(Section s) => db.Sections.Remove(s);
    public void RemoveMeeting(LectureSchedule m) { }

    public Task<bool> TryReserveSeatAsync(int sectionId, CancellationToken ct = default)
    {
        lock (db.Gate)
        {
            var s = db.Sections.First(x => x.Id == sectionId);
            if (!s.IsOpen || s.EnrolledCount >= s.Capacity) return Task.FromResult(false);
            s.EnrolledCount++;
            return Task.FromResult(true);
        }
    }

    public Task ReleaseSeatAsync(int sectionId, CancellationToken ct = default)
    {
        lock (db.Gate)
        {
            var s = db.Sections.First(x => x.Id == sectionId);
            if (s.EnrolledCount > 0) s.EnrolledCount--;
        }
        return Task.CompletedTask;
    }

    public Task<bool> TrySetCapacityAsync(int id, int cap, CancellationToken ct = default)
    {
        lock (db.Gate)
        {
            var s = db.Sections.First(x => x.Id == id);
            if (cap < s.EnrolledCount) return Task.FromResult(false);
            s.Capacity = cap;
            return Task.FromResult(true);
        }
    }

    /// <summary>Snapshot copy, so a stale read is possible just like in a real database.</summary>
    private static Section Copy(Section s) => new()
    {
        Id = s.Id, CourseId = s.CourseId, Course = s.Course, SemesterId = s.SemesterId, Semester = s.Semester,
        Name = s.Name, Capacity = s.Capacity, EnrolledCount = s.EnrolledCount, Instructor = s.Instructor,
        Room = s.Room, IsOpen = s.IsOpen, Meetings = s.Meetings
    };
}

public sealed class FakeRegistrations(InMemoryDb db) : IRegistrationRepository
{
    private List<Registration> All() { lock (db.Gate) return db.Registrations.ToList(); }

    public Task<List<Registration>> GetActiveForStudentAsync(int studentId, int semesterId, CancellationToken ct = default) =>
        Task.FromResult(All().Where(r => r.StudentProfileId == studentId && r.SemesterId == semesterId && r.Status == RegistrationStatus.Active).ToList());
    public Task<List<Registration>> GetActiveForStudentsAsync(IReadOnlyCollection<int> ids, int semesterId, CancellationToken ct = default) =>
        Task.FromResult(All().Where(r => ids.Contains(r.StudentProfileId) && r.SemesterId == semesterId && r.Status == RegistrationStatus.Active).ToList());
    public Task<List<Registration>> GetHistoryForStudentAsync(int studentId, CancellationToken ct = default) =>
        Task.FromResult(All().Where(r => r.StudentProfileId == studentId).ToList());
    public Task<Registration?> GetByIdAsync(int id, CancellationToken ct = default) => Task.FromResult(All().FirstOrDefault(r => r.Id == id));
    public Task<List<Registration>> GetActiveForCourseAsync(int courseId, int semesterId, CancellationToken ct = default) =>
        Task.FromResult(All().Where(r => r.CourseId == courseId && r.SemesterId == semesterId && r.Status == RegistrationStatus.Active).ToList());
    public Task<List<Registration>> GetActiveForSectionAsync(int sectionId, CancellationToken ct = default) =>
        Task.FromResult(All().Where(r => r.SectionId == sectionId && r.Status == RegistrationStatus.Active).ToList());
    public Task<bool> AnyActiveForCourseAsync(int courseId, CancellationToken ct = default) =>
        Task.FromResult(All().Any(r => r.CourseId == courseId && r.Status == RegistrationStatus.Active));
    public Task<PagedResult<Registration>> SearchAsync(RegistrationSearch s, CancellationToken ct = default) => throw new NotSupportedException();

    public Task AddAsync(Registration r, CancellationToken ct = default)
    {
        lock (db.Gate)
        {
            r.Section = db.Sections.First(s => s.Id == r.SectionId);
            r.Course = r.Section.Course;
            r.Semester = r.Section.Semester;
            db.Registrations.Add(r);
        }
        return Task.CompletedTask;
    }
}

public sealed class FakeRules(InMemoryDb db) : IAcademicRulesRepository
{
    public Task<List<GpaCreditRule>> GetCreditRulesAsync(CancellationToken ct = default) => Task.FromResult(db.Rules.ToList());
    public Task<AcademicSettings> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult(db.Settings);
    public Task ReplaceCreditRulesAsync(IReadOnlyCollection<GpaCreditRule> rules, CancellationToken ct = default)
    {
        db.Rules.Clear();
        db.Rules.AddRange(rules);
        return Task.CompletedTask;
    }
}

public sealed class FakeOtps(InMemoryDb db) : IPasswordResetOtpRepository
{
    public Task<PasswordResetOtp?> GetLatestAsync(Guid userId, CancellationToken ct = default) =>
        Task.FromResult(db.Otps.Where(o => o.UserId == userId).OrderByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id).FirstOrDefault());
    public Task<int> CountCreatedSinceAsync(Guid userId, DateTime since, CancellationToken ct = default) =>
        Task.FromResult(db.Otps.Count(o => o.UserId == userId && o.CreatedAtUtc >= since));
    public Task<List<PasswordResetOtp>> GetOpenAsync(Guid userId, CancellationToken ct = default) =>
        Task.FromResult(db.Otps.Where(o => o.UserId == userId && o.ConsumedAtUtc == null && o.InvalidatedAtUtc == null).ToList());
    public Task<int> RegisterFailedAttemptAsync(int id, CancellationToken ct = default)
    {
        var o = db.Otps.First(x => x.Id == id);
        return Task.FromResult(++o.FailedAttempts);
    }
    public Task AddAsync(PasswordResetOtp o, CancellationToken ct = default) { db.Otps.Add(o); return Task.CompletedTask; }
}

public sealed class FakeIdentity : IIdentityService
{
    public readonly List<(AuthUser User, string Password)> Users = new();
    public int Resets { get; private set; }

    public Task<IdentityOperationResult> CreateUserAsync(string email, string password, string fullName, string role, CancellationToken ct = default)
    {
        var u = new AuthUser(Guid.NewGuid(), email, fullName, role);
        Users.Add((u, password));
        return Task.FromResult(IdentityOperationResult.Ok(u.Id));
    }
    public Task<AuthUser?> FindByEmailAsync(string email, CancellationToken ct = default) =>
        Task.FromResult(Users.Select(x => x.User).FirstOrDefault(u => u.Email == email));
    public Task<AuthUser?> FindByIdAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(Users.Select(x => x.User).FirstOrDefault(u => u.Id == id));
    public Task<PasswordCheckResult> CheckPasswordAsync(Guid id, string password, CancellationToken ct = default) =>
        Task.FromResult(Users.Any(x => x.User.Id == id && x.Password == password) ? PasswordCheckResult.Success : PasswordCheckResult.Invalid);
    public Task<IdentityOperationResult> ResetPasswordAsync(Guid id, string pw, CancellationToken ct = default)
    {
        var i = Users.FindIndex(x => x.User.Id == id);
        Users[i] = (Users[i].User, pw);
        Resets++;
        return Task.FromResult(IdentityOperationResult.Ok());
    }
    public Task<string> GetSecurityStampAsync(Guid id, CancellationToken ct = default) => Task.FromResult("stamp");
}

/// <summary>Real hashing logic (SHA-256 with salt) and a predictable code for tests.</summary>
public sealed class FakeProtector : IOneTimeCodeProtector
{
    public string NextCode { get; set; } = "123456";
    public string GenerateCode() => NextCode;
    public string GenerateSalt() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
    public string HashCode(string code, string salt) => Hash(salt + ":" + code);
    public bool VerifyCode(string code, string salt, string expected) => HashCode(code, salt) == expected;
    public string GenerateResetToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    public string HashResetToken(string token) => Hash("reset:" + token);
    public bool VerifyResetToken(string token, string expected) => HashResetToken(token) == expected;
    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}

public sealed class FakeEmailQueue : IEmailQueue
{
    public List<EmailMessage> Sent { get; } = new();
    public bool IsAvailable { get; set; } = true;
    public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Task.FromResult(IsAvailable);
    public ValueTask EnqueueAsync(EmailMessage message, CancellationToken ct = default) { Sent.Add(message); return ValueTask.CompletedTask; }
}
