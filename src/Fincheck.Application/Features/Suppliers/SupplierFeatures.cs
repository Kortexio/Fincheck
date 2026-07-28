using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Fincheck.Application.Features.Suppliers;

[RequirePermission(Permission.ManageInvoices)]
public sealed record CreateSupplierCommand(string Name, string? Nif = null, string? Iban = null)
    : IRequest<Result<Guid>>;

public sealed class CreateSupplierCommandHandler : IRequestHandler<CreateSupplierCommand, Result<Guid>>
{
    private readonly ISupplierRepository _suppliers;
    private readonly INifValidator _nifValidator;
    private readonly ISupplierEnricher _enricher;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<CreateSupplierCommandHandler> _logger;

    public CreateSupplierCommandHandler(
        ISupplierRepository suppliers,
        INifValidator nifValidator,
        ISupplierEnricher enricher,
        ITenantContext tenantContext,
        IUnitOfWork uow,
        ILogger<CreateSupplierCommandHandler> logger)
    {
        _suppliers = suppliers;
        _nifValidator = nifValidator;
        _enricher = enricher;
        _tenantContext = tenantContext;
        _uow = uow;
        _logger = logger;
    }

    public async Task<Result<Guid>> Handle(CreateSupplierCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        Nif? nif = null;
        if (!string.IsNullOrWhiteSpace(request.Nif))
        {
            var nifResult = Nif.Create(request.Nif);
            if (nifResult.IsSuccess)
                nif = nifResult.Value;

            // Soft warning: still create even if checksum/AT says invalid.
            await _nifValidator.ValidateAsync(request.Nif, cancellationToken);
        }

        Iban? iban = null;
        if (!string.IsNullOrWhiteSpace(request.Iban))
        {
            var ibanResult = Iban.Create(request.Iban);
            if (ibanResult.IsFailure)
                return Result.Failure<Guid>(ibanResult.Error);
            iban = ibanResult.Value;
        }

        var created = Supplier.Create(_tenantContext.TenantId, request.Name, nif, iban);
        if (created.IsFailure)
            return Result.Failure<Guid>(created.Error);

        var supplier = created.Value;
        if (nif is not null)
            await TryEnrichAsync(supplier, nif.Value, cancellationToken);

        await _suppliers.AddAsync(supplier, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(supplier.Id.Value);
    }

    private async Task TryEnrichAsync(Supplier supplier, string nif, CancellationToken ct)
    {
        try
        {
            var enrichment = await _enricher.EnrichByNifAsync(nif, ct);
            if (enrichment is { IsValid: true })
                supplier.ApplyEnrichment(enrichment.LegalName, enrichment.Sector, enrichment.Address);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Best-effort supplier enrichment failed for NIF {Nif}.", nif);
        }
    }
}

[RequirePermission(Permission.ManageInvoices)]
public sealed record EnrichSupplierCommand(Guid SupplierId) : IRequest<Result>;

public sealed class EnrichSupplierCommandHandler : IRequestHandler<EnrichSupplierCommand, Result>
{
    private readonly ISupplierRepository _suppliers;
    private readonly ISupplierEnricher _enricher;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public EnrichSupplierCommandHandler(
        ISupplierRepository suppliers,
        ISupplierEnricher enricher,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _suppliers = suppliers;
        _enricher = enricher;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(EnrichSupplierCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var supplier = await _suppliers.GetByIdAsync(
            SupplierId.From(request.SupplierId),
            _tenantContext.TenantId,
            cancellationToken);
        if (supplier is null)
            return Result.Failure(DomainErrors.Supplier.NotFound);

        if (supplier.Nif is null)
            return Result.Failure(DomainErrors.Supplier.NifRequired);

        var enrichment = await _enricher.EnrichByNifAsync(supplier.Nif.Value, cancellationToken);
        if (enrichment is not { IsValid: true })
            return Result.Failure(DomainErrors.Supplier.EnrichmentFailed);

        supplier.ApplyEnrichment(enrichment.LegalName, enrichment.Sector, enrichment.Address);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ViewInvoices)]
public sealed record ListSuppliersQuery : IRequest<Result<IReadOnlyList<SupplierDto>>>;

public sealed class ListSuppliersQueryHandler : IRequestHandler<ListSuppliersQuery, Result<IReadOnlyList<SupplierDto>>>
{
    private readonly ISupplierRepository _suppliers;
    private readonly ITenantContext _tenantContext;

    public ListSuppliersQueryHandler(ISupplierRepository suppliers, ITenantContext tenantContext)
    {
        _suppliers = suppliers;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<SupplierDto>>> Handle(ListSuppliersQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<SupplierDto>>(ApplicationErrors.Common.TenantRequired);

        var items = await _suppliers.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var dtos = items.Select(s => new SupplierDto(
            s.Id.Value,
            s.Name,
            s.Nif?.Value,
            s.Iban?.Value,
            s.LegalName,
            s.Sector,
            s.Address)).ToList();
        return Result.Success<IReadOnlyList<SupplierDto>>(dtos);
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record AnalyzeSupplierExpensesCommand : IRequest<Result<int>>;

public sealed class AnalyzeSupplierExpensesCommandHandler : IRequestHandler<AnalyzeSupplierExpensesCommand, Result<int>>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ISupplierRepository _suppliers;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public AnalyzeSupplierExpensesCommandHandler(
        IInvoiceRepository invoices,
        ISupplierRepository suppliers,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _suppliers = suppliers;
        _insights = insights;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(AnalyzeSupplierExpensesCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var invoices = await _invoices.ListAsync(_tenantContext.TenantId, status: null, dueBefore: null, cancellationToken);
        var bySupplier = invoices
            .GroupBy(i => i.SupplierId.Value)
            .Where(g => g.Count() >= 2)
            .ToList();

        var created = 0;
        var periodEnd = _clock.Today;
        var periodStart = periodEnd.AddMonths(-12);

        foreach (var group in bySupplier)
        {
            var ordered = group.OrderBy(i => i.DueDate).ToList();
            var first = ordered.First().Total.Amount;
            var last = ordered.Last().Total.Amount;
            if (first <= 0)
                continue;

            var increasePct = (last - first) / first * 100m;
            if (increasePct < 10m)
                continue;

            var supplier = await _suppliers.GetByIdAsync(
                SupplierId.From(group.Key),
                _tenantContext.TenantId,
                cancellationToken);
            var name = supplier?.Name ?? "Fornecedor";
            var body =
                $"{name}: {ordered.Count} faturas. Valor inicial {first:N2} → atual {last:N2} ({increasePct:N1}% de aumento).";

            var insight = AiInsight.Create(
                _tenantContext.TenantId,
                AiInsightType.ExpenseAnalysis,
                $"Aumento de despesas — {name}",
                body,
                periodStart,
                periodEnd);

            await _insights.AddAsync(insight, cancellationToken);
            created++;
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(created);
    }
}

[RequirePermission(Permission.GenerateInsights)]
public sealed record DetectRecurringInvoiceContractsCommand : IRequest<Result<int>>;

public sealed class DetectRecurringInvoiceContractsCommandHandler
    : IRequestHandler<DetectRecurringInvoiceContractsCommand, Result<int>>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ISupplierRepository _suppliers;
    private readonly IAiInsightRepository _insights;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public DetectRecurringInvoiceContractsCommandHandler(
        IInvoiceRepository invoices,
        ISupplierRepository suppliers,
        IAiInsightRepository insights,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _invoices = invoices;
        _suppliers = suppliers;
        _insights = insights;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(DetectRecurringInvoiceContractsCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var invoices = await _invoices.ListAsync(_tenantContext.TenantId, status: null, dueBefore: null, cancellationToken);
        var bySupplier = invoices
            .GroupBy(i => i.SupplierId.Value)
            .Where(g => g.Count() >= 3)
            .ToList();

        var created = 0;
        var periodEnd = _clock.Today;
        var periodStart = periodEnd.AddMonths(-12);

        foreach (var group in bySupplier)
        {
            var ordered = group.OrderBy(i => i.DueDate).ToList();
            var intervals = new List<int>();
            for (var i = 1; i < ordered.Count; i++)
                intervals.Add(ordered[i].DueDate.DayNumber - ordered[i - 1].DueDate.DayNumber);

            if (intervals.Count == 0)
                continue;

            var avgInterval = intervals.Average();
            var isMonthly = avgInterval is >= 25 and <= 35;
            if (!isMonthly)
                continue;

            var amounts = ordered.Select(i => i.Total.Amount).ToList();
            var avgAmount = amounts.Average();
            var similarAmounts = amounts.Count(a => Math.Abs(a - avgAmount) <= Math.Max(1m, avgAmount * 0.15m));
            if (similarAmounts < ordered.Count - 1)
                continue;

            var supplier = await _suppliers.GetByIdAsync(
                SupplierId.From(group.Key),
                _tenantContext.TenantId,
                cancellationToken);
            var name = supplier?.Name ?? "Fornecedor";
            var body =
                $"Contrato recorrente mensal detectado para {name}: {ordered.Count} faturas, média {avgAmount:N2} EUR, intervalo médio {avgInterval:N0} dias.";

            var insight = AiInsight.Create(
                _tenantContext.TenantId,
                AiInsightType.RecurringPayment,
                $"Contrato recorrente — {name}",
                body,
                periodStart,
                periodEnd);

            await _insights.AddAsync(insight, cancellationToken);
            created++;
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(created);
    }
}
