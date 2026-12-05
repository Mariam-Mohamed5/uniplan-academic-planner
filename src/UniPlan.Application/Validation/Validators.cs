using System.Text.RegularExpressions;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Domain.Enums;

namespace UniPlan.Application.Validation;

internal static partial class Patterns
{
    [GeneratedRegex("^[A-Z0-9-]{2,16}$", RegexOptions.CultureInvariant)]
    public static partial Regex CourseCode();

    [GeneratedRegex("^[A-Za-z0-9]{1,5}$", RegexOptions.CultureInvariant)]
    public static partial Regex SectionName();

    [GeneratedRegex("^[0-9]{6}$", RegexOptions.CultureInvariant)]
    public static partial Regex Otp();
}

internal static class PasswordRules
{
    public const string Message = "Password must be at least 8 characters and include upper-case and lower-case letters and a number.";

    public static bool IsStrong(string? p) =>
        p is { Length: >= 8 and <= 128 } && p.Any(char.IsUpper) && p.Any(char.IsLower) && p.Any(char.IsDigit);
}

public sealed class RegisterStudentValidator : ValidatorBase<RegisterStudentRequest>
{
    protected override void Rules(RegisterStudentRequest x, Action<string, string> fail)
    {
        if (string.IsNullOrWhiteSpace(x.FullName)) fail("fullName", "Enter your full name.");
        else if (x.FullName.Trim().Length > 100) fail("fullName", "Full name must be at most 100 characters.");
        if (!IsEmail(x.Email)) fail("email", "Enter a valid email address.");
        if (!PasswordRules.IsStrong(x.Password)) fail("password", PasswordRules.Message);
        if (x.Password != x.ConfirmPassword) fail("confirmPassword", "Passwords do not match.");
    }
}

public sealed class LoginValidator : ValidatorBase<LoginRequest>
{
    protected override void Rules(LoginRequest x, Action<string, string> fail)
    {
        if (!IsEmail(x.Email)) fail("email", "Enter a valid email address.");
        if (string.IsNullOrEmpty(x.Password)) fail("password", "Enter your password.");
        if (x.Portal is not null && x.Portal is not ("student" or "staff")) fail("portal", "Portal must be 'student' or 'staff'.");
    }
}

public sealed class ForgotPasswordValidator : ValidatorBase<ForgotPasswordRequest>
{
    protected override void Rules(ForgotPasswordRequest x, Action<string, string> fail)
    {
        if (!IsEmail(x.Email)) fail("email", "Enter a valid email address.");
    }
}

public sealed class VerifyOtpValidator : ValidatorBase<VerifyOtpRequest>
{
    protected override void Rules(VerifyOtpRequest x, Action<string, string> fail)
    {
        if (!IsEmail(x.Email)) fail("email", "Enter a valid email address.");
        if (x.Otp is null || !Patterns.Otp().IsMatch(x.Otp)) fail("otp", "Enter the 6-digit code.");
    }
}

public sealed class ResetPasswordValidator : ValidatorBase<ResetPasswordRequest>
{
    protected override void Rules(ResetPasswordRequest x, Action<string, string> fail)
    {
        if (!IsEmail(x.Email)) fail("email", "Enter a valid email address.");
        if (string.IsNullOrWhiteSpace(x.ResetToken) || x.ResetToken.Length > 200) fail("resetToken", "The reset session is invalid or has expired.");
        if (!PasswordRules.IsStrong(x.NewPassword)) fail("newPassword", PasswordRules.Message);
        if (x.NewPassword != x.ConfirmPassword) fail("confirmPassword", "Passwords do not match.");
    }
}

public sealed class CreateAdminValidator : ValidatorBase<CreateAdminRequest>
{
    protected override void Rules(CreateAdminRequest x, Action<string, string> fail)
    {
        if (string.IsNullOrWhiteSpace(x.FullName)) fail("fullName", "Enter the full name.");
        if (!IsEmail(x.Email)) fail("email", "Enter a valid email address.");
        if (!PasswordRules.IsStrong(x.Password)) fail("password", PasswordRules.Message);
    }
}

public sealed class CourseUpsertValidator : ValidatorBase<CourseUpsertRequest>
{
    protected override void Rules(CourseUpsertRequest x, Action<string, string> fail)
    {
        var code = x.Code?.Trim().ToUpperInvariant() ?? "";
        if (code.Length == 0) fail("code", "Code, title and instructor are required.");
        else if (!Patterns.CourseCode().IsMatch(code)) fail("code", "Use only letters, numbers and dashes in the code.");
        if (string.IsNullOrWhiteSpace(x.Title)) fail("title", "Code, title and instructor are required.");
        else if (x.Title.Trim().Length > 150) fail("title", "Title must be at most 150 characters.");
        if (x.CreditHours is < 1 or > 6) fail("creditHours", "Credits must be between 1 and 6.");
        if (x.PlanSemester is < 1 or > 8) fail("planSemester", "Semester must be between 1 and 8.");
        foreach (var p in x.Prerequisites ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(p) || !Patterns.CourseCode().IsMatch(p.Trim().ToUpperInvariant()))
                fail("prerequisites", $"Unknown prerequisite: {p}");
            else if (p.Trim().ToUpperInvariant() == code) fail("prerequisites", "A course cannot be its own prerequisite.");
        }
    }
}

public sealed class PlanAssignmentValidator : ValidatorBase<PlanAssignmentRequest>
{
    protected override void Rules(PlanAssignmentRequest x, Action<string, string> fail)
    {
        if (x.SemesterNumber is < 1 or > 8) fail("semesterNumber", "Semester must be between 1 and 8.");
    }
}

public sealed class UpdateStudyPlanValidator : ValidatorBase<UpdateStudyPlanRequest>
{
    protected override void Rules(UpdateStudyPlanRequest x, Action<string, string> fail)
    {
        if (string.IsNullOrWhiteSpace(x.Name)) fail("name", "Plan name is required.");
        if (string.IsNullOrWhiteSpace(x.ProgramName)) fail("programName", "Program name is required.");
        if (x.TotalCreditHours is < 1 or > 400) fail("totalCreditHours", "Total credit hours must be a positive whole number.");
    }
}

public sealed class SectionUpsertValidator : ValidatorBase<SectionUpsertRequest>
{
    protected override void Rules(SectionUpsertRequest x, Action<string, string> fail)
    {
        if (x.CourseId <= 0) fail("courseId", "Course is required.");
        if (string.IsNullOrWhiteSpace(x.Name) || !Patterns.SectionName().IsMatch(x.Name.Trim()))
            fail("name", "Section name must be 1–5 letters or digits.");
        if (x.Capacity is < 1 or > 1000) fail("capacity", "Capacity must be a whole number of at least 1.");
        if (string.IsNullOrWhiteSpace(x.Instructor)) fail("instructor", "Code, title and instructor are required.");
        else if (x.Instructor.Trim().Length > 100) fail("instructor", "Instructor must be at most 100 characters.");
        if (x.Room is { Length: > 30 }) fail("room", "Room must be at most 30 characters.");
        if (x.Meetings is null || x.Meetings.Count == 0)
        {
            fail("meetings", "Choose at least one lecture day.");
            return;
        }

        var parsed = new List<(DayOfWeek Day, TimeOnly Start, TimeOnly End)>();
        foreach (var m in x.Meetings)
        {
            if (!DayFormat.TryParseDay(m.Day, out var day)) { fail("meetings", $"Unknown day '{m.Day}'."); continue; }
            if (!DayFormat.TryParseTime(m.Start, out var s) || !DayFormat.TryParseTime(m.End, out var e))
            { fail("meetings", "Lecture times must use HH:mm."); continue; }
            if (e <= s) { fail("meetings", "End hour must be after start hour."); continue; }
            if (s < Domain.Rules.ScheduleRules.EarliestStart || e > Domain.Rules.ScheduleRules.LatestEnd)
            { fail("meetings", "Lectures must be between 07:00 and 21:00."); continue; }
            parsed.Add((day, s, e));
        }
        for (var i = 0; i < parsed.Count; i++)
            for (var j = i + 1; j < parsed.Count; j++)
                if (parsed[i].Day == parsed[j].Day && parsed[i].Start < parsed[j].End && parsed[j].Start < parsed[i].End)
                    fail("meetings", "Two meetings of the same section overlap.");
    }
}

public sealed class SemesterUpsertValidator : ValidatorBase<SemesterUpsertRequest>
{
    protected override void Rules(SemesterUpsertRequest x, Action<string, string> fail)
    {
        if (string.IsNullOrWhiteSpace(x.Name) || x.Name.Trim().Length > 40) fail("name", "Semester name is required (max 40 characters).");
        if (!Enum.TryParse<TermSeason>(x.Season, true, out _)) fail("season", "Season must be Fall, Spring or Summer.");
        if (x.Year is < 2000 or > 2100) fail("year", "Year must be between 2000 and 2100.");
        if (x.RegistrationStart > x.RegistrationEnd || x.DropStart > x.DropEnd || x.DropStart < x.RegistrationStart)
            fail("dates", "Dates are not in a valid order.");
    }
}

public sealed class CreditRulesValidator : ValidatorBase<CreditRulesDto>
{
    protected override void Rules(CreditRulesDto x, Action<string, string> fail)
    {
        if (x.NoGpaMaxCreditHours is < 1 or > 40) fail("noGpaMaxCreditHours", "Maximum hours must be positive whole numbers.");
        if (x.Rules is null || x.Rules.Count == 0) fail("rules", "At least one GPA rule is required.");
    }
}

public sealed class UpdateAcademicRecordValidator : ValidatorBase<UpdateAcademicRecordRequest>
{
    protected override void Rules(UpdateAcademicRecordRequest x, Action<string, string> fail)
    {
        if (x.CurrentSemesterNumber is < 1 or > 8) fail("currentSemesterNumber", "Semester must be between 1 and 8.");
        if (x.Gpa is < 0m or > 4m) fail("gpa", "Enter a GPA between 0 and 4.");
        if (x.Gpa is { } g && decimal.Round(g, 2) != g) fail("gpa", "GPA can have at most two decimals.");
        if (x.PassedCourseCodes is null) fail("passedCourseCodes", "Passed courses are required (can be empty).");
    }
}

public sealed class UpdateEmailSettingsValidator : ValidatorBase<UpdateEmailSettingsRequest>
{
    private static readonly string[] SecurityModes = { "StartTls", "SslOnConnect", "Auto", "None" };

    protected override void Rules(UpdateEmailSettingsRequest x, Action<string, string> fail)
    {
        if (string.IsNullOrWhiteSpace(x.Host) || x.Host.Trim().Length > 255 || x.Host.Contains(' '))
            fail("host", "Enter the mail server (for Gmail: smtp.gmail.com).");
        if (x.Port is < 1 or > 65535) fail("port", "Port must be between 1 and 65535 (usually 587).");
        if (!SecurityModes.Contains(x.Security, StringComparer.OrdinalIgnoreCase)) fail("security", "Security must be StartTls, SslOnConnect, Auto or None.");
        if (!string.IsNullOrWhiteSpace(x.Username) && x.Username.Trim().Length > 254) fail("username", "The sender email is too long.");
        var from = string.IsNullOrWhiteSpace(x.FromAddress) ? x.Username : x.FromAddress;
        if (!IsEmail(from)) fail("username", "Enter the sender email address.");
        if (x.Password is { Length: > 200 }) fail("password", "The password is too long.");
        if (x.FromName is { Length: > 100 }) fail("fromName", "The sender name is too long.");
    }
}
