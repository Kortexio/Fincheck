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
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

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
        var env = sp.GetRequiredService<IHostEnvironment>();
        var configuration = sp.GetRequiredService<IConfiguration>();

        var db = sp.GetRequiredService<FincheckDbContext>();
        // Recreate SQLite schema when converters/migrations change (dev convenience).
        if (configuration.GetValue("Integrations:ResetDatabaseOnStartup", false))
        {
            _logger.LogWarning("Integrations:ResetDatabaseOnStartup=true — deleting database before migrate.");
            await db.Database.EnsureDeletedAsync(ct);
        }

        await db.Database.MigrateAsync(ct);

        var seedDemo = env.IsDevelopment()
            || configuration.GetValue("Integrations:SeedDemoData", false);

        if (!seedDemo)
        {
            _logger.LogInformation("Database migrated. Demo seed skipped (not Development).");
            return;
        }

        if (await db.Tenants.AnyAsync(ct))
        {
            _logger.LogInformation("Demo data already present; skipping seed.");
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
        await provisioning.ProvisionSchemaAsync(tenant.Id, tenant.SchemaName, ct);
        await tenants.AddAsync(tenant, ct);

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
}
