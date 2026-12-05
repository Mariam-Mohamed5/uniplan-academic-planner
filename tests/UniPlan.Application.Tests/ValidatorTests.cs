using UniPlan.Application.DTOs;
using UniPlan.Application.Validation;
using Xunit;

namespace UniPlan.Application.Tests;

public class ValidatorTests
{
    [Fact]
    public void Registration_requires_strong_matching_password()
    {
        var v = new RegisterStudentValidator();
        Assert.Empty(v.Validate(new RegisterStudentRequest("Nour Ali", "nour@uni.edu", "Student@2026", "Student@2026")));
        Assert.True(v.Validate(new RegisterStudentRequest("Nour Ali", "nour@uni.edu", "short", "short")).ContainsKey("password"));
        Assert.True(v.Validate(new RegisterStudentRequest("Nour Ali", "nour@uni.edu", "alllowercase1", "alllowercase1")).ContainsKey("password"));
        Assert.True(v.Validate(new RegisterStudentRequest("Nour Ali", "nour@uni.edu", "Student@2026", "Student@2027")).ContainsKey("confirmPassword"));
        Assert.True(v.Validate(new RegisterStudentRequest("", "not-an-email", "Student@2026", "Student@2026")).Count == 2);
    }

    [Fact]
    public void Otp_must_be_six_digits()
    {
        var v = new VerifyOtpValidator();
        Assert.Empty(v.Validate(new VerifyOtpRequest("a@b.co", "012345")));
        Assert.NotEmpty(v.Validate(new VerifyOtpRequest("a@b.co", "12345")));
        Assert.NotEmpty(v.Validate(new VerifyOtpRequest("a@b.co", "12a456")));
    }

    [Fact]
    public void Section_meetings_are_checked()
    {
        var v = new SectionUpsertValidator();
        var ok = new SectionUpsertRequest(1, null, "A", 30, "Dr. X", "A-1", true, new[] { new MeetingDto("Sun", "08:00", "10:00") });
        Assert.Empty(v.Validate(ok));
        Assert.NotEmpty(v.Validate(ok with { Meetings = new[] { new MeetingDto("Sun", "10:00", "08:00") } }));
        Assert.NotEmpty(v.Validate(ok with { Meetings = new[] { new MeetingDto("Xyz", "08:00", "10:00") } }));
        Assert.NotEmpty(v.Validate(ok with { Meetings = new[] { new MeetingDto("Sun", "08:00", "10:00"), new MeetingDto("Sun", "09:00", "11:00") } }));
        Assert.NotEmpty(v.Validate(ok with { Capacity = 0 }));
    }

    [Fact]
    public void Course_code_and_self_prerequisite()
    {
        var v = new CourseUpsertValidator();
        var ok = new CourseUpsertRequest("CS999", "New course", 3, 5, true, true, new[] { "CS225" });
        Assert.Empty(v.Validate(ok));
        Assert.NotEmpty(v.Validate(ok with { Code = "cs 999!" }));
        Assert.NotEmpty(v.Validate(ok with { Prerequisites = new[] { "CS999" } }));
        Assert.NotEmpty(v.Validate(ok with { CreditHours = 7 }));
    }
}
