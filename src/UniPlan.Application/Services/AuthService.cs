using System.Security.Cryptography;
using UniPlan.Application.Abstractions;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Validation;
using UniPlan.Domain.Entities;

namespace UniPlan.Application.Services;

public interface IAuthService
{
    Task<MessageResponse> RegisterStudentAsync(RegisterStudentRequest request, CancellationToken ct = default);
    Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task LogoutAsync(string jti, DateTime tokenExpiresAtUtc, CancellationToken ct = default);
    Task<UserDto> GetCurrentUserAsync(Guid userId, CancellationToken ct = default);
    Task<UserDto> CreateAdminAsync(CreateAdminRequest request, CancellationToken ct = default);
}

public sealed class AuthService(
    IIdentityService identity,
    IStudentRepository students,
    IStudyPlanRepository plans,
    ITokenService tokens,
    IUnitOfWork uow,
    IClock clock) : IAuthService
{
    public const string InvalidCredentials = "Incorrect email or password.";

    public async Task<MessageResponse> RegisterStudentAsync(RegisterStudentRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new RegisterStudentValidator(), request);
        var email = Normalize(request.Email);
        var fullName = request.FullName.Trim();

        if (await identity.FindByEmailAsync(email, ct) is not null)
            throw new ConflictException("EMAIL_TAKEN", "An account with this email already exists. Log in instead.");

        var plan = await plans.GetDefaultAsync(ct)
                   ?? throw new BusinessRuleException("NO_STUDY_PLAN", "No active study plan is configured. Contact the administrator.");

        // Identity account and academic profile are saved in one transaction.
        await uow.ExecuteInTransactionAsync(async token =>
        {
            var created = await identity.CreateUserAsync(email, request.Password, fullName, Roles.Student, token);
            if (!created.Succeeded || created.UserId is null)
                throw new RequestValidationException(new Dictionary<string, string[]> { ["password"] = created.Errors.ToArray() });

            await students.AddAsync(new StudentProfile
            {
                UserId = created.UserId.Value,
                FullName = fullName,
                Email = email,
                StudentNumber = await NewStudentNumberAsync(token),
                StudyPlanId = plan.Id,
                CurrentSemesterNumber = 1,
                Gpa = null,
                CreatedAtUtc = clock.UtcNow
            }, token);
            await uow.SaveChangesAsync(token);
            return true;
        }, ct);

        return new MessageResponse("Account created. Log in to continue.");
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new LoginValidator(), request);
        var user = await identity.FindByEmailAsync(Normalize(request.Email), ct)
                   ?? throw new AuthenticationFailedException("INVALID_CREDENTIALS", InvalidCredentials);

        var check = await identity.CheckPasswordAsync(user.Id, request.Password, ct);
        if (check == PasswordCheckResult.LockedOut)
            throw new AuthenticationFailedException("ACCOUNT_LOCKED", "Too many failed attempts. Try again in 15 minutes or reset your password.");
        if (check != PasswordCheckResult.Success)
            throw new AuthenticationFailedException("INVALID_CREDENTIALS", InvalidCredentials);

        // The staff page accepts only admins and the student page only students (same answer as a wrong password).
        var expectedRole = request.Portal == "staff" ? Roles.Admin : Roles.Student;
        if (request.Portal is not null && user.Role != expectedRole)
            throw new AuthenticationFailedException("INVALID_CREDENTIALS", InvalidCredentials);

        var stamp = await identity.GetSecurityStampAsync(user.Id, ct);
        var token = tokens.CreateAccessToken(user, stamp);
        return new LoginResponse(token.Token, "Bearer", token.ExpiresAtUtc, ToDto(user));
    }

    public Task LogoutAsync(string jti, DateTime tokenExpiresAtUtc, CancellationToken ct = default) =>
        tokens.RevokeAsync(jti, tokenExpiresAtUtc, ct);

    public async Task<UserDto> GetCurrentUserAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await identity.FindByIdAsync(userId, ct) ?? throw new NotFoundException("Account not found.");
        return ToDto(user);
    }

    public async Task<UserDto> CreateAdminAsync(CreateAdminRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new CreateAdminValidator(), request);
        var email = Normalize(request.Email);
        if (await identity.FindByEmailAsync(email, ct) is not null)
            throw new ConflictException("EMAIL_TAKEN", "An account with this email already exists.");
        var created = await identity.CreateUserAsync(email, request.Password, request.FullName.Trim(), Roles.Admin, ct);
        if (!created.Succeeded || created.UserId is null)
            throw new RequestValidationException(new Dictionary<string, string[]> { ["password"] = created.Errors.ToArray() });
        return new UserDto(created.UserId.Value, request.FullName.Trim(), email, Roles.Admin);
    }

    internal static string Normalize(string email) => email.Trim().ToLowerInvariant();

    private static UserDto ToDto(AuthUser u) => new(u.Id, u.FullName, u.Email, u.Role);

    private async Task<string> NewStudentNumberAsync(CancellationToken ct)
    {
        for (var i = 0; i < 10; i++)
        {
            var candidate = $"{clock.UtcNow.Year}{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";
            if (!await students.StudentNumberExistsAsync(candidate, ct)) return candidate;
        }
        throw new ConflictException("STUDENT_NUMBER_UNAVAILABLE", "Could not allocate a student number. Try again.");
    }
}
