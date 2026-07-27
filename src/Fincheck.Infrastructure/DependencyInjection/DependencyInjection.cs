using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Infrastructure.AI;
using Fincheck.Infrastructure.Banking;
using Fincheck.Infrastructure.Documents;
using Fincheck.Infrastructure.Email;
using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Jobs;
using Fincheck.Infrastructure.Options;
using Fincheck.Infrastructure.Payments;
using Fincheck.Infrastructure.Persistence;
using Fincheck.Infrastructure.Persistence.Repositories;
using Fincheck.Infrastructure.Reports;
using Fincheck.Infrastructure.Security;
using Fincheck.Infrastructure.Seed;
using Fincheck.Infrastructure.Tenancy;
using Fincheck.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fincheck.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IntegrationOptions>(configuration.GetSection(IntegrationOptions.SectionName));
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        services.Configure<EnableBankingOptions>(configuration.GetSection(EnableBankingOptions.SectionName));
        services.Configure<MollieOptions>(configuration.GetSection(MollieOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));

        var connectionString = configuration.GetConnectionString("DefaultConnection")
                               ?? "Data Source=fincheck.db";
        var useSqlite = configuration.GetValue("Database:UseSqlite", false)
                        || connectionString.Contains("Data Source=", StringComparison.OrdinalIgnoreCase)
                        || connectionString.Contains("Filename=", StringComparison.OrdinalIgnoreCase);

        // Ensure absolute SQLite path so all hosts share the same database file.
        if (useSqlite && !Path.IsPathRooted(connectionString.Replace("Data Source=", "", StringComparison.OrdinalIgnoreCase)
                .Replace("DataSource=", "", StringComparison.OrdinalIgnoreCase)
                .Split(';')[0].Trim()))
        {
            var contentRoot = configuration["ContentRoot"] 
                ?? Directory.GetCurrentDirectory();
            var file = connectionString
                .Replace("DataSource=", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Data Source=", "", StringComparison.OrdinalIgnoreCase)
                .Split(';')[0].Trim();
            var absolute = Path.GetFullPath(Path.Combine(contentRoot, file));
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            connectionString = $"Data Source={absolute};Cache=Shared";
        }

        services.AddDbContext<FincheckDbContext>(options =>
        {
            if (useSqlite)
                options.UseSqlite(connectionString);
            else
                options.UseNpgsql(connectionString);

            // EF Core 9 can flag non-deterministic model diffs (value converters / Identity).
            options.ConfigureWarnings(w =>
                w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
        });

        services.AddHttpContextAccessor();
        services.AddScoped<IClock, SystemClock>();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantResolver, NullTenantResolver>();
        services.AddScoped<ICurrentUser, CurrentUserService>();
        services.AddScoped<IMembershipResolver, MembershipResolver>();
        services.AddScoped<IAuthorizationService, PermissionAuthorizationService>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ITenantProvisioning, TenantProvisioning>();
        services.AddSingleton<TenantSchemaResolver>();

        services.AddScoped<TenantRepository>();
        services.AddScoped<ITenantRepository>(sp => sp.GetRequiredService<TenantRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<TenantRepository>());

        services.AddScoped<MembershipRepository>();
        services.AddScoped<IMembershipRepository>(sp => sp.GetRequiredService<MembershipRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<MembershipRepository>());

        services.AddScoped<RoleRepository>();
        services.AddScoped<IRoleRepository>(sp => sp.GetRequiredService<RoleRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<RoleRepository>());

        services.AddScoped<BankConnectionRepository>();
        services.AddScoped<IBankConnectionRepository>(sp => sp.GetRequiredService<BankConnectionRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<BankConnectionRepository>());

        services.AddScoped<BankAccountRepository>();
        services.AddScoped<IBankAccountRepository>(sp => sp.GetRequiredService<BankAccountRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<BankAccountRepository>());

        services.AddScoped<BankTransactionRepository>();
        services.AddScoped<IBankTransactionRepository>(sp => sp.GetRequiredService<BankTransactionRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<BankTransactionRepository>());

        services.AddScoped<CategoryRepository>();
        services.AddScoped<ICategoryRepository>(sp => sp.GetRequiredService<CategoryRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<CategoryRepository>());

        services.AddScoped<SupplierRepository>();
        services.AddScoped<ISupplierRepository>(sp => sp.GetRequiredService<SupplierRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<SupplierRepository>());

        services.AddScoped<InvoiceRepository>();
        services.AddScoped<IInvoiceRepository>(sp => sp.GetRequiredService<InvoiceRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<InvoiceRepository>());

        services.AddScoped<DocumentRepository>();
        services.AddScoped<IDocumentRepository>(sp => sp.GetRequiredService<DocumentRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<DocumentRepository>());

        services.AddScoped<IAiInsightRepository, AiInsightRepository>();

        services.AddScoped<AlertRuleRepository>();
        services.AddScoped<IAlertRuleRepository>(sp => sp.GetRequiredService<AlertRuleRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<AlertRuleRepository>());

        services.AddScoped<AlertRepository>();
        services.AddScoped<IAlertRepository>(sp => sp.GetRequiredService<AlertRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<AlertRepository>());

        services.AddScoped<ICashFlowForecastRepository, CashFlowForecastRepository>();

        services.AddScoped<EmailIngestionLogRepository>();
        services.AddScoped<IEmailIngestionLogRepository>(sp => sp.GetRequiredService<EmailIngestionLogRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<EmailIngestionLogRepository>());

        services.AddScoped<IAccessAuditLogRepository, AccessAuditLogRepository>();

        var useDemo = configuration.GetValue("Integrations:UseDemoProviders", true);
        var aiOptions = configuration.GetSection(AiOptions.SectionName).Get<AiOptions>() ?? new AiOptions();
        var bankOptions = configuration.GetSection(EnableBankingOptions.SectionName).Get<EnableBankingOptions>() ?? new EnableBankingOptions();
        var mollieOptions = configuration.GetSection(MollieOptions.SectionName).Get<MollieOptions>() ?? new MollieOptions();
        var emailOptions = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();

        var demoBank = useDemo || bankOptions.UseDemo;
        var demoAi = useDemo || aiOptions.UseDemo;
        var demoMollie = useDemo || mollieOptions.UseDemo;
        var demoEmail = useDemo || emailOptions.UseDemo;

        if (demoBank)
            services.AddScoped<IBankAggregator, DemoBankAggregator>();
        else
            services.AddHttpClient<IBankAggregator, EnableBankingAggregator>();

        services.AddScoped<DemoAiInsightGenerator>();
        services.AddScoped<DemoCategorizer>();
        if (demoAi)
        {
            services.AddScoped<IAiInsightGenerator>(sp => sp.GetRequiredService<DemoAiInsightGenerator>());
            services.AddScoped<ICategorizer>(sp => sp.GetRequiredService<DemoCategorizer>());
        }
        else
        {
            services.AddHttpClient<OllamaInsightGenerator>();
            services.AddScoped<IAiInsightGenerator>(sp => sp.GetRequiredService<OllamaInsightGenerator>());
            services.AddScoped<ICategorizer, DemoCategorizer>();
        }

        services.AddScoped<DemoEmailConnector>();
        services.AddScoped<GmailEmailConnector>();
        services.AddScoped<OutlookEmailConnector>();
        services.AddScoped<ImapEmailConnector>();
        services.AddScoped<IEmailConnector>(sp =>
        {
            if (demoEmail)
                return sp.GetRequiredService<DemoEmailConnector>();

            return emailOptions.Provider.ToLowerInvariant() switch
            {
                "gmail" => sp.GetRequiredService<GmailEmailConnector>(),
                "outlook" => sp.GetRequiredService<OutlookEmailConnector>(),
                "imap" => sp.GetRequiredService<ImapEmailConnector>(),
                _ => sp.GetRequiredService<DemoEmailConnector>()
            };
        });

        if (demoEmail)
            services.AddScoped<IEmailSender, LoggingEmailSender>();
        else
            services.AddScoped<IEmailSender, SmtpEmailSender>();

        services.AddScoped<IPdfTextExtractor, PdfTextExtractor>();
        services.AddScoped<IDocumentParser, DemoDocumentParser>();
        services.AddScoped<IDocumentNormalizer, DocumentNormalizer>();
        services.AddScoped<IReviewQueue, ReviewQueue>();
        services.AddScoped<IReportExporter, ReportExporter>();

        services.AddScoped<DemoSubscriptionGateway>();
        if (demoMollie)
            services.AddScoped<ISubscriptionGateway>(sp => sp.GetRequiredService<DemoSubscriptionGateway>());
        else
        {
            services.AddHttpClient<MollieSubscriptionGateway>();
            services.AddScoped<ISubscriptionGateway>(sp => sp.GetRequiredService<MollieSubscriptionGateway>());
        }

        services.AddHostedService<BankSyncBackgroundService>();
        services.AddHostedService<WeeklyBriefingBackgroundService>();
        services.AddHostedService<EmailIngestionBackgroundService>();
        services.AddHostedService<AlertEvaluationBackgroundService>();

        services.AddSingleton<DemoDataSeeder>();

        return services;
    }
}
