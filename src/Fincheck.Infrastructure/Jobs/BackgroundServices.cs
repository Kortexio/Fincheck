using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fincheck.Infrastructure.Jobs;

public sealed class BankSyncBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BankSyncBackgroundService> _logger;

    public BankSyncBackgroundService(IServiceScopeFactory scopeFactory, ILogger<BankSyncBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Bank sync job failed.");
            }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var connections = scope.ServiceProvider.GetRequiredService<IBankConnectionRepository>();
        var accounts = scope.ServiceProvider.GetRequiredService<IBankAccountRepository>();
        var transactions = scope.ServiceProvider.GetRequiredService<IBankTransactionRepository>();
        var aggregator = scope.ServiceProvider.GetRequiredService<IBankAggregator>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();

        foreach (var tenant in await tenants.ListAsync(ct))
        {
            if (tenant.Status != TenantStatus.Active)
                continue;

            tenantContext.SetTenant(tenant.Id, tenant.SchemaName);
            var conns = await connections.ListByTenantAsync(tenant.Id, ct);
            foreach (var conn in conns.Where(c => c.Status == BankConnectionStatus.Connected))
            {
                var sync = await aggregator.SyncAsync(conn.Id, ct);
                var existingAccounts = await accounts.ListByTenantAsync(tenant.Id, ct);

                foreach (var synced in sync.Accounts)
                {
                    var match = existingAccounts.FirstOrDefault(a =>
                        string.Equals(a.Iban.Value, synced.Iban, StringComparison.OrdinalIgnoreCase));
                    if (match is not null)
                        match.UpdateBalance(Money.FromSigned(synced.Balance, synced.Currency), clock.UtcNow);
                }

                foreach (var tx in sync.Transactions)
                {
                    var account = existingAccounts.FirstOrDefault(a => a.Id == tx.BankAccountId)
                                  ?? existingAccounts.FirstOrDefault();
                    if (account is null)
                        continue;

                    await transactions.AddAsync(
                        BankTransaction.Create(
                            tenant.Id,
                            account.Id,
                            Money.FromSigned(tx.Amount, tx.Currency),
                            tx.Description,
                            tx.BookedAt),
                        ct);
                }

                conn.MarkSynced(clock.UtcNow);
            }

            await uow.SaveChangesAsync(ct);
        }
    }
}

public sealed class WeeklyBriefingBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WeeklyBriefingBackgroundService> _logger;

    public WeeklyBriefingBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<WeeklyBriefingBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Weekly briefing job failed.");
            }

            await Task.Delay(TimeSpan.FromDays(7), stoppingToken);
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var ai = scope.ServiceProvider.GetRequiredService<IAiInsightGenerator>();
        var insights = scope.ServiceProvider.GetRequiredService<IAiInsightRepository>();
        var memberships = scope.ServiceProvider.GetRequiredService<IMembershipRepository>();
        var roles = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();

        foreach (var tenant in await tenants.ListAsync(ct))
        {
            if (tenant.Status != TenantStatus.Active)
                continue;

            tenantContext.SetTenant(tenant.Id, tenant.SchemaName);
            var briefing = await ai.GenerateWeeklyBriefingAsync(tenant.Id, ct);
            var body = briefing.Summary;
            if (briefing.Highlights.Count > 0)
                body += "\n\n" + string.Join("\n", briefing.Highlights.Select(h => $"• {h}"));

            await insights.AddAsync(
                AiInsight.Create(
                    tenant.Id,
                    AiInsightType.WeeklyBriefing,
                    briefing.Title,
                    body,
                    briefing.PeriodStart,
                    briefing.PeriodEnd),
                ct);
            await uow.SaveChangesAsync(ct);

            var to = await Fincheck.Application.Common.TenantContactResolver.ResolveOwnerOrAdminEmailAsync(
                tenant.Id, memberships, roles, ct);
            if (string.IsNullOrWhiteSpace(to))
            {
                _logger.LogInformation(
                    "Weekly briefing digest skipped for tenant {TenantId}: no admin email.",
                    tenant.Id.Value);
                continue;
            }

            await emailSender.SendAsync(
                new Application.Abstractions.Models.EmailMessage(
                    to,
                    $"[Fincheck] {briefing.Title}",
                    $"<pre>{System.Net.WebUtility.HtmlEncode(body)}</pre>",
                    body),
                ct);
        }
    }
}

public sealed class EmailIngestionBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailIngestionBackgroundService> _logger;

    public EmailIngestionBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<EmailIngestionBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(25), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Email ingestion job failed.");
            }

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var connector = scope.ServiceProvider.GetRequiredService<IEmailConnector>();
        var logs = scope.ServiceProvider.GetRequiredService<IEmailIngestionLogRepository>();
        var extractor = scope.ServiceProvider.GetRequiredService<IPdfTextExtractor>();
        var parser = scope.ServiceProvider.GetRequiredService<IDocumentParser>();
        var normalizer = scope.ServiceProvider.GetRequiredService<IDocumentNormalizer>();
        var suppliers = scope.ServiceProvider.GetRequiredService<ISupplierRepository>();
        var invoices = scope.ServiceProvider.GetRequiredService<IInvoiceRepository>();
        var documents = scope.ServiceProvider.GetRequiredService<IDocumentRepository>();
        var reviewQueue = scope.ServiceProvider.GetRequiredService<IReviewQueue>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();

        var emails = await connector.FetchUnprocessedAsync(ct);

        foreach (var tenant in await tenants.ListAsync(ct))
        {
            if (tenant.Status != TenantStatus.Active)
                continue;

            tenantContext.SetTenant(tenant.Id, tenant.SchemaName);

            foreach (var email in emails)
            {
                if (!EmailMatchesTenant(email, tenant.SchemaName))
                    continue;

                if (await logs.ExistsByMessageIdAsync(tenant.Id, email.MessageId, ct))
                    continue;

                var log = EmailIngestionLog.Create(tenant.Id, email.MessageId, email.Subject);
                log.MarkProcessing();
                await logs.AddAsync(log, ct);

                try
                {
                    foreach (var attachment in email.Attachments.Where(a =>
                                 a.ContentType.Contains("pdf", StringComparison.OrdinalIgnoreCase)
                                 || a.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)))
                    {
                        var text = await extractor.ExtractTextAsync(attachment.Content, ct);
                        var extracted = await parser.ParseAsync(text, ct);
                        var normalized = await normalizer.NormalizeAsync(extracted, ct);

                        var supplier = await suppliers.FindByNameOrNifAsync(
                            tenant.Id, normalized.SupplierName, normalized.SupplierNif, ct);
                        if (supplier is null)
                        {
                            var created = Supplier.Create(tenant.Id, normalized.SupplierName, normalized.SupplierNif);
                            if (created.IsFailure)
                                continue;
                            supplier = created.Value;
                            await suppliers.AddAsync(supplier, ct);
                        }

                        var invoice = Invoice.CreateFromExtraction(
                            tenant.Id, supplier.Id, normalized.Total, normalized.DueDate);
                        await invoices.AddAsync(invoice, ct);

                        var document = Document.Create(
                            tenant.Id,
                            attachment.FileName,
                            DocumentType.Invoice,
                            normalized.Confidence,
                            email.MessageId);
                        document.MarkExtracted(normalized.Confidence);
                        document.MarkNeedsReview();
                        document.LinkToInvoice(invoice.Id);
                        await documents.AddAsync(document, ct);
                        await reviewQueue.EnqueueAsync(tenant.Id, invoice, document, ct);
                    }

                    log.MarkProcessed();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed processing email {MessageId}", email.MessageId);
                    log.MarkFailed(ex.Message);
                }
            }

            await uow.SaveChangesAsync(ct);
        }
    }

    private static bool EmailMatchesTenant(Application.Abstractions.Models.IncomingEmail email, string schemaName)
    {
        if (string.IsNullOrWhiteSpace(schemaName))
            return true;

        var slug = schemaName.Trim();
        if (!string.IsNullOrWhiteSpace(email.To)
            && email.To.Contains(slug, StringComparison.OrdinalIgnoreCase))
            return true;

        if (email.Subject.Contains(slug, StringComparison.OrdinalIgnoreCase))
            return true;

        // Legacy demo emails without routing hints — accept for all tenants.
        return string.IsNullOrWhiteSpace(email.To)
               && !email.Subject.Contains('[')
               && !email.Subject.Contains("invoices+", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class AlertEvaluationBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AlertEvaluationBackgroundService> _logger;

    public AlertEvaluationBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<AlertEvaluationBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Alert evaluation job failed.");
            }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var rules = scope.ServiceProvider.GetRequiredService<IAlertRuleRepository>();
        var alerts = scope.ServiceProvider.GetRequiredService<IAlertRepository>();
        var accounts = scope.ServiceProvider.GetRequiredService<IBankAccountRepository>();
        var transactions = scope.ServiceProvider.GetRequiredService<IBankTransactionRepository>();
        var forecasts = scope.ServiceProvider.GetRequiredService<ICashFlowForecastRepository>();
        var invoices = scope.ServiceProvider.GetRequiredService<IInvoiceRepository>();
        var memberships = scope.ServiceProvider.GetRequiredService<IMembershipRepository>();
        var roles = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var pushNotifier = scope.ServiceProvider.GetRequiredService<IPushNotifier>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();

        foreach (var tenant in await tenants.ListAsync(ct))
        {
            if (tenant.Status != TenantStatus.Active)
                continue;

            tenantContext.SetTenant(tenant.Id, tenant.SchemaName);
            var enabled = await rules.ListEnabledAsync(tenant.Id, ct);
            var balance = (await accounts.ListByTenantAsync(tenant.Id, ct)).Sum(a => a.Balance.Amount);
            var forecast = await forecasts.GetLatestAsync(tenant.Id, ct);

            var approved = await invoices.ListAsync(tenant.Id, InvoiceStatus.Approved, null, ct);
            foreach (var invoice in approved)
                invoice.MarkOverdueIfNeeded(clock.Today);

            foreach (var rule in enabled)
            {
                Alert? alert = rule.Type switch
                {
                    AlertRuleType.BalanceBelow when rule.Threshold is not null && balance < rule.Threshold =>
                        Alert.Create(tenant.Id, AlertSeverity.Critical, rule.Name,
                            $"Balance {balance:0.00} is below threshold {rule.Threshold:0.00}.", rule.Id),
                    AlertRuleType.NegativeForecast when forecast is not null && forecast.ProjectedBalance.Amount < 0 =>
                        Alert.Create(tenant.Id, AlertSeverity.Warning, rule.Name,
                            $"Forecast projects negative balance of {forecast.ProjectedBalance}.", rule.Id),
                    AlertRuleType.InvoiceDueSoon => await CreateInvoiceDueAlertAsync(tenant.Id, rule, invoices, clock, ct),
                    AlertRuleType.InvoiceOverdue => await CreateInvoiceOverdueAlertAsync(tenant.Id, rule, invoices, ct),
                    AlertRuleType.ExpenseAboveThreshold =>
                        await CreateExpenseAboveThresholdAlertAsync(tenant.Id, rule, transactions, clock, ct),
                    AlertRuleType.CustomerPaymentOverdue =>
                        await CreateCustomerPaymentOverdueAlertAsync(tenant.Id, rule, transactions, clock, ct),
                    _ => null
                };

                if (alert is null)
                    continue;

                await alerts.AddAsync(alert, ct);

                var to = await Fincheck.Application.Common.TenantContactResolver.ResolveOwnerOrAdminEmailAsync(
                    tenant.Id, memberships, roles, ct);
                if (!string.IsNullOrWhiteSpace(to))
                {
                    _ = AlertChannel.Email;
                    await emailSender.SendAsync(
                        new Application.Abstractions.Models.EmailMessage(
                            to,
                            $"[Fincheck] {alert.Title}",
                            $"<p><strong>{alert.Title}</strong></p><p>{alert.Message}</p>",
                            $"{alert.Title}\n{alert.Message}"),
                        ct);
                }

                if (alert.Severity == AlertSeverity.Critical)
                {
                    try
                    {
                        await pushNotifier.SendAsync(tenant.Id, alert.Title, alert.Message, ct);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Push notification failed for tenant {TenantId}.", tenant.Id.Value);
                    }
                }
            }

            await uow.SaveChangesAsync(ct);
        }
    }

    private static async Task<Alert?> CreateInvoiceDueAlertAsync(
        TenantId tenantId,
        AlertRule rule,
        IInvoiceRepository invoices,
        IClock clock,
        CancellationToken ct)
    {
        var dueSoon = await invoices.ListAsync(tenantId, InvoiceStatus.Approved, clock.Today.AddDays(7), ct);
        return dueSoon.Count == 0
            ? null
            : Alert.Create(tenantId, AlertSeverity.Info, rule.Name, $"{dueSoon.Count} invoice(s) due within 7 days.", rule.Id);
    }

    private static async Task<Alert?> CreateInvoiceOverdueAlertAsync(
        TenantId tenantId,
        AlertRule rule,
        IInvoiceRepository invoices,
        CancellationToken ct)
    {
        var overdue = await invoices.ListAsync(tenantId, InvoiceStatus.Overdue, null, ct);
        return overdue.Count == 0
            ? null
            : Alert.Create(tenantId, AlertSeverity.Warning, rule.Name, $"{overdue.Count} invoice(s) overdue.", rule.Id);
    }

    private static async Task<Alert?> CreateExpenseAboveThresholdAlertAsync(
        TenantId tenantId,
        AlertRule rule,
        IBankTransactionRepository transactions,
        IClock clock,
        CancellationToken ct)
    {
        if (rule.Threshold is null || rule.Threshold <= 0)
            return null;

        var today = clock.Today;
        var txs = await transactions.ListByPeriodAsync(tenantId, today.AddDays(-7), today, ct);
        var expenses = txs.Where(t => t.Amount.Amount < 0).ToList();

        var single = expenses
            .Where(t => Math.Abs(t.Amount.Amount) >= rule.Threshold.Value)
            .OrderByDescending(t => Math.Abs(t.Amount.Amount))
            .FirstOrDefault();
        if (single is not null)
        {
            return Alert.Create(
                tenantId,
                AlertSeverity.Warning,
                rule.Name,
                $"Expense of {Math.Abs(single.Amount.Amount):0.00} on '{single.Description}' exceeds threshold {rule.Threshold:0.00}.",
                rule.Id);
        }

        var dailySum = expenses
            .GroupBy(t => DateOnly.FromDateTime(t.BookedAt.UtcDateTime))
            .Select(g => new { Day = g.Key, Total = g.Sum(x => Math.Abs(x.Amount.Amount)) })
            .Where(x => x.Total >= rule.Threshold.Value)
            .OrderByDescending(x => x.Total)
            .FirstOrDefault();

        return dailySum is null
            ? null
            : Alert.Create(
                tenantId,
                AlertSeverity.Warning,
                rule.Name,
                $"Daily expenses on {dailySum.Day:yyyy-MM-dd} total {dailySum.Total:0.00}, above threshold {rule.Threshold:0.00}.",
                rule.Id);
    }

    private static async Task<Alert?> CreateCustomerPaymentOverdueAlertAsync(
        TenantId tenantId,
        AlertRule rule,
        IBankTransactionRepository transactions,
        IClock clock,
        CancellationToken ct)
    {
        var today = clock.Today;
        var lookbackEnd = today.AddDays(-45);
        var historyStart = today.AddMonths(-6);

        var recent = await transactions.ListByPeriodAsync(tenantId, lookbackEnd, today, ct);
        if (recent.Any(t => t.Amount.Amount > 0))
            return null;

        var history = await transactions.ListByPeriodAsync(tenantId, historyStart, lookbackEnd.AddDays(-1), ct);
        var historicalInflows = history.Where(t => t.Amount.Amount > 0).ToList();
        if (historicalInflows.Count < 2)
            return null;

        var spanDays = Math.Max(1, lookbackEnd.DayNumber - historyStart.DayNumber);
        if (historicalInflows.Count < spanDays / 35.0)
            return null;

        var avg = historicalInflows.Average(t => t.Amount.Amount);
        return Alert.Create(
            tenantId,
            AlertSeverity.Critical,
            rule.Name,
            $"No customer inflows in the last 45 days, while history shows recurring income (~{avg:0.00}/payment).",
            rule.Id);
    }
}
