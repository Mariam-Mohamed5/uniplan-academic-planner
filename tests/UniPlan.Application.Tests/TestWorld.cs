using Microsoft.Extensions.Options;
using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.Services;
using UniPlan.Application.Tests.Fakes;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;

namespace UniPlan.Application.Tests;

/// <summary>A small, fully wired academic world for service tests.</summary>
public sealed class TestWorld
{
    public InMemoryDb Db { get; } = new();
    public FakeClock Clock { get; } = new();
    public FakeIdentity Identity { get; } = new();
    public FakeEmailQueue Email { get; } = new();
    public FakeProtector Protector { get; } = new();
    public FakeUnitOfWork Uow { get; }
    public StudyPlan Plan { get; }
    public Semester Fall { get; }
    public Semester Spring { get; }

    public TestWorld()
    {
        Uow = new FakeUnitOfWork(Db);
        Plan = new StudyPlan { Id = 1, Name = "CS Plan", ProgramName = "Computer Science", TotalCreditHours = 134, SemesterCount = 8 };
        Db.Plans.Add(Plan);
        var today = Clock.Today;
        Fall = new Semester
        {
            Id = 1, Name = "Fall 2026", Season = TermSeason.Fall, Year = 2026, IsCurrent = true,
            RegistrationStart = today.AddDays(-7), RegistrationEnd = today.AddDays(30),
            DropStart = today.AddDays(-7), DropEnd = today.AddDays(45)
        };
        Spring = new Semester
        {
            Id = 2, Name = "Spring 2027", Season = TermSeason.Spring, Year = 2027,
            RegistrationStart = today.AddDays(100), RegistrationEnd = today.AddDays(130),
            DropStart = today.AddDays(100), DropEnd = today.AddDays(140)
        };
        Db.Semesters.AddRange(new[] { Fall, Spring });
        Db.Rules.AddRange(SampleRules());
    }

    public static List<GpaCreditRule> SampleRules() => new()
    {
        new() { MinGpa = 0m, MinInclusive = true, MaxGpa = 1.5m, MaxInclusive = false, MaxCreditHours = 12 },
        new() { MinGpa = 1.5m, MinInclusive = true, MaxGpa = 2.0m, MaxInclusive = true, MaxCreditHours = 15 },
        new() { MinGpa = 2.0m, MinInclusive = false, MaxGpa = 3.0m, MaxInclusive = true, MaxCreditHours = 18 },
        new() { MinGpa = 3.0m, MinInclusive = false, MaxGpa = 4.0m, MaxInclusive = true, MaxCreditHours = 21 }
    };

    public Course AddCourse(string code, int credits, int planSemester, params string[] prereqs)
    {
        var c = new Course { Id = Db.NextId(), Code = code, Title = code + " title", CreditHours = credits, IsActive = true };
        foreach (var p in prereqs)
        {
            var pre = Db.Courses.Single(x => x.Code == p);
            c.Prerequisites.Add(new CoursePrerequisite { Course = c, CourseId = c.Id, PrerequisiteCourse = pre, PrerequisiteCourseId = pre.Id });
        }
        c.StudyPlanCourses.Add(new StudyPlanCourse { StudyPlanId = Plan.Id, StudyPlan = Plan, Course = c, CourseId = c.Id, SemesterNumber = planSemester });
        Db.Courses.Add(c);
        return c;
    }

    public Section AddSection(Course c, string name, int capacity, DayOfWeek day, int startHour, int endHour, Semester? semester = null)
    {
        var sem = semester ?? Fall;
        var s = new Section
        {
            Id = Db.NextId(), Course = c, CourseId = c.Id, Semester = sem, SemesterId = sem.Id, Name = name,
            Capacity = capacity, Instructor = "Dr. Test", Room = "A-101", IsOpen = true
        };
        s.Meetings.Add(new LectureSchedule { Day = day, StartTime = new TimeOnly(startHour, 0), EndTime = new TimeOnly(endHour, 0), Section = s });
        Db.Sections.Add(s);
        return s;
    }

    public StudentProfile AddStudent(string email, int semester, decimal? gpa, params string[] passed)
    {
        var user = Identity.CreateUserAsync(email, "Passw0rd!", email, "Student").Result.UserId!.Value;
        var s = new StudentProfile
        {
            Id = Db.NextId(), UserId = user, FullName = email, Email = email, StudentNumber = "S" + Db.NextId(),
            StudyPlanId = Plan.Id, StudyPlan = Plan, CurrentSemesterNumber = semester, Gpa = gpa
        };
        foreach (var code in passed)
        {
            var c = Db.Courses.Single(x => x.Code == code);
            s.CourseRecords.Add(new StudentCourseRecord { Course = c, CourseId = c.Id, Result = CourseRecordResult.Passed });
        }
        Db.Students.Add(s);
        return s;
    }

    public SnapshotLoader Loader() => new(new FakeStudents(Db), new FakePlans(Db), new FakeSemesters(Db),
        new FakeSections(Db), new FakeRegistrations(Db), new FakeRules(Db), Clock);

    public RegistrationService Registrations() => new(Loader(), new FakeStudents(Db), new FakeSections(Db),
        new FakeRegistrations(Db), Uow, Clock);

    public PasswordResetService PasswordReset(PasswordResetOptions? options = null) => new(Identity, new FakeOtps(Db), Protector,
        Email, Uow, Clock, Options.Create(options ?? new PasswordResetOptions()));

    public StudentAcademicService Academic() => new(Loader());
}
