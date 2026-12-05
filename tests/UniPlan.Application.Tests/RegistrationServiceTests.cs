using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Domain.Entities;
using UniPlan.Domain.Enums;
using Xunit;

namespace UniPlan.Application.Tests;

public class RegistrationServiceTests
{
    private readonly TestWorld _w = new();
    private readonly Course _a101;
    private readonly Section _section;

    public RegistrationServiceTests()
    {
        _a101 = _w.AddCourse("A101", 3, 1);
        _section = _w.AddSection(_a101, "A", 10, DayOfWeek.Sunday, 8, 10);
    }

    [Fact]
    public async Task Register_takes_a_seat_and_writes_history()
    {
        var s = _w.AddStudent("s@uni.edu", 1, null);
        var dto = await _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_section.Id));

        Assert.Equal("A101", dto.Code);
        Assert.Equal(1, _section.EnrolledCount);
        var reg = Assert.Single(_w.Db.Registrations);
        Assert.Equal(RegistrationStatus.Active, reg.Status);
        Assert.Equal(RegistrationAction.Registered, Assert.Single(reg.Events).Action);
    }

    [Fact]
    public async Task Rejection_returns_reason_and_changes_nothing()
    {
        var s = _w.AddStudent("s@uni.edu", 1, null);
        _w.Fall.RegistrationEnd = _w.Clock.Today.AddDays(-1);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_section.Id)));
        Assert.Equal("REGISTRATION_REJECTED", ex.Code);
        Assert.Equal("Registration is closed.", ex.Message);
        Assert.Empty(_w.Db.Registrations);
        Assert.Equal(0, _section.EnrolledCount);
    }

    [Fact]
    public async Task Concurrent_registrations_never_overbook_a_section()
    {
        var students = Enumerable.Range(0, 40).Select(i => _w.AddStudent($"s{i}@uni.edu", 1, null)).ToList();
        var tasks = students.Select(s => Task.Run(async () =>
        {
            try
            {
                await _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_section.Id));
                return true;
            }
            catch (BusinessRuleException)
            {
                return false;
            }
        }));
        var results = await Task.WhenAll(tasks);

        Assert.Equal(10, results.Count(ok => ok));
        Assert.Equal(10, _section.EnrolledCount);
        Assert.Equal(10, _w.Db.Registrations.Count);
    }

    [Fact]
    public async Task Drop_keeps_history_and_frees_the_seat()
    {
        var s = _w.AddStudent("s@uni.edu", 1, null);
        var svc = _w.Registrations();
        var reg = await svc.RegisterAsync(s.UserId, new RegisterCourseRequest(_section.Id));
        await _w.Uow.SaveChangesAsync();

        var dropped = await svc.DropAsync(s.UserId, reg.RegistrationId);

        Assert.Equal("Dropped", dropped.Status);
        Assert.Equal(0, _section.EnrolledCount);
        var history = await svc.GetHistoryAsync(s.UserId);
        Assert.Single(history);
        Assert.NotNull(history[0].DroppedAtUtc);
        Assert.Empty(await svc.GetCurrentAsync(s.UserId));
    }

    [Fact]
    public async Task Drop_outside_drop_period_is_rejected()
    {
        var s = _w.AddStudent("s@uni.edu", 1, null);
        var svc = _w.Registrations();
        var reg = await svc.RegisterAsync(s.UserId, new RegisterCourseRequest(_section.Id));
        _w.Fall.DropEnd = _w.Clock.Today.AddDays(-1);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.DropAsync(s.UserId, reg.RegistrationId));
        Assert.Equal("The drop period is not open.", ex.Message);
        Assert.Equal(1, _section.EnrolledCount);
    }

    [Fact]
    public async Task Student_cannot_drop_another_students_registration()
    {
        var owner = _w.AddStudent("a@uni.edu", 1, null);
        var other = _w.AddStudent("b@uni.edu", 1, null);
        var svc = _w.Registrations();
        var reg = await svc.RegisterAsync(owner.UserId, new RegisterCourseRequest(_section.Id));

        await Assert.ThrowsAsync<NotFoundException>(() => svc.DropAsync(other.UserId, reg.RegistrationId));
        Assert.Equal(1, _section.EnrolledCount);
    }

    [Fact]
    public async Task Schedule_reflects_registrations()
    {
        var s = _w.AddStudent("s@uni.edu", 1, null);
        await _w.Registrations().RegisterAsync(s.UserId, new RegisterCourseRequest(_section.Id));
        var schedule = await new Services.ScheduleService(_w.Loader()).GetWeeklyScheduleAsync(s.UserId);
        var entry = Assert.Single(schedule.Entries);
        Assert.Equal(("Sun", "08:00", "10:00"), (entry.Day, entry.Start, entry.End));
    }
}
