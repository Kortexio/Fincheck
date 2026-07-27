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

        var options = new DbContextOptionsBuilder<FincheckDbContext>();
        if (connectionString.Contains("Data Source=", StringComparison.OrdinalIgnoreCase)
            || connectionString.Contains("Filename=", StringComparison.OrdinalIgnoreCase))
            options.UseSqlite(connectionString);
        else
            options.UseNpgsql(connectionString);

        return new FincheckDbContext(options.Options);
    }
}
