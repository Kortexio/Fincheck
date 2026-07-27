using Fincheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Fincheck.Infrastructure.Persistence;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<FincheckDbContext>
{
    public FincheckDbContext CreateDbContext(string[] args)
    {
        var basePath = Directory.GetCurrentDirectory();
        var webPath = Path.GetFullPath(Path.Combine(basePath, "..", "Fincheck.Web"));
        if (!Directory.Exists(webPath))
            webPath = Path.GetFullPath(Path.Combine(basePath, "..", "..", "src", "Fincheck.Web"));

        var config = new ConfigurationBuilder()
            .SetBasePath(Directory.Exists(webPath) ? webPath : basePath)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = config.GetConnectionString("DefaultConnection")
                               ?? "Data Source=fincheck-design.db";
        var useSqlite = config.GetValue("Database:UseSqlite", false)
                        || connectionString.Contains("Data Source=", StringComparison.OrdinalIgnoreCase)
                        || connectionString.Contains("DataSource=", StringComparison.OrdinalIgnoreCase)
                        || connectionString.Contains("Filename=", StringComparison.OrdinalIgnoreCase);

        var options = new DbContextOptionsBuilder<FincheckDbContext>();
        if (useSqlite)
            options.UseSqlite(connectionString);
        else
            options.UseNpgsql(connectionString);

        options.ConfigureWarnings(w =>
            w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));

        return new FincheckDbContext(options.Options);
    }
}
