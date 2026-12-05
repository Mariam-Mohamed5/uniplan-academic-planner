using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace UniPlan.Infrastructure.Persistence;

/// <summary>
/// Used only by the "dotnet ef" tools. Reads the same connection string as the API
/// (src/UniPlan.API/appsettings.json + appsettings.Development.json + environment variables),
/// so "dotnet ef database update" targets your real SQL Server. UNIPLAN_DESIGN_CONNECTION overrides it.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<UniPlanDbContext>
{
    public UniPlanDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("UNIPLAN_DESIGN_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection))
        {
            var apiFolder = FindApiFolder();
            var config = new ConfigurationBuilder()
                .SetBasePath(apiFolder ?? Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true)
                .AddJsonFile("appsettings.Development.json", optional: true)
                .AddEnvironmentVariables()
                .Build();
            connection = config.GetConnectionString("DefaultConnection");
        }
        if (string.IsNullOrWhiteSpace(connection))
            connection = @"Server=localhost\SQLEXPRESS;Database=UniPlan;Trusted_Connection=True;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<UniPlanDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(UniPlanDbContext).Assembly.FullName))
            .Options;
        return new UniPlanDbContext(options);
    }

    private static string? FindApiFolder()
    {
        var cwd = Directory.GetCurrentDirectory();
        foreach (var candidate in new[]
                 {
                     cwd,
                     Path.Combine(cwd, "src", "UniPlan.API"),
                     Path.Combine(cwd, "..", "UniPlan.API"),
                     AppContext.BaseDirectory
                 })
        {
            if (File.Exists(Path.Combine(candidate, "appsettings.json"))) return Path.GetFullPath(candidate);
        }
        return null;
    }
}
