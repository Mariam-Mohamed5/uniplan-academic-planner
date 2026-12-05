using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Services.Admin;
using UniPlan.Domain.Entities;
using Xunit;

namespace UniPlan.Application.Tests;

public class AcademicRulesTests
{
    private readonly TestWorld _w = new();
    private readonly Course _a101, _a102, _b201, _c301, _x105;
    private readonly Section _a102A, _b201A, _b201B, _c301A;

    public AcademicRulesTests()
    {
        _a101 = _w.AddCourse("A101", 3, 1);
        _a102 = _w.AddCourse("A102", 3, 1);
        _b201 = _w.AddCourse("B201", 3, 2, "A101");
        _c301 = _w.AddCourse("C301", 3, 3, "B201");
        _x105 = _w.AddCourse("X105", 3, 1); // no section this semester => Not Offered
        _w.AddSection(_a101, "A", 30, DayOfWeek.Sunday, 8, 10);
        _a102A = _w.AddSection(_a102, "A", 30, DayOfWeek.Monday, 10, 12);
        _b201A = _w.AddSection(_b201, "A", 30, DayOfWeek.Monday, 11, 13); // clashes with A102 A
        _b201B = _w.AddSection(_b201, "B", 30, DayOfWeek.Tuesday, 8, 10);
        _c301A = _w.AddSection(_c301, "A", 30, DayOfWeek.Wednesday, 8, 10);
    }

    private async Task<AcademicEvaluator> EvaluatorFor(StudentProfile s) =>
        new(await _w.Loader().LoadAsync(s.UserId, default));

    private static StudyPlanCourse Pc(Course c) => c.StudyPlanCourses.Single();

    [Fact]
    public async Task Statuses_follow_SRS_3_3_1()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101");
        var e = await EvaluatorFor(s);

        Assert.Equal("Completed", e.Evaluate(Pc(_a101)).Status.ToString());
        Assert.Equal("Available", e.Evaluate(Pc(_b201)).Status.ToString());
        Assert.Equal("NotOffered", e.Evaluate(Pc(_x105)).Status.ToString());

        var locked = e.Evaluate(Pc(_c301));
        Assert.Equal("Locked", locked.Status.ToString());
        Assert.Contains(locked.Reasons, r => r.Message == "Needs B201");
        Assert.DoesNotContain(locked.Reasons, r => r.Message.Contains("You are in semester"));
    }

    [Fact]
    public async Task Course_from_a_later_year_is_allowed_when_prerequisites_are_passed()
    {
        // Student is in semester 2; C301 belongs to plan semester 3 but B201 is already passed.
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101", "B201");
        var e = await EvaluatorFor(s);
        Assert.Equal("Available", e.Evaluate(Pc(_c301)).Status.ToString());
        Assert.Empty(e.CheckRegistration(_c301A));
        await _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_c301A.Id));
        Assert.Equal(1, _c301A.EnrolledCount);
    }

    [Fact]
    public async Task Registered_status_after_registration()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101");
        await _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_b201B.Id));
        var e = await EvaluatorFor(s);
        Assert.Equal("Registered", e.Evaluate(Pc(_b201)).Status.ToString());
    }

    [Fact]
    public async Task Eligible_registration_has_no_failures()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101");
        var e = await EvaluatorFor(s);
        Assert.Empty(e.CheckRegistration(_b201B));
    }

    [Fact]
    public async Task Missing_prerequisite_is_rejected_with_reason()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m);
        var f = (await EvaluatorFor(s)).CheckRegistration(_b201B);
        Assert.Contains(f, x => x.Code == ReasonCodes.PrerequisitesNotMet && x.Message == "Not available yet. Needs A101.");
    }

    [Fact]
    public async Task Closed_registration_period_is_rejected()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101");
        _w.Fall.RegistrationEnd = _w.Clock.Today.AddDays(-1);
        var f = (await EvaluatorFor(s)).CheckRegistration(_b201B);
        Assert.Contains(f, x => x.Code == ReasonCodes.RegistrationClosed);
    }

    [Fact]
    public async Task Section_of_another_semester_is_not_offered()
    {
        var spring = _w.AddSection(_a102, "S", 30, DayOfWeek.Thursday, 8, 10, _w.Spring);
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101");
        var f = (await EvaluatorFor(s)).CheckRegistration(spring);
        Assert.Contains(f, x => x.Code == ReasonCodes.NotOffered);
    }

    [Fact]
    public async Task Full_or_closed_section_is_rejected()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101");
        _b201B.Capacity = 0;
        Assert.Contains((await EvaluatorFor(s)).CheckRegistration(_b201B), x => x.Code == ReasonCodes.SectionFull);
        _b201B.Capacity = 30;
        _b201B.IsOpen = false;
        Assert.Contains((await EvaluatorFor(s)).CheckRegistration(_b201B), x => x.Code == ReasonCodes.SectionFull);
    }

    [Fact]
    public async Task Time_clash_is_rejected_with_the_conflicting_course()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101");
        await _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_a102A.Id));
        var f = (await EvaluatorFor(s)).CheckRegistration(_b201A);
        Assert.Contains(f, x => x.Code == ReasonCodes.TimeConflict && x.Message == "Time clash with A102 (Mon 10:00–12:00).");
    }

    [Fact]
    public async Task Credit_limit_from_GPA_is_enforced()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 1.2m, "A101"); // limit 12
        var big1 = _w.AddCourse("BIG1", 6, 1);
        var big2 = _w.AddCourse("BIG2", 6, 1);
        var reg = _w.Registrations();
        await reg.RegisterAsync(s.UserId, new RegisterCourseRequest(_w.AddSection(big1, "A", 30, DayOfWeek.Thursday, 8, 10).Id));
        await reg.RegisterAsync(s.UserId, new RegisterCourseRequest(_w.AddSection(big2, "A", 30, DayOfWeek.Thursday, 10, 12).Id));
        var f = (await EvaluatorFor(s)).CheckRegistration(_b201B);
        Assert.Contains(f, x => x.Code == ReasonCodes.CreditLimit && x.Message.Contains("12 credit hours"));
    }

    [Fact]
    public async Task Already_registered_and_already_passed_are_rejected()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101");
        await _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_b201B.Id));
        var e = await EvaluatorFor(s);
        Assert.Contains(e.CheckRegistration(_b201A), x => x.Code == ReasonCodes.AlreadyRegistered);
        Assert.Contains(e.CheckRegistration(_w.Db.Sections.First(x => x.CourseId == _a101.Id)), x => x.Code == ReasonCodes.AlreadyPassed);
    }

    [Fact]
    public void Circular_prerequisite_is_rejected()
    {
        // A101 <- B201 <- C301; making A101 require C301 closes the loop.
        var ex = Assert.Throws<RequestValidationException>(() =>
            AdminCourseService.EnsureNoCycle(_a101, new[] { _c301 }, _w.Db.Courses));
        Assert.Contains("circular", ex.Message);
    }

    [Fact]
    public async Task Progress_counts_passed_courses_only()
    {
        var s = _w.AddStudent("s@uni.edu", 2, 2.5m, "A101", "A102");
        await _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_b201B.Id));
        var d = await _w.Academic().GetDashboardAsync(s.UserId);
        Assert.Equal(6, d.PassedCreditHours);
        Assert.Equal(128, d.RemainingCreditHours);
        Assert.Equal(4, d.ProgressPercent); // 6/134 = 4.48%
        Assert.Equal(3, d.RegisteredCreditHours);
        Assert.Equal(18 - 3, d.AvailableCreditHours);
    }

    [Fact]
    public async Task Study_plan_groups_courses_by_semester()
    {
        var s = _w.AddStudent("s@uni.edu", 1, null);
        var plan = await _w.Academic().GetStudyPlanAsync(s.UserId);
        Assert.Equal(8, plan.Semesters.Count);
        Assert.Equal(new[] { "A101", "A102", "X105" }, plan.Semesters[0].Courses.Select(c => c.Code));
        Assert.Equal(9, plan.Semesters[0].CreditHours);
    }
}
