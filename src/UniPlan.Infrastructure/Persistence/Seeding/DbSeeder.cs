using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UniPlan.Application.Abstractions;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;
using UniPlan.Domain.Rules;
using UniPlan.Infrastructure.Identity;

namespace UniPlan.Infrastructure.Persistence.Seeding;

/// <summary>Seed settings, bound from "Seed". Passwords must come from environment variables or user secrets.</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    public bool ApplyMigrations { get; set; } = true;

    /// <summary>
    /// Development only: when the database was built by migrations this project does not contain
    /// (for example, by an older copy of the project), drop it and build it again from the current
    /// migrations. All data in that database is lost. Keep false in production.
    /// </summary>
    public bool ResetDatabaseIfOutOfSync { get; set; }
    public bool SeedAcademicData { get; set; } = true;

    /// <summary>Creates the three demo students. Keep false in production.</summary>
    public bool SeedDemoStudents { get; set; }

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string AdminName { get; set; } = "Administrator";
    public string? DemoStudentPassword { get; set; }
}

/// <summary>
/// Creates roles, the first Admin account (secure method, FR-AUTH-03), the sample Computer Science
/// study plan (8 semesters, 134 credit hours) with sections, and optional demo students.
/// Every step is idempotent.
/// </summary>
public sealed class DbSeeder(
    UniPlanDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    IClock clock,
    IOptions<SeedOptions> options,
    ILogger<DbSeeder> logger)
{
    // Same sample data as the original frontend: code|title|credits|plan semester|prerequisites
    private const string Raw =
        "H101|English 1|2|1|;H203|Computer Ethics|2|1|;BS111|Mathematics 1|3|1|;H216|Physics|3|1|;CS122|Computer Software Packages|3|1|;" +
        "CS121|Intro to Computer Science|3|1|;H102|English 2|2|2|H101;CS123|Computer Programming|2|2|;BS112|Mathematics 2|3|2|BS111;" +
        "BS113|Discrete Mathematics|3|2|BS112;BS114|Linear Algebra|3|2|BS112;H204|Human Rights|3|2|;H205|Business Administration|2|3|;" +
        "CS124|Object-Oriented Programming|3|3|CS123;CS226|Intro to Database Systems|3|3|;BS115|Statistics & Probability|3|3|BS113;" +
        "H206|Quality Assurance|2|3|;BS217|Logic Design|3|3|;BS218|Operations Research|3|4|H205;CS225|Data Structures & Algorithms|3|4|CS124;" +
        "CS227|Intro to Operating Systems|3|4|;CS228|File Processing|3|4|CS121;CS229|Systems Analysis & Design|3|4|CS226;" +
        "H207|Computer Economics|2|4|;CS331|Assembly Language|3|5|BS217;CS333|Web Programming|3|5|CS225;CS334|Software Engineering|3|5|CS229;" +
        "CS338|Logic Programming|3|5|CS225;CS337|Computer Networks|3|5|CS227;EL1|Elective 1 (CS3**)|3|5|CS225;" +
        "CS332|Computer Architecture|3|6|CS331;CS336|Machine Learning|3|6|BS115;CS339|Computer Graphics|3|6|BS114;" +
        "EL2|Elective 2 (CS3**)|3|6|CS225;CS452|Mobile App Development|3|6|CS333;CS335|Compiler Theory|3|7|CS332;" +
        "CS451|Artificial Intelligence|3|7|CS336;CS453|Digital Image Processing|3|7|CS339;EL3|Elective 3 (CS4**)|3|7|CS334;" +
        "EL4|Elective 4 (CS4**)|3|7|CS334;CS441|Graduation Project 1|3|7|CS334;EL5|Elective 5 (CS4**)|3|8|CS334;" +
        "EL6|Elective 6 (CS4**)|3|8|CS334;EL7|Elective 7 (CS4**)|3|8|CS334;CS454|Distributed Systems|3|8|CS337;" +
        "CS455|Information Security|3|8|CS337;CS462|Graduation Project 2|3|8|CS441";

    private static readonly DayOfWeek[] Days = { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday };
    private static readonly string[] Instructors = { "Dr. Hala Mostafa", "Dr. Omar Fathy", "Dr. Mona Adel", "Dr. Karim Nabil", "Dr. Sara Hassan", "Dr. Tarek Samir" };

    public static async Task RunAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync(ct);
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var o = options.Value;
        if (o.ApplyMigrations)
        {
            if (!db.Database.GetMigrations().Any())
                throw new InvalidOperationException(
                    "No EF Core migrations found. Create one first: dotnet ef migrations add InitialCreate " +
                    "--project src/UniPlan.Infrastructure --startup-project src/UniPlan.API --output-dir Persistence/Migrations");
            if (db.Database.HasPendingModelChanges())
                throw new InvalidOperationException(
                    "The data model has changed since the last migration. Create a new one, then run again: " +
                    "dotnet ef migrations add <Name> --project src/UniPlan.Infrastructure --startup-project src/UniPlan.API --output-dir Persistence/Migrations");
            await EnsureMigrationHistoryMatchesAsync(o, ct);
            await db.Database.MigrateAsync(ct);
        }

        foreach (var role in new[] { Roles.Admin, Roles.Student })
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole<Guid>(role));

        await SeedAdminAsync(o);
        if (o.SeedAcademicData) await SeedAcademicDataAsync(ct);
        if (o.SeedDemoStudents) await SeedDemoStudentsAsync(o, ct);
    }

    /// <summary>
    /// Stops "There is already an object named ..." errors. They happen when the database tables were
    /// created by migrations that are not in this project (an older copy, or EnsureCreated), so
    /// MigrateAsync tries to create every table again.
    /// </summary>
    private async Task EnsureMigrationHistoryMatchesAsync(SeedOptions o, CancellationToken ct)
    {
        if (!await db.Database.CanConnectAsync(ct)) return; // database does not exist yet: MigrateAsync creates it

        var known = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
        var unknown = applied.Where(m => !known.Contains(m)).ToList();

        string? problem = null;
        if (unknown.Count > 0)
            problem = $"The database was built by migrations that are not in this project ({string.Join(", ", unknown)}).";
        else if (applied.Count == 0)
        {
            var existingTables = await db.Database
                .SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE' AND TABLE_NAME IN ('AcademicSettings', 'Courses', 'AspNetUsers')")
                .SingleAsync(ct);
            if (existingTables > 0)
                problem = "The database already has UniPlan tables but no migration history.";
        }
        if (problem is null) return;

        if (!o.ResetDatabaseIfOutOfSync)
            throw new InvalidOperationException(
                problem + " Drop the database and run again: dotnet ef database drop --force " +
                "--project src/UniPlan.Infrastructure --startup-project src/UniPlan.API " +
                "(or set Seed:ResetDatabaseIfOutOfSync to true in Development).");

        logger.LogWarning("{Problem} Development reset is on: dropping the database and building it again from the current migrations.", problem);
        await db.Database.EnsureDeletedAsync(ct);
    }

    private async Task SeedAdminAsync(SeedOptions o)
    {
        if (string.IsNullOrWhiteSpace(o.AdminEmail) || string.IsNullOrWhiteSpace(o.AdminPassword))
        {
            if (!(await users.GetUsersInRoleAsync(Roles.Admin)).Any())
                logger.LogWarning("No Admin account exists. Set Seed__AdminEmail and Seed__AdminPassword to create one.");
            return;
        }
        var email = o.AdminEmail.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(email) is not null) return;

        var admin = new ApplicationUser
        {
            Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true,
            FullName = o.AdminName, CreatedAtUtc = clock.UtcNow
        };
        var result = await users.CreateAsync(admin, o.AdminPassword);
        if (!result.Succeeded)
            throw new InvalidOperationException("Admin seed failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(admin, Roles.Admin);
        logger.LogInformation("Admin account {Email} created.", email);
    }

    private async Task SeedAcademicDataAsync(CancellationToken ct)
    {
        if (await db.Courses.AnyAsync(ct)) return;

        var now = clock.UtcNow;
        var today = clock.Today;
        var plan = new StudyPlan
        {
            Name = "Computer Science (2026)", ProgramName = "Computer Science", TotalCreditHours = 134, SemesterCount = 8
        };
        db.StudyPlans.Add(plan);

        var rows = Raw.Split(';').Select(r => r.Split('|')).ToList();
        var courses = rows.Select(r => new Course
        {
            Code = r[0], Title = r[1], CreditHours = int.Parse(r[2]), IsActive = true, CreatedAtUtc = now
        }).ToList();
        var byCode = courses.ToDictionary(c => c.Code);
        for (var i = 0; i < rows.Count; i++)
        {
            var c = courses[i];
            c.StudyPlanCourses.Add(new StudyPlanCourse { StudyPlan = plan, Course = c, SemesterNumber = int.Parse(rows[i][3]) });
            foreach (var pre in rows[i][4].Split(',', StringSplitOptions.RemoveEmptyEntries))
                c.Prerequisites.Add(new CoursePrerequisite { Course = c, PrerequisiteCourse = byCode[pre] });
        }
        db.Courses.AddRange(courses);

        var fall = new Semester
        {
            Name = "Fall 2026", Season = TermSeason.Fall, Year = 2026, IsCurrent = true,
            RegistrationStart = today.AddDays(-7), RegistrationEnd = today.AddDays(30),
            DropStart = today.AddDays(-7), DropEnd = today.AddDays(45)
        };
        var spring = new Semester
        {
            Name = "Spring 2027", Season = TermSeason.Spring, Year = 2027, IsCurrent = false,
            RegistrationStart = today.AddDays(120), RegistrationEnd = today.AddDays(150),
            DropStart = today.AddDays(120), DropEnd = today.AddDays(165)
        };
        db.Semesters.AddRange(fall, spring);

        // Odd plan semesters run in Fall, even ones in Spring; two sections per course.
        for (var i = 0; i < courses.Count; i++)
        {
            var semester = int.Parse(rows[i][3]) % 2 == 1 ? fall : spring;
            foreach (var s in MakeSections(i, courses[i], semester)) db.Sections.Add(s);
        }

        db.GpaCreditRules.AddRange(
            new GpaCreditRule { MinGpa = 0.00m, MinInclusive = true, MaxGpa = 1.50m, MaxInclusive = false, MaxCreditHours = 12 },
            new GpaCreditRule { MinGpa = 1.50m, MinInclusive = true, MaxGpa = 2.00m, MaxInclusive = true, MaxCreditHours = 15 },
            new GpaCreditRule { MinGpa = 2.00m, MinInclusive = false, MaxGpa = 3.00m, MaxInclusive = true, MaxCreditHours = 18 },
            new GpaCreditRule { MinGpa = 3.00m, MinInclusive = false, MaxGpa = 4.00m, MaxInclusive = true, MaxCreditHours = 21 });
        if (!await db.AcademicSettings.AnyAsync(ct))
            db.AcademicSettings.Add(new AcademicSettings { Id = AcademicSettings.SingletonId, NoGpaMaxCreditHours = 18 });

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Count} courses, study plan of {Hours} credit hours and sections.", courses.Count, plan.TotalCreditHours);
    }

    /// <summary>Deterministic sample sections (same pattern as the original frontend demo).</summary>
    private static IEnumerable<Section> MakeSections(int i, Course course, Semester semester)
    {
        var baseCap = new[] { 30, 35, 40, 45 }[i % 4];
        for (var j = 0; j < 2; j++)
        {
            var start = 8 + (i * 3 + j * 4) % 7;
            var section = new Section
            {
                Course = course,
                Semester = semester,
                Name = j == 0 ? "A" : "B",
                Capacity = baseCap - j * 5,
                Instructor = Instructors[(i + j) % 6],
                Room = "ABCD"[(i + j) % 4] + "-" + (100 + (i * 7 + j * 11) % 90),
                IsOpen = true
            };
            section.Meetings.Add(new LectureSchedule
            {
                Day = Days[(i + j * 2) % 5], StartTime = new TimeOnly(start, 0), EndTime = new TimeOnly(start + 2, 0)
            });
            yield return section;
        }
    }

    private async Task SeedDemoStudentsAsync(SeedOptions o, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(o.DemoStudentPassword))
        {
            logger.LogWarning("Seed:SeedDemoStudents is on but Seed:DemoStudentPassword is empty; demo students skipped.");
            return;
        }
        var plan = await db.StudyPlans.OrderBy(p => p.Id).FirstAsync(ct);
        var planCourses = await db.StudyPlanCourses.Include(p => p.Course).Where(p => p.StudyPlanId == plan.Id).ToListAsync(ct);
        List<string> Before(int semester, params string[] skip) =>
            planCourses.Where(p => p.SemesterNumber < semester && !skip.Contains(p.Course.Code)).Select(p => p.Course.Code).ToList();

        var nour = await CreateStudentAsync("Nour Ali", "nour@uni.edu", "2023000101", 5, 3.40m, Before(5), o.DemoStudentPassword, plan, ct);
        await CreateStudentAsync("Youssef Samy", "youssef@uni.edu", "2024000102", 3, 1.80m, Before(3, "BS112", "BS113", "BS114"), o.DemoStudentPassword, plan, ct);
        await CreateStudentAsync("Mariam Adel", "mariam@uni.edu", "2026000103", 1, null, new List<string>(), o.DemoStudentPassword, plan, ct);
        if (nour is not null) await SeedRegistrationsAsync(nour, ct);
    }

    private async Task<StudentProfile?> CreateStudentAsync(
        string name, string email, string number, int semester, decimal? gpa, List<string> passed, string password, StudyPlan plan, CancellationToken ct)
    {
        if (await users.FindByEmailAsync(email) is not null) return null;
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true, FullName = name, CreatedAtUtc = clock.UtcNow
        };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException("Demo student seed failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, Roles.Student);

        var courseIds = await db.Courses.Where(c => passed.Contains(c.Code)).Select(c => c.Id).ToListAsync(ct);
        var profile = new StudentProfile
        {
            UserId = user.Id, FullName = name, Email = email, StudentNumber = number, StudyPlanId = plan.Id,
            CurrentSemesterNumber = semester, Gpa = gpa, CreatedAtUtc = clock.UtcNow
        };
        foreach (var id in courseIds)
            profile.CourseRecords.Add(new StudentCourseRecord { CourseId = id, Result = CourseRecordResult.Passed, RecordedAtUtc = clock.UtcNow });
        db.StudentProfiles.Add(profile);
        await db.SaveChangesAsync(ct);
        return profile;
    }

    /// <summary>Gives Nour two active registrations without time clashes and one dropped course for the history view.</summary>
    private async Task SeedRegistrationsAsync(StudentProfile student, CancellationToken ct)
    {
        var current = await db.Semesters.FirstAsync(s => s.IsCurrent, ct);
        var candidates = await db.Sections.Include(s => s.Course).Include(s => s.Meetings)
            .Where(s => s.SemesterId == current.Id && new[] { "CS333", "CS337", "CS334", "CS331" }.Contains(s.Course.Code))
            .OrderBy(s => s.Course.Code).ThenBy(s => s.Name)
            .ToListAsync(ct);

        var chosen = new List<Section>();
        foreach (var s in candidates)
        {
            if (chosen.Count == 3) break;
            if (chosen.Any(c => c.CourseId == s.CourseId || ScheduleRules.Overlaps(c.Meetings, s.Meetings))) continue;
            chosen.Add(s);
        }

        var now = clock.UtcNow;
        for (var k = 0; k < chosen.Count; k++)
        {
            var s = chosen[k];
            var reg = new Registration
            {
                StudentProfileId = student.Id, SectionId = s.Id, CourseId = s.CourseId, SemesterId = current.Id,
                CourseCodeSnapshot = s.Course.Code, CourseTitleSnapshot = s.Course.Title, SectionNameSnapshot = s.Name,
                CreditHoursSnapshot = s.Course.CreditHours, RegisteredAtUtc = now.AddDays(-3), Status = RegistrationStatus.Active
            };
            reg.Events.Add(new RegistrationEvent { Action = RegistrationAction.Registered, OccurredAtUtc = reg.RegisteredAtUtc });
            if (k == 2)
                reg.Drop(now.AddDays(-1), null); // history example; seat not taken
            else
                s.EnrolledCount++;
            db.Registrations.Add(reg);
        }
        await db.SaveChangesAsync(ct);
    }
}
