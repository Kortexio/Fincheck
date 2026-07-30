using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Identity;
using Fincheck.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fincheck.Infrastructure.Seed;

public sealed class DemoDataSeeder
{
    private readonly IServiceProvider _services;
    private readonly ILogger<DemoDataSeeder> _logger;

    public DemoDataSeeder(IServiceProvider services, ILogger<DemoDataSeeder> logger)
    {
        _services = services;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        using var scope = _services.CreateScope();
        var sp = scope.ServiceProvider;
        var configuration = sp.GetRequiredService<IConfiguration>();

        var db = sp.GetRequiredService<FincheckDbContext>();
        // Dev convenience: wipe all app data (remote Postgres often cannot DROP DATABASE).
        if (configuration.GetValue("Integrations:ResetDatabaseOnStartup", false))
        {
            _logger.LogWarning("Integrations:ResetDatabaseOnStartup=true — wiping application data.");
            try
            {
                await WipeAllDataAsync(db, ct);
            }
            catch (Exception ex) when (IsMissingDatabase(ex))
            {
                _logger.LogWarning(ex, "Database missing after wipe/delete; will recreate via migrate.");
            }
        }

        await EnsurePostgresDatabaseExistsAsync(configuration, ct);
        await db.Database.MigrateAsync(ct);

        var provisioningEarly = sp.GetRequiredService<ITenantProvisioning>();
        await provisioningEarly.EnsureCompaniesInTenantSchemasAsync(ct);
        await provisioningEarly.EnsureBankAccountSwiftColumnAsync(ct);
        await provisioningEarly.EnsureAiInsightQualityColumnsAsync(ct);
        await provisioningEarly.EnsureGenerateInsightsPermissionAsync(ct);
        await provisioningEarly.EnsureBankAccountExternalAccountIdColumnAsync(ct);
        await provisioningEarly.EnsureDocumentStorageColumnsAsync(ct);
        await provisioningEarly.EnsureCompanyEntityTypeColumnAsync(ct);
        var allowMultiple = configuration.GetValue("Tenancy:AllowMultipleEntitiesPerUser", true);
        await provisioningEarly.SyncMembershipOneEntityPerUserIndexAsync(allowMultiple, ct);

        // Explicit flag only — Development no longer forces demo seed.
        var seedDemo = configuration.GetValue("Integrations:SeedDemoData", false);
        var ensureDemoAccount = configuration.GetValue("Integrations:EnsureDemoAccount", false);
        if (!seedDemo && !ensureDemoAccount)
        {
            _logger.LogInformation("Database migrated. Demo seed skipped (Integrations:SeedDemoData=false).");
            return;
        }

        if (await db.Tenants.AnyAsync(ct))
        {
            if (ensureDemoAccount || seedDemo)
                await EnsureDemoAccountAsync(sp, ct);
            else
                _logger.LogInformation("Demo data already present; skipping seed.");
            return;
        }

        if (!seedDemo)
        {
            // Só conta demo pedida, sem dataset completo — cria tenant mínimo.
            await EnsureDemoAccountAsync(sp, ct);
            return;
        }

        var provisioning = sp.GetRequiredService<ITenantProvisioning>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var roles = sp.GetRequiredService<IRoleRepository>();
        var memberships = sp.GetRequiredService<IMembershipRepository>();
        var categories = sp.GetRequiredService<ICategoryRepository>();
        var connections = sp.GetRequiredService<IBankConnectionRepository>();
        var accounts = sp.GetRequiredService<IBankAccountRepository>();
        var transactions = sp.GetRequiredService<IBankTransactionRepository>();
        var suppliers = sp.GetRequiredService<ISupplierRepository>();
        var invoices = sp.GetRequiredService<IInvoiceRepository>();
        var uow = sp.GetRequiredService<IUnitOfWork>();
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();

        var schema = provisioning.GenerateSchemaName("Demo PME");
        var tenantResult = Tenant.Create("Demo PME Lda", schema, SubscriptionPlan.Growth);
        if (tenantResult.IsFailure)
            throw new InvalidOperationException(tenantResult.Error.Message);

        var tenant = tenantResult.Value;
        var companyResult = Company.Create(tenant.Id, tenant.Name);
        if (companyResult.IsFailure)
            throw new InvalidOperationException(companyResult.Error.Message);
        var company = companyResult.Value;
        var companySeed = new CompanyProfileSeed(company.Name, Country: "PT", Id: company.Id.Value);
        await tenants.AddAsync(tenant, ct);
        await sp.GetRequiredService<ICompanyRepository>().AddAsync(company, ct);
        await provisioning.ProvisionSchemaAsync(tenant.Id, tenant.SchemaName, companySeed, ct);

        var roleEntities = new List<Role>();
        foreach (var (name, permissions) in SystemRoleSeeder.Definitions)
        {
            var role = Role.Create(tenant.Id, name, permissions, isSystem: true);
            if (role.IsFailure)
                throw new InvalidOperationException(role.Error.Message);
            roleEntities.Add(role.Value);
        }

        await roles.AddRangeAsync(roleEntities, ct);
        var ownerRole = roleEntities.First(r => r.Name == SystemRoleSeeder.Owner);

        const string demoUserId = "11111111-1111-1111-1111-111111111111";
        var demoUser = await userManager.FindByEmailAsync("demo@fincheck.local")
                       ?? await userManager.FindByIdAsync(demoUserId);

        if (demoUser is null)
        {
            demoUser = new ApplicationUser
            {
                Id = demoUserId,
                UserName = "demo@fincheck.local",
                Email = "demo@fincheck.local",
                EmailConfirmed = true,
                DisplayName = "Demo Owner",
                DefaultTenantId = tenant.Id.Value
            };
            var createUser = await userManager.CreateAsync(demoUser, "Demo!23456");
            if (!createUser.Succeeded)
                throw new InvalidOperationException(string.Join("; ", createUser.Errors.Select(e => e.Description)));
        }
        else
        {
            demoUser.DefaultTenantId = tenant.Id.Value;
            demoUser.EmailConfirmed = true;
            await userManager.UpdateAsync(demoUser);
        }

        var email = Domain.ValueObjects.Email.Create(demoUser.Email!).Value;
        var membership = Membership.Invite(tenant.Id, new ExternalUserId(demoUser.Id), email, ownerRole.Id);
        membership.Activate();
        await memberships.AddAsync(membership, ct);

        var categoryNames = new[] { ("Groceries", "#4CAF50"), ("Utilities", "#2196F3"), ("Telecom", "#9C27B0"), ("Transport", "#FF9800"), ("Income", "#009688") };
        var categoryMap = new Dictionary<string, Category>();
        foreach (var (name, color) in categoryNames)
        {
            var cat = Category.Create(tenant.Id, name, color: color).Value;
            await categories.AddAsync(cat, ct);
            categoryMap[name] = cat;
        }

        var connection = BankConnection.CreatePending(tenant.Id, "DemoBank");
        connection.MarkConnected("demo-connection-1");
        connection.MarkSynced(DateTimeOffset.UtcNow);
        await connections.AddAsync(connection, ct);

        var iban = Iban.Create("PT50000201231234567890154").Value;
        var account = BankAccount.Create(
            tenant.Id,
            connection.Id,
            iban,
            "Demo Bank PT",
            Currency.EUR,
            Money.FromSigned(15234.56m, Currency.EUR));
        account.UpdateBalance(Money.FromSigned(15234.56m, Currency.EUR), DateTimeOffset.UtcNow);
        await accounts.AddAsync(account, ct);

        var sampleTx = new[]
        {
            (-42.50m, "Continente Lisboa", "Groceries"),
            (-120.00m, "EDP Comercial", "Utilities"),
            (2500.00m, "Client payment INV-1001", "Income"),
            (-89.90m, "NOS Comunicações", "Telecom"),
            (-15.00m, "Uber Trip", "Transport")
        };

        var i = 1;
        foreach (var (amount, desc, catName) in sampleTx)
        {
            var tx = BankTransaction.Create(
                tenant.Id,
                account.Id,
                Money.FromSigned(amount, Currency.EUR),
                desc,
                DateTimeOffset.UtcNow.AddDays(-i));
            tx.Categorize(categoryMap[catName].Id);
            await transactions.AddAsync(tx, ct);
            i++;
        }

        var supplier = Supplier.Create(tenant.Id, "Demo Lda", Nif.Create("123456789").Value).Value;
        await suppliers.AddAsync(supplier, ct);

        var invoice = Invoice.CreateFromExtraction(
            tenant.Id,
            supplier.Id,
            Money.Create(150m, Currency.EUR).Value,
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(20)));
        await invoices.AddAsync(invoice, ct);

        await uow.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded demo tenant {TenantId} with sample data.", tenant.Id.Value);
    }

    /// <summary>
    /// Garante utilizador demo@fincheck.local / Demo!23456 ligado a um tenant (existente ou Demo PME).
    /// </summary>
    private async Task EnsureDemoAccountAsync(IServiceProvider sp, CancellationToken ct)
    {
        var provisioning = sp.GetRequiredService<ITenantProvisioning>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var roles = sp.GetRequiredService<IRoleRepository>();
        var memberships = sp.GetRequiredService<IMembershipRepository>();
        var uow = sp.GetRequiredService<IUnitOfWork>();
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();

        Tenant? tenant = null;
        var existingTenants = await tenants.ListAsync(ct);
        if (existingTenants.Count > 0)
            tenant = existingTenants[0];

        if (tenant is null)
        {
            var schema = provisioning.GenerateSchemaName("Demo PME");
            var tenantResult = Tenant.Create("Demo PME Lda", schema, SubscriptionPlan.Growth);
            if (tenantResult.IsFailure)
                throw new InvalidOperationException(tenantResult.Error.Message);
            tenant = tenantResult.Value;
            var companyResult = Company.Create(tenant.Id, tenant.Name);
            if (companyResult.IsFailure)
                throw new InvalidOperationException(companyResult.Error.Message);
            var company = companyResult.Value;
            await tenants.AddAsync(tenant, ct);
            await sp.GetRequiredService<ICompanyRepository>().AddAsync(company, ct);
            await provisioning.ProvisionSchemaAsync(
                tenant.Id,
                tenant.SchemaName,
                new CompanyProfileSeed(company.Name, Country: "PT", Id: company.Id.Value),
                ct);
        }
        else
        {
            var companies = sp.GetRequiredService<ICompanyRepository>();
            if (await companies.GetByTenantAsync(tenant.Id, ct) is null)
            {
                var companyResult = Company.Create(tenant.Id, tenant.Name);
                if (companyResult.IsFailure)
                    throw new InvalidOperationException(companyResult.Error.Message);
                await companies.AddAsync(companyResult.Value, ct);
            }
        }

        var roleEntities = (await roles.ListByTenantAsync(tenant.Id, ct)).ToList();
        if (roleEntities.Count == 0)
        {
            foreach (var (name, permissions) in SystemRoleSeeder.Definitions)
            {
                var role = Role.Create(tenant.Id, name, permissions, isSystem: true);
                if (role.IsFailure)
                    throw new InvalidOperationException(role.Error.Message);
                roleEntities.Add(role.Value);
            }
            await roles.AddRangeAsync(roleEntities, ct);
        }

        var ownerRole = roleEntities.FirstOrDefault(r => r.Name == SystemRoleSeeder.Owner)
                        ?? roleEntities[0];

        const string demoUserId = "11111111-1111-1111-1111-111111111111";
        const string demoEmail = "demo@fincheck.local";
        const string demoPassword = "Demo!23456";

        var demoUser = await userManager.FindByEmailAsync(demoEmail)
                       ?? await userManager.FindByIdAsync(demoUserId);

        if (demoUser is null)
        {
            demoUser = new ApplicationUser
            {
                Id = demoUserId,
                UserName = demoEmail,
                Email = demoEmail,
                EmailConfirmed = true,
                DisplayName = "Demo Owner",
                DefaultTenantId = tenant.Id.Value
            };
            var createUser = await userManager.CreateAsync(demoUser, demoPassword);
            if (!createUser.Succeeded)
                throw new InvalidOperationException(string.Join("; ", createUser.Errors.Select(e => e.Description)));
        }
        else
        {
            demoUser.DefaultTenantId = tenant.Id.Value;
            demoUser.EmailConfirmed = true;
            await userManager.UpdateAsync(demoUser);

            // Garante a password conhecida da conta demo.
            var token = await userManager.GeneratePasswordResetTokenAsync(demoUser);
            var reset = await userManager.ResetPasswordAsync(demoUser, token, demoPassword);
            if (!reset.Succeeded)
                throw new InvalidOperationException(string.Join("; ", reset.Errors.Select(e => e.Description)));
        }

        var externalId = new ExternalUserId(demoUser.Id);
        var existing = await memberships.GetByExternalUserAsync(externalId, tenant.Id, ct);
        if (existing is null)
        {
            var email = Domain.ValueObjects.Email.Create(demoEmail).Value;
            var membership = Membership.Invite(tenant.Id, externalId, email, ownerRole.Id);
            membership.Activate();
            await memberships.AddAsync(membership, ct);
        }

        await uow.SaveChangesAsync(ct);
        _logger.LogInformation(
            "Demo account ready: {Email} on tenant {TenantId} ({TenantName}).",
            demoEmail,
            tenant.Id.Value,
            tenant.Name);
    }

    private async Task WipeAllDataAsync(FincheckDbContext db, CancellationToken ct)
    {
        var provider = db.Database.ProviderName ?? string.Empty;
        if (provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            await db.Database.EnsureDeletedAsync(ct);
            _logger.LogWarning("SQLite database deleted.");
            return;
        }

        // Drop cloned tenant schemas (t_...), then truncate public app tables (keep migrations).
#pragma warning disable EF1002
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            DECLARE r RECORD;
            BEGIN
              FOR r IN
                SELECT nspname FROM pg_namespace
                WHERE nspname LIKE 't\_%' ESCAPE '\'
              LOOP
                EXECUTE format('DROP SCHEMA IF EXISTS %I CASCADE', r.nspname);
              END LOOP;
            END $$;
            """,
            ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            TRUNCATE TABLE
              "BankTransactions",
              "BankAccounts",
              "BankConnections",
              "CategorizationRules",
              "Invoices",
              "Documents",
              "Suppliers",
              "Companies",
              "Categories",
              "AiInsights",
              "Alerts",
              "AlertRules",
              "CashFlowForecasts",
              "EmailIngestionLogs",
              "AccessAuditLogs",
              "ApiKeys",
              "OutboxJobs",
              "PushSubscriptions",
              "RolePermissions",
              "Memberships",
              "Roles",
              "Tenants",
              "AspNetUserTokens",
              "AspNetUserRoles",
              "AspNetUserLogins",
              "AspNetUserClaims",
              "AspNetRoleClaims",
              "AspNetUsers",
              "AspNetRoles"
            RESTART IDENTITY CASCADE;
            """,
            ct);
#pragma warning restore EF1002

        _logger.LogWarning("Application data wiped (tenant schemas dropped, tables truncated).");
    }

    private static bool IsMissingDatabase(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException!)
        {
            if (e is PostgresException pg && pg.SqlState == PostgresErrorCodes.InvalidCatalogName)
                return true;
            if (e.Message.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
                && e.Message.Contains("database", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private async Task EnsurePostgresDatabaseExistsAsync(IConfiguration configuration, CancellationToken ct)
    {
        var cs = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(cs) || !cs.Contains("Host=", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            await using var probe = new Npgsql.NpgsqlConnection(cs);
            await probe.OpenAsync(ct);
            return;
        }
        catch (Exception ex) when (IsMissingDatabase(ex))
        {
            _logger.LogWarning("Target database missing — creating it.");
        }

        var builder = new Npgsql.NpgsqlConnectionStringBuilder(cs);
        var dbName = builder.Database;
        if (string.IsNullOrWhiteSpace(dbName))
            return;

        builder.Database = "postgres";
        await using var admin = new Npgsql.NpgsqlConnection(builder.ConnectionString);
        await admin.OpenAsync(ct);
        await using var cmd = admin.CreateCommand();
        cmd.CommandText = $"CREATE DATABASE \"{dbName.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        try
        {
            await cmd.ExecuteNonQueryAsync(ct);
            _logger.LogWarning("Created database {Database}.", dbName);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateDatabase)
        {
            // race / already created
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            _logger.LogError(
                ex,
                "Cannot create database {Database}: permission denied. Create it manually on the Postgres host, then restart.",
                dbName);
            throw;
        }
    }
}
