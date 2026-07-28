using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Features.Banking;
using Fincheck.Application.Features.Insights;
using Fincheck.Application.Features.Invoices;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Security;
using Fincheck.Shared;
using MediatR;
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
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();

        foreach (var tenant in await tenants.ListAsync(ct))
        {
            if (tenant.Status != TenantStatus.Active)
                continue;

            tenantContext.SetTenant(tenant.Id, tenant.SchemaName);
            var conns = await connections.ListByTenantAsync(tenant.Id, ct);
            foreach (var conn in conns.Where(c => c.Status == BankConnectionStatus.Connected))
            {
                var result = await mediator.Send(new SystemSyncBankConnectionCommand(conn.Id.Value), ct);
                if (result.IsFailure)
                {
                    _logger.LogWarning(
                        "Bank sync failed for tenant {TenantId} connection {ConnectionId}: {Error}",
                        tenant.Id.Value,
                        conn.Id.Value,
                        result.Error);
                }
            }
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
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var insights = scope.ServiceProvider.GetRequiredService<IAiInsightRepository>();
        var memberships = scope.ServiceProvider.GetRequiredService<IMembershipRepository>();
        var roles = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();

        foreach (var tenant in await tenants.ListAsync(ct))
        {
            if (tenant.Status != TenantStatus.Active)
                continue;

            tenantContext.SetTenant(tenant.Id, tenant.SchemaName);
            var result = await mediator.Send(new SystemGenerateWeeklyBriefingCommand(), ct);
            if (result.IsFailure)
            {
                _logger.LogWarning(
                    "Weekly briefing failed for tenant {TenantId}: {Error}",
                    tenant.Id.Value,
                    result.Error);
                continue;
            }

            var insight = await insights.GetByIdAsync(AiInsightId.From(result.Value), tenant.Id, ct);
            if (insight is null)
                continue;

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
                    $"[Fincheck] {insight.Title}",
                    $"<pre>{System.Net.WebUtility.HtmlEncode(insight.Body)}</pre>",
                    insight.Body),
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
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();

        foreach (var tenant in await tenants.ListAsync(ct))
        {
            if (tenant.Status != TenantStatus.Active)
                continue;

            tenantContext.SetTenant(tenant.Id, tenant.SchemaName);
            var result = await mediator.Send(new SystemProcessEmailIngestionCommand(tenant.SchemaName), ct);
            if (result.IsFailure)
            {
                _logger.LogWarning(
                    "Email ingestion failed for tenant {TenantId}: {Error}",
                    tenant.Id.Value,
                    result.Error);
            }
            else if (result.Value > 0)
            {
                _logger.LogInformation(
                    "Email ingestion processed {Count} attachment(s) for tenant {TenantId}",
                    result.Value,
                    tenant.Id.Value);
            }
        }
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
                    AlertRuleType.Anomaly =>
                        await CreateAnomalyAlertAsync(tenant.Id, rule, transactions, clock, ct),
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
        var unmatched = overdue.Where(i => i.MatchedBankTransactionId is null).ToList();
        if (unmatched.Count == 0)
            return null;

        var total = unmatched.Sum(i => i.Total.Amount);
        return Alert.Create(
            tenantId,
            AlertSeverity.Warning,
            rule.Name,
            $"{unmatched.Count} fatura(s) vencida(s) sem pagamento reconciliado no extrato (total {total:0.00} EUR).",
            rule.Id);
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

    private static async Task<Alert?> CreateAnomalyAlertAsync(
        TenantId tenantId,
        AlertRule rule,
        IBankTransactionRepository transactions,
        IClock clock,
        CancellationToken ct)
    {
        var end = clock.Today;
        var start = end.AddDays(-7);
        var txs = await transactions.ListByPeriodAsync(tenantId, start, end, ct);
        var anomalies = txs.Where(t => t.IsAnomaly).ToList();
        if (anomalies.Count == 0)
            return null;

        var top = anomalies.OrderByDescending(t => Math.Abs(t.Amount.Amount)).First();
        return Alert.Create(
            tenantId,
            AlertSeverity.Warning,
            rule.Name,
            $"{anomalies.Count} transação(ões) marcada(s) como anomalia na última semana. Maior: {Math.Abs(top.Amount.Amount):0.00} EUR — {top.Description}.",
            rule.Id);
    }
}
