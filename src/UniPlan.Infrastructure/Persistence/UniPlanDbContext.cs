using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UniPlan.Domain.Entities;
using UniPlan.Infrastructure.Identity;

namespace UniPlan.Infrastructure.Persistence;

public class UniPlanDbContext(DbContextOptions<UniPlanDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CoursePrerequisite> CoursePrerequisites => Set<CoursePrerequisite>();
    public DbSet<StudyPlan> StudyPlans => Set<StudyPlan>();
    public DbSet<StudyPlanCourse> StudyPlanCourses => Set<StudyPlanCourse>();
    public DbSet<Semester> Semesters => Set<Semester>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<LectureSchedule> LectureSchedules => Set<LectureSchedule>();
    public DbSet<StudentProfile> StudentProfiles => Set<StudentProfile>();
    public DbSet<StudentCourseRecord> StudentCourseRecords => Set<StudentCourseRecord>();
    public DbSet<Registration> Registrations => Set<Registration>();
    public DbSet<RegistrationEvent> RegistrationEvents => Set<RegistrationEvent>();
    public DbSet<GpaCreditRule> GpaCreditRules => Set<GpaCreditRule>();
    public DbSet<AcademicSettings> AcademicSettings => Set<AcademicSettings>();
    public DbSet<PasswordResetOtp> PasswordResetOtps => Set<PasswordResetOtp>();
    public DbSet<RevokedToken> RevokedTokens => Set<RevokedToken>();
    public DbSet<EmailSettings> EmailSettings => Set<EmailSettings>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(UniPlanDbContext).Assembly);
    }
}
