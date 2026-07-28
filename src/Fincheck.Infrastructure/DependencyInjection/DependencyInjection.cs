using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Infrastructure.AI;
using Fincheck.Infrastructure.Banking;
using Fincheck.Infrastructure.Documents;
using Fincheck.Infrastructure.Email;
using Fincheck.Infrastructure.Fx;
using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Jobs;
using Fincheck.Infrastructure.Options;
using Fincheck.Infrastructure.Payments;
using Fincheck.Infrastructure.Persistence;
using Fincheck.Infrastructure.Persistence.Repositories;
using Fincheck.Infrastructure.Push;
using Fincheck.Infrastructure.Reports;
using Fincheck.Infrastructure.Security;
using Fincheck.Infrastructure.Seed;
using Fincheck.Infrastructure.Tenancy;
using Fincheck.Infrastructure.Time;
using Fincheck.Infrastructure.Enrichment;
using Fincheck.Infrastructure.Validation;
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
        services.Configure<DocumentsOptions>(configuration.GetSection(DocumentsOptions.SectionName));
        services.Configure<FxOptions>(configuration.GetSection(FxOptions.SectionName));
        services.Configure<PushOptions>(configuration.GetSection(PushOptions.SectionName));
        services.AddHttpClient();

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

        services.AddDbContext<FincheckDbContext>((sp, options) =>
        {
            if (useSqlite)
                options.UseSqlite(connectionString);
            else
                options.UseNpgsql(connectionString);

            // EF Core 9 can flag non-deterministic model diffs (value converters / Identity).
            options.ConfigureWarnings(w =>
                w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));

            options.AddInterceptors(sp.GetRequiredService<TenantSchemaInterceptor>());
        });

        services.AddHttpContextAccessor();
        services.AddScoped<IDbWorkSerializer, CircuitDbWorkSerializer>();
        services.AddScoped<IClock, SystemClock>();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantSchemaInterceptor>();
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

        services.AddScoped<CompanyRepository>();
        services.AddScoped<ICompanyRepository>(sp => sp.GetRequiredService<CompanyRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<CompanyRepository>());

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

        services.AddScoped<CategorizationRuleRepository>();
        services.AddScoped<ICategorizationRuleRepository>(sp => sp.GetRequiredService<CategorizationRuleRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<CategorizationRuleRepository>());

        services.AddScoped<SupplierRepository>();
        services.AddScoped<ISupplierRepository>(sp => sp.GetRequiredService<SupplierRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<SupplierRepository>());

        services.AddScoped<InvoiceRepository>();
        services.AddScoped<IInvoiceRepository>(sp => sp.GetRequiredService<InvoiceRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<InvoiceRepository>());

        services.AddScoped<DocumentRepository>();
        services.AddScoped<IDocumentRepository>(sp => sp.GetRequiredService<DocumentRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<DocumentRepository>());

        services.AddScoped<AiInsightRepository>();
        services.AddScoped<IAiInsightRepository>(sp => sp.GetRequiredService<AiInsightRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<AiInsightRepository>());

        services.AddScoped<AlertRuleRepository>();
        services.AddScoped<IAlertRuleRepository>(sp => sp.GetRequiredService<AlertRuleRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<AlertRuleRepository>());

        services.AddScoped<AlertRepository>();
        services.AddScoped<IAlertRepository>(sp => sp.GetRequiredService<AlertRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<AlertRepository>());

        services.AddScoped<PushSubscriptionRepository>();
        services.AddScoped<IPushSubscriptionRepository>(sp => sp.GetRequiredService<PushSubscriptionRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<PushSubscriptionRepository>());

        services.AddScoped<ICashFlowForecastRepository, CashFlowForecastRepository>();

        services.AddScoped<EmailIngestionLogRepository>();
        services.AddScoped<IEmailIngestionLogRepository>(sp => sp.GetRequiredService<EmailIngestionLogRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<EmailIngestionLogRepository>());

        services.AddScoped<IAccessAuditLogRepository, AccessAuditLogRepository>();

        services.AddScoped<ApiKeyRepository>();
        services.AddScoped<IApiKeyRepository>(sp => sp.GetRequiredService<ApiKeyRepository>());
        services.AddScoped<IChangeSync>(sp => sp.GetRequiredService<ApiKeyRepository>());

        var aiOptions = configuration.GetSection(AiOptions.SectionName).Get<AiOptions>() ?? new AiOptions();
        var bankOptions = configuration.GetSection(EnableBankingOptions.SectionName).Get<EnableBankingOptions>() ?? new EnableBankingOptions();
        var mollieOptions = configuration.GetSection(MollieOptions.SectionName).Get<MollieOptions>() ?? new MollieOptions();
        var emailOptions = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();
        var fxOptions = configuration.GetSection(FxOptions.SectionName).Get<FxOptions>() ?? new FxOptions();
        var pushOptions = configuration.GetSection(PushOptions.SectionName).Get<PushOptions>() ?? new PushOptions();

        // Resolve by credentials/keys (not only global Integrations:UseDemoProviders).
        // ApplicationId present → real Enable Banking unless EnableBanking:UseDemo is true.
        var demoBank = bankOptions.UseDemo || string.IsNullOrWhiteSpace(bankOptions.ApplicationId);
        // AI is controlled by Ai:UseDemo so a remote Ollama server can be used while other adapters stay in demo.
        var demoAi = aiOptions.UseDemo;
        var demoMollie = mollieOptions.UseDemo || string.IsNullOrWhiteSpace(mollieOptions.ApiKey);
        var demoFx = fxOptions.UseDemo;
        var provider = emailOptions.Provider?.Trim() ?? "Demo";
        var demoEmail = emailOptions.UseDemo
            || string.Equals(provider, "Demo", StringComparison.OrdinalIgnoreCase)
            || (string.Equals(provider, "imap", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(emailOptions.ImapUser));

        services.AddScoped<DemoBankAggregator>();
        if (demoBank)
            services.AddScoped<IBankAggregator>(sp => sp.GetRequiredService<DemoBankAggregator>());
        else
            services.AddHttpClient<IBankAggregator, EnableBankingAggregator>();
        services.AddScoped<DemoAiInsightGenerator>();
        services.AddScoped<DemoCategorizer>();
        services.AddScoped<DemoFinancialChat>();
        services.AddScoped<PassthroughInsightNarrator>();
        if (demoAi)
        {
            services.AddScoped<IAiInsightGenerator>(sp => sp.GetRequiredService<DemoAiInsightGenerator>());
            services.AddScoped<ICategorizer>(sp => sp.GetRequiredService<DemoCategorizer>());
            services.AddScoped<IFinancialChat>(sp => sp.GetRequiredService<DemoFinancialChat>());
            services.AddScoped<IInsightNarrator>(sp => sp.GetRequiredService<PassthroughInsightNarrator>());
        }
        else
        {
            services.AddHttpClient<OllamaInsightGenerator>();
            services.AddScoped<IAiInsightGenerator>(sp => sp.GetRequiredService<OllamaInsightGenerator>());
            services.AddHttpClient<OllamaCategorizer>();
            services.AddScoped<ICategorizer>(sp => sp.GetRequiredService<OllamaCategorizer>());
            services.AddHttpClient<OllamaFinancialChat>();
            services.AddScoped<IFinancialChat>(sp => sp.GetRequiredService<OllamaFinancialChat>());
            services.AddHttpClient<OllamaInsightNarrator>();
            services.AddScoped<IInsightNarrator>(sp => sp.GetRequiredService<OllamaInsightNarrator>());
        }

        services.AddSingleton<DemoFxRateProvider>();
        if (demoFx)
            services.AddScoped<IFxRateProvider>(sp => sp.GetRequiredService<DemoFxRateProvider>());
        else
            services.AddHttpClient<IFxRateProvider, EcbHttpFxRateProvider>();

        services.AddScoped<IIngestionMailbox, ConfiguredIngestionMailbox>();

        services.AddScoped<DemoEmailConnector>();
        services.AddScoped<GmailEmailConnector>();
        services.AddScoped<OutlookEmailConnector>();
        services.AddScoped<ImapEmailConnector>();
        services.AddScoped<IEmailConnector>(sp =>
        {
            if (demoEmail)
                return sp.GetRequiredService<DemoEmailConnector>();

            return provider.ToLowerInvariant() switch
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
        services.AddScoped<DemoDocumentParser>();
        services.AddScoped<DemoBankStatementParser>();
        if (demoAi)
        {
            services.AddScoped<IDocumentParser>(sp => sp.GetRequiredService<DemoDocumentParser>());
            services.AddScoped<IBankStatementParser>(sp => sp.GetRequiredService<DemoBankStatementParser>());
        }
        else
        {
            services.AddHttpClient<OllamaDocumentParser>();
            services.AddScoped<IDocumentParser>(sp => sp.GetRequiredService<OllamaDocumentParser>());
            services.AddHttpClient<OllamaBankStatementParser>();
            services.AddScoped<IBankStatementParser>(sp => sp.GetRequiredService<OllamaBankStatementParser>());
        }
        services.AddScoped<IDocumentNormalizer, DocumentNormalizer>();
        services.AddScoped<IReviewQueue, ReviewQueue>();
        services.AddSingleton<IDocumentBlobStore, LocalDocumentBlobStore>();
        services.AddScoped<IReportExporter, ReportExporter>();

        services.AddScoped<DemoNifValidator>();
        services.AddHttpClient<HttpAtNifValidator>();
        if (demoAi)
            services.AddScoped<INifValidator>(sp => sp.GetRequiredService<DemoNifValidator>());
        else
            services.AddScoped<INifValidator>(sp => sp.GetRequiredService<HttpAtNifValidator>());

        var integrationOptions = configuration.GetSection(IntegrationOptions.SectionName).Get<IntegrationOptions>()
            ?? new IntegrationOptions();
        var documentsOptions = configuration.GetSection(DocumentsOptions.SectionName).Get<DocumentsOptions>()
            ?? new DocumentsOptions();
        var demoSupplierEnrichment = integrationOptions.UseDemoProviders || documentsOptions.UseDemoEnrichment;

        services.AddScoped<DemoSupplierEnricher>();
        services.AddHttpClient<HttpSupplierEnricher>();
        if (demoSupplierEnrichment)
            services.AddScoped<ISupplierEnricher>(sp => sp.GetRequiredService<DemoSupplierEnricher>());
        else
            services.AddScoped<ISupplierEnricher>(sp => sp.GetRequiredService<HttpSupplierEnricher>());

        services.AddScoped<IActionAuditWriter, ActionAuditWriter>();

        services.AddScoped<DemoSubscriptionGateway>();
        services.AddHttpClient<MollieSubscriptionGateway>();
        if (demoMollie)
            services.AddScoped<ISubscriptionGateway>(sp => sp.GetRequiredService<DemoSubscriptionGateway>());
        else
            services.AddScoped<ISubscriptionGateway>(sp => sp.GetRequiredService<MollieSubscriptionGateway>());

        services.AddScoped<DemoPushNotifier>();
        services.AddScoped<WebPushNotifier>();
        if (pushOptions.UseDemo)
            services.AddScoped<IPushNotifier>(sp => sp.GetRequiredService<DemoPushNotifier>());
        else
            services.AddScoped<IPushNotifier>(sp => sp.GetRequiredService<WebPushNotifier>());

        services.AddHostedService<BankSyncBackgroundService>();
        services.AddHostedService<WeeklyBriefingBackgroundService>();
        services.AddHostedService<EmailIngestionBackgroundService>();
        services.AddHostedService<AlertEvaluationBackgroundService>();

        services.AddSingleton<DemoDataSeeder>();

        return services;
    }
}
