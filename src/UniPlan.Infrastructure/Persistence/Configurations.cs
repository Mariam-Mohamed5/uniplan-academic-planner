using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;
using UniPlan.Infrastructure.Identity;

namespace UniPlan.Infrastructure.Persistence.Configurations;

internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        b.Property(x => x.FullName).HasMaxLength(100).IsRequired();
    }
}

internal sealed class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> b)
    {
        b.ToTable("Courses", t => t.HasCheckConstraint("CK_Courses_CreditHours", "[CreditHours] BETWEEN 1 AND 6"));
        b.Property(x => x.Code).HasMaxLength(16).IsRequired();
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

internal sealed class CoursePrerequisiteConfiguration : IEntityTypeConfiguration<CoursePrerequisite>
{
    public void Configure(EntityTypeBuilder<CoursePrerequisite> b)
    {
        b.ToTable("CoursePrerequisites", t => t.HasCheckConstraint("CK_CoursePrerequisites_NotSelf", "[CourseId] <> [PrerequisiteCourseId]"));
        b.HasKey(x => new { x.CourseId, x.PrerequisiteCourseId });
        b.HasOne(x => x.Course).WithMany(c => c.Prerequisites).HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.PrerequisiteCourse).WithMany(c => c.RequiredBy).HasForeignKey(x => x.PrerequisiteCourseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StudyPlanConfiguration : IEntityTypeConfiguration<StudyPlan>
{
    public void Configure(EntityTypeBuilder<StudyPlan> b)
    {
        b.ToTable("StudyPlans", t =>
        {
            t.HasCheckConstraint("CK_StudyPlans_Total", "[TotalCreditHours] > 0");
            t.HasCheckConstraint("CK_StudyPlans_Semesters", "[SemesterCount] BETWEEN 1 AND 12");
        });
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.ProgramName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Name).IsUnique();
    }
}

internal sealed class StudyPlanCourseConfiguration : IEntityTypeConfiguration<StudyPlanCourse>
{
    public void Configure(EntityTypeBuilder<StudyPlanCourse> b)
    {
        b.ToTable("StudyPlanCourses", t => t.HasCheckConstraint("CK_StudyPlanCourses_Semester", "[SemesterNumber] BETWEEN 1 AND 12"));
        b.HasKey(x => new { x.StudyPlanId, x.CourseId });
        b.HasOne(x => x.StudyPlan).WithMany(p => p.Courses).HasForeignKey(x => x.StudyPlanId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Course).WithMany(c => c.StudyPlanCourses).HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.StudyPlanId, x.SemesterNumber });
    }
}

internal sealed class SemesterConfiguration : IEntityTypeConfiguration<Semester>
{
    public void Configure(EntityTypeBuilder<Semester> b)
    {
        b.ToTable("Semesters", t =>
        {
            t.HasCheckConstraint("CK_Semesters_RegistrationPeriod", "[RegistrationStart] <= [RegistrationEnd]");
            t.HasCheckConstraint("CK_Semesters_DropPeriod", "[DropStart] <= [DropEnd] AND [DropStart] >= [RegistrationStart]");
        });
        b.Property(x => x.Name).HasMaxLength(40).IsRequired();
        b.Property(x => x.Season).HasConversion<string>().HasMaxLength(10);
        b.HasIndex(x => x.Name).IsUnique();
        // At most one current semester.
        b.HasIndex(x => x.IsCurrent).IsUnique().HasFilter("[IsCurrent] = 1").HasDatabaseName("UX_Semesters_SingleCurrent");
    }
}

internal sealed class SectionConfiguration : IEntityTypeConfiguration<Section>
{
    public void Configure(EntityTypeBuilder<Section> b)
    {
        b.ToTable("Sections", t =>
        {
            t.HasCheckConstraint("CK_Sections_Capacity", "[Capacity] >= 1");
            // Final guard against overbooking (BR-11), whatever the code does.
            t.HasCheckConstraint("CK_Sections_Enrolled", "[EnrolledCount] >= 0 AND [EnrolledCount] <= [Capacity]");
        });
        b.Property(x => x.Name).HasMaxLength(5).IsRequired();
        b.Property(x => x.Instructor).HasMaxLength(100).IsRequired();
        b.Property(x => x.Room).HasMaxLength(30);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Ignore(x => x.SeatsLeft);
        b.Ignore(x => x.CanAcceptRegistration);
        b.HasOne(x => x.Course).WithMany(c => c.Sections).HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Semester).WithMany(s => s.Sections).HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CourseId, x.SemesterId, x.Name }).IsUnique();
        b.HasIndex(x => x.SemesterId);
    }
}

internal sealed class LectureScheduleConfiguration : IEntityTypeConfiguration<LectureSchedule>
{
    public void Configure(EntityTypeBuilder<LectureSchedule> b)
    {
        b.ToTable("LectureSchedules", t => t.HasCheckConstraint("CK_LectureSchedules_Time", "[StartTime] < [EndTime]"));
        b.Property(x => x.Day).HasConversion<byte>();
        b.HasOne(x => x.Section).WithMany(s => s.Meetings).HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class StudentProfileConfiguration : IEntityTypeConfiguration<StudentProfile>
{
    public void Configure(EntityTypeBuilder<StudentProfile> b)
    {
        b.ToTable("StudentProfiles", t =>
        {
            t.HasCheckConstraint("CK_StudentProfiles_Gpa", "[Gpa] IS NULL OR ([Gpa] >= 0 AND [Gpa] <= 4)");
            t.HasCheckConstraint("CK_StudentProfiles_Semester", "[CurrentSemesterNumber] BETWEEN 1 AND 12");
        });
        b.Property(x => x.StudentNumber).HasMaxLength(20).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        b.Property(x => x.Email).HasMaxLength(256).IsRequired();
        b.Property(x => x.Gpa).HasPrecision(3, 2);
        b.HasIndex(x => x.UserId).IsUnique();
        b.HasIndex(x => x.StudentNumber).IsUnique();
        b.HasIndex(x => x.Email).IsUnique();
        b.HasIndex(x => x.FullName);
        b.HasOne<ApplicationUser>().WithOne().HasForeignKey<StudentProfile>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.StudyPlan).WithMany().HasForeignKey(x => x.StudyPlanId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StudentCourseRecordConfiguration : IEntityTypeConfiguration<StudentCourseRecord>
{
    public void Configure(EntityTypeBuilder<StudentCourseRecord> b)
    {
        b.ToTable("StudentCourseRecords");
        b.Property(x => x.Result).HasConversion<string>().HasMaxLength(10);
        b.HasOne(x => x.StudentProfile).WithMany(s => s.CourseRecords).HasForeignKey(x => x.StudentProfileId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.StudentProfileId, x.CourseId }).IsUnique();
    }
}

internal sealed class RegistrationConfiguration : IEntityTypeConfiguration<Registration>
{
    public void Configure(EntityTypeBuilder<Registration> b)
    {
        b.ToTable("Registrations");
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.CourseCodeSnapshot).HasMaxLength(16).IsRequired();
        b.Property(x => x.CourseTitleSnapshot).HasMaxLength(150).IsRequired();
        b.Property(x => x.SectionNameSnapshot).HasMaxLength(5).IsRequired();
        b.HasOne(x => x.StudentProfile).WithMany(s => s.Registrations).HasForeignKey(x => x.StudentProfileId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Section).WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);

        // BR-04: the same course cannot be actively registered twice in a semester, even under concurrency.
        b.HasIndex(x => new { x.StudentProfileId, x.CourseId, x.SemesterId })
            .IsUnique()
            .HasFilter($"[Status] = {(int)RegistrationStatus.Active}")
            .HasDatabaseName("UX_Registrations_ActivePerCourse");
        b.HasIndex(x => new { x.SemesterId, x.Status });
        b.HasIndex(x => new { x.SectionId, x.Status });
        b.HasIndex(x => new { x.StudentProfileId, x.SemesterId, x.Status });
    }
}

internal sealed class RegistrationEventConfiguration : IEntityTypeConfiguration<RegistrationEvent>
{
    public void Configure(EntityTypeBuilder<RegistrationEvent> b)
    {
        b.ToTable("RegistrationEvents");
        b.Property(x => x.Action).HasConversion<string>().HasMaxLength(12);
        b.HasOne(x => x.Registration).WithMany(r => r.Events).HasForeignKey(x => x.RegistrationId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GpaCreditRuleConfiguration : IEntityTypeConfiguration<GpaCreditRule>
{
    public void Configure(EntityTypeBuilder<GpaCreditRule> b)
    {
        b.ToTable("GpaCreditRules", t =>
        {
            t.HasCheckConstraint("CK_GpaCreditRules_Range", "[MinGpa] >= 0 AND [MaxGpa] <= 4 AND [MinGpa] <= [MaxGpa]");
            t.HasCheckConstraint("CK_GpaCreditRules_Hours", "[MaxCreditHours] BETWEEN 1 AND 40");
        });
        b.Property(x => x.MinGpa).HasPrecision(3, 2);
        b.Property(x => x.MaxGpa).HasPrecision(3, 2);
    }
}

internal sealed class AcademicSettingsConfiguration : IEntityTypeConfiguration<AcademicSettings>
{
    public void Configure(EntityTypeBuilder<AcademicSettings> b)
    {
        b.ToTable("AcademicSettings", t => t.HasCheckConstraint("CK_AcademicSettings_Singleton", $"[Id] = {Domain.Entities.AcademicSettings.SingletonId}"));
        b.Property(x => x.Id).ValueGeneratedNever();
    }
}

internal sealed class PasswordResetOtpConfiguration : IEntityTypeConfiguration<PasswordResetOtp>
{
    public void Configure(EntityTypeBuilder<PasswordResetOtp> b)
    {
        b.ToTable("PasswordResetOtps");
        b.Property(x => x.CodeHash).HasMaxLength(128).IsRequired();
        b.Property(x => x.Salt).HasMaxLength(64).IsRequired();
        b.Property(x => x.ResetTokenHash).HasMaxLength(128);
        b.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RevokedTokenConfiguration : IEntityTypeConfiguration<RevokedToken>
{
    public void Configure(EntityTypeBuilder<RevokedToken> b)
    {
        b.ToTable("RevokedTokens");
        b.Property(x => x.Jti).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.Jti).IsUnique();
        b.HasIndex(x => x.ExpiresAtUtc);
    }
}

internal sealed class EmailSettingsConfiguration : IEntityTypeConfiguration<EmailSettings>
{
    public void Configure(EntityTypeBuilder<EmailSettings> b)
    {
        b.ToTable("EmailSettings", t => t.HasCheckConstraint("CK_EmailSettings_Singleton", $"[Id] = {Domain.Entities.EmailSettings.SingletonId}"));
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Host).HasMaxLength(255).IsRequired();
        b.Property(x => x.Security).HasMaxLength(20).IsRequired();
        b.Property(x => x.Username).HasMaxLength(254);
        b.Property(x => x.ProtectedPassword).HasMaxLength(512);
        b.Property(x => x.FromAddress).HasMaxLength(254);
        b.Property(x => x.FromName).HasMaxLength(100).IsRequired();
    }
}
