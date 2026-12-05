using System.Reflection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using UniPlan.API.Middleware;
using UniPlan.Application.DTOs;

namespace UniPlan.API.Common;

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string Otp = "otp";
}

public static class HostingExtensions
{
    /// <summary>
    /// Development convenience: serves the frontend folder from the API, so http://localhost:5080 shows the site and
    /// the browser talks to the API on the same origin. Turn off with Frontend:ServeFromApi=false.
    /// </summary>
    public static IApplicationBuilder UseFrontendFiles(this WebApplication app)
    {
        if (!app.Configuration.GetValue("Frontend:ServeFromApi", false)) return app;
        var path = app.Configuration["Frontend:Path"];
        if (string.IsNullOrWhiteSpace(path))
        {
            // Look for <repo>/frontend/index.html above the content root (src/UniPlan.API).
            for (var dir = new DirectoryInfo(app.Environment.ContentRootPath); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "frontend");
                if (File.Exists(Path.Combine(candidate, "index.html"))) { path = candidate; break; }
            }
        }
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            app.Logger.LogWarning("Frontend folder not found; set Frontend:Path. The API still works on /api/v1.");
            return app;
        }
        var files = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(Path.GetFullPath(path));
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
        app.Logger.LogInformation("Frontend served from {Path} at /", path);
        return app;
    }

    /// <summary>Per-IP limits: login/sign-up 10 per minute; password-reset endpoints 5 per 15 minutes; everything else 300 per minute.</summary>
    public static IServiceCollection AddUniPlanRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var authPerMinute = config.GetValue("RateLimiting:AuthPerMinute", 10);
        var otpPer15Minutes = config.GetValue("RateLimiting:OtpPer15Minutes", 5);
        var generalPerMinute = config.GetValue("RateLimiting:GeneralPerMinute", 300);

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = (ctx, _) => new ValueTask(ExceptionHandlingMiddleware.WriteAsync(ctx.HttpContext,
                StatusCodes.Status429TooManyRequests, new ApiError("TOO_MANY_REQUESTS", "Too many requests. Wait a moment and try again.")));

            o.AddPolicy(RateLimitPolicies.Auth, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ClientIp(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy(RateLimitPolicies.Otp, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ClientIp(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = otpPer15Minutes, Window = TimeSpan.FromMinutes(15) }));
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitPartition.GetFixedWindowLimiter(
                ClientIp(ctx), _ => new FixedWindowRateLimiterOptions { PermitLimit = generalPerMinute, Window = TimeSpan.FromMinutes(1) }));
        });
        return services;
    }

    private static string ClientIp(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    public static IServiceCollection AddUniPlanCors(this IServiceCollection services, IConfiguration config)
    {
        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        var allowLocalhost = config.GetValue("Cors:AllowAnyLocalhost", false);
        services.AddCors(o => o.AddPolicy("Frontend", p =>
        {
            if (allowLocalhost)
                // Development: any http://localhost:* / 127.0.0.1:* page and pages opened from disk (origin "null").
                p.SetIsOriginAllowed(origin => origin == "null" || origins.Contains(origin, StringComparer.OrdinalIgnoreCase)
                    || (Uri.TryCreate(origin, UriKind.Absolute, out var u) && (u.IsLoopback || u.Host == "localhost")));
            else if (origins.Length > 0)
                p.WithOrigins(origins);
            p.WithMethods("GET", "POST", "PUT", "PATCH", "DELETE").WithHeaders("Authorization", "Content-Type", "Accept-Language")
             .SetPreflightMaxAge(TimeSpan.FromHours(1));
        }));
        return services;
    }

    /// <summary>Model-binding errors (bad JSON, wrong types) use the same error envelope as everything else.</summary>
    public static IMvcBuilder UseUniPlanValidationResponses(this IMvcBuilder mvc) =>
        mvc.ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = ctx =>
        {
            var errors = ctx.ModelState.Where(e => e.Value?.Errors.Count > 0)
                .ToDictionary(
                    e => string.IsNullOrEmpty(e.Key) ? "body" : e.Key.TrimStart('$', '.'),
                    e => e.Value!.Errors.Select(x => string.IsNullOrEmpty(x.ErrorMessage) ? "Invalid value." : x.ErrorMessage).ToArray());
            var body = new ApiErrorResponse(false, new ApiError("VALIDATION_FAILED", "The request is not valid.", null, errors), ctx.HttpContext.TraceIdentifier);
            return new BadRequestObjectResult(body);
        });

    public static IServiceCollection AddUniPlanSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(o =>
        {
            o.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "UniPlan API",
                Version = "v1",
                Description =
                    "Smart Academic Planning and Course Registration System.\n\n" +
                    "1. Call **POST /api/v1/auth/login**, copy `data.accessToken`.\n" +
                    "2. Click **Authorize** and paste the token (without the word Bearer).\n\n" +
                    "Every response uses the envelope `{ success, data, message }`; errors use " +
                    "`{ success: false, error: { code, message, details, errors }, traceId }`.\n\n" +
                    "Roles: endpoints under `/admin` need **Admin**; `/students/me`, `/courses`, `/registrations` and `/schedule` need **Student**."
            });
            o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "JWT access token from /api/v1/auth/login."
            });
            o.OperationFilter<AuthorizeOperationFilter>();
            o.SchemaFilter<ExampleSchemaFilter>();
            foreach (var asm in new[] { Assembly.GetExecutingAssembly(), typeof(LoginRequest).Assembly })
            {
                var xml = Path.Combine(AppContext.BaseDirectory, asm.GetName().Name + ".xml");
                if (File.Exists(xml)) o.IncludeXmlComments(xml, includeControllerXmlComments: true);
            }
        });
        return services;
    }

    /// <summary>
    /// Behind a reverse proxy the client IP (used by rate limiting) comes from X-Forwarded-For.
    /// Only loopback proxies are trusted by default; set ForwardedHeaders:TrustAllProxies=true when the API
    /// is reachable only through the proxy (e.g. the private Docker network).
    /// </summary>
    public static IServiceCollection AddUniPlanForwardedHeaders(this IServiceCollection services, IConfiguration config) =>
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = 1;
            if (config.GetValue("ForwardedHeaders:TrustAllProxies", false))
            {
#if NET10_0_OR_GREATER
                o.KnownIPNetworks.Clear();
#else
                o.KnownNetworks.Clear();
#endif
                o.KnownProxies.Clear();
            }
        });

    /// <summary>Basic security headers for an API that only returns JSON. Added when the response starts, so error responses get them too.</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            ctx.Response.OnStarting(() =>
            {
                var h = ctx.Response.Headers;
                h["X-Content-Type-Options"] = "nosniff";
                h["X-Frame-Options"] = "DENY";
                h["Referrer-Policy"] = "no-referrer";
                if (ctx.Request.Path.StartsWithSegments("/api"))
                    h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
                return Task.CompletedTask;
            });
            await next();
        });
}

/// <summary>Marks secured operations with the Bearer requirement and documents 401/403.</summary>
internal sealed class AuthorizeOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Any()) return;
        var roles = metadata.OfType<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .Select(a => a.Roles).Where(r => !string.IsNullOrEmpty(r)).Distinct().ToList();
        if (roles.Count > 0) operation.Description = $"**Role:** {string.Join(", ", roles)}\n\n{operation.Description}";
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>()
        });
    }
}

/// <summary>Example request bodies shown in Swagger UI.</summary>
internal sealed class ExampleSchemaFilter : ISchemaFilter
{
    private static readonly Dictionary<Type, Func<IOpenApiAny>> Examples = new()
    {
        [typeof(LoginRequest)] = () => Obj(("email", "nour@uni.edu"), ("password", "Student@2026"), ("portal", "student")),
        [typeof(RegisterStudentRequest)] = () => Obj(("fullName", "Omar Hassan"), ("email", "omar@uni.edu"), ("password", "Student@2026"), ("confirmPassword", "Student@2026")),
        [typeof(ForgotPasswordRequest)] = () => Obj(("email", "nour@uni.edu")),
        [typeof(VerifyOtpRequest)] = () => Obj(("email", "nour@uni.edu"), ("otp", "482913")),
        [typeof(ResetPasswordRequest)] = () => Obj(("email", "nour@uni.edu"), ("resetToken", "token-from-verify-otp"), ("newPassword", "NewPass2026"), ("confirmPassword", "NewPass2026")),
        [typeof(RegisterCourseRequest)] = () => new OpenApiObject { ["sectionId"] = new OpenApiInteger(51) },
        [typeof(MeetingDto)] = () => Obj(("day", "Sun"), ("start", "08:00"), ("end", "10:00")),
        [typeof(CourseUpsertRequest)] = () => new OpenApiObject
        {
            ["code"] = new OpenApiString("CS470"), ["title"] = new OpenApiString("Cloud Computing"),
            ["creditHours"] = new OpenApiInteger(3), ["planSemester"] = new OpenApiInteger(7),
            ["inPlan"] = new OpenApiBoolean(true), ["isActive"] = new OpenApiBoolean(true),
            ["prerequisites"] = new OpenApiArray { new OpenApiString("CS337") }
        },
        [typeof(CreditRuleDto)] = () => new OpenApiObject
        {
            ["minGpa"] = new OpenApiDouble(1.5), ["minInclusive"] = new OpenApiBoolean(true),
            ["maxGpa"] = new OpenApiDouble(2.0), ["maxInclusive"] = new OpenApiBoolean(true),
            ["maxCreditHours"] = new OpenApiInteger(15)
        }
    };

    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (Examples.TryGetValue(context.Type, out var make)) schema.Example = make();
    }

    private static OpenApiObject Obj(params (string Key, string Value)[] values)
    {
        var o = new OpenApiObject();
        foreach (var (k, v) in values) o[k] = new OpenApiString(v);
        return o;
    }
}
