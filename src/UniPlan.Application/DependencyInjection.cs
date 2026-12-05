using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UniPlan.Application.Academic;
using UniPlan.Application.Common;
using UniPlan.Application.Services;
using UniPlan.Application.Services.Admin;

namespace UniPlan.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PasswordResetOptions>(configuration.GetSection(PasswordResetOptions.SectionName));

        services.AddScoped<SnapshotLoader>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.AddScoped<IStudentAcademicService, StudentAcademicService>();
        services.AddScoped<ICourseCatalogService, CourseCatalogService>();
        services.AddScoped<IRegistrationService, RegistrationService>();
        services.AddScoped<IScheduleService, ScheduleService>();
        services.AddScoped<IAdminCourseService, AdminCourseService>();
        services.AddScoped<IAdminSectionService, AdminSectionService>();
        services.AddScoped<IAdminSettingsService, AdminSettingsService>();
        services.AddScoped<IAdminStudentService, AdminStudentService>();
        return services;
    }
}
