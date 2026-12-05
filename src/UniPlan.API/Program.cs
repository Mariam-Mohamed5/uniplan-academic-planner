using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using UniPlan.API.Common;
using UniPlan.API.Middleware;
using UniPlan.Application;
using UniPlan.Infrastructure;
using UniPlan.Infrastructure.Persistence.Seeding;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration);

// Secure by default: every endpoint needs a valid token unless marked [AllowAnonymous].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never)
    .UseUniPlanValidationResponses();

builder.Services.AddUniPlanRateLimiting(builder.Configuration);
builder.Services.AddUniPlanCors(builder.Configuration);
builder.Services.AddUniPlanSwagger();
builder.Services.AddUniPlanForwardedHeaders(builder.Configuration);
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseSecurityHeaders();
app.UseCors("Frontend"); // before the error handler, so error responses keep their CORS headers
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Swagger:Enabled", false))
{
    app.UseSwagger();
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/swagger/v1/swagger.json", "UniPlan API v1");
        o.DocumentTitle = "UniPlan API";
    });
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
if (app.Configuration.GetValue("Https:Redirect", false))
{
    app.UseHttpsRedirection();
}

// For JSON 401/403 bodies instead of empty responses.
app.UseStatusCodePages(async ctx =>
{
    var res = ctx.HttpContext.Response;
    if (res.StatusCode is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden && !res.HasStarted && res.ContentLength is null)
    {
        var (code, message) = res.StatusCode == StatusCodes.Status401Unauthorized
            ? ("UNAUTHORIZED", "Log in to continue. Your session may have expired.")
            : ("FORBIDDEN", "You do not have permission for this action.");
        await ExceptionHandlingMiddleware.WriteAsync(ctx.HttpContext, res.StatusCode, new ApiError(code, message));
    }
});

app.UseFrontendFiles();   // http://localhost:5080 opens the UniPlan site (Development)
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

if (app.Configuration.GetValue("Seed:RunOnStartup", true))
{
    await DbSeeder.RunAsync(app.Services);
}

app.Run();

/// <summary>Exposed for integration tests (WebApplicationFactory).</summary>
public partial class Program
{
}
