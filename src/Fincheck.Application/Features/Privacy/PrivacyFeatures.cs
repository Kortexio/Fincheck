using System.Text.Json;
using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Privacy;

[RequirePermission(Permission.ManageSettings)]
public sealed record ExportTenantDataQuery : IRequest<Result<string>>;

public sealed class ExportTenantDataQueryHandler : IRequestHandler<ExportTenantDataQuery, Result<string>>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly IInvoiceRepository _invoices;
    private readonly IMembershipRepository _memberships;
    private readonly ISupplierRepository _suppliers;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;

    public ExportTenantDataQueryHandler(
        IBankTransactionRepository transactions,
        IInvoiceRepository invoices,
        IMembershipRepository memberships,
        ISupplierRepository suppliers,
        ITenantContext tenantContext,
        IClock clock)
    {
        _transactions = transactions;
        _invoices = invoices;
        _memberships = memberships;
        _suppliers = suppliers;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    public async Task<Result<string>> Handle(ExportTenantDataQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<string>(ApplicationErrors.Common.TenantRequired);

        var tenantId = _tenantContext.TenantId;
        var txs = await _transactions.ListByPeriodAsync(tenantId, _clock.Today.AddYears(-5), _clock.Today, cancellationToken);
        var invoices = await _invoices.ListAsync(tenantId, status: null, dueBefore: null, cancellationToken);
        var memberships = await _memberships.ListByTenantAsync(tenantId, cancellationToken);
        var suppliers = await _suppliers.ListByTenantAsync(tenantId, cancellationToken);

        var payload = new
        {
            ExportedAt = _clock.UtcNow,
            TenantId = tenantId.Value,
            Transactions = txs.Select(t => new
            {
                t.Id.Value,
                Amount = t.Amount.Amount,
                Currency = t.Amount.Currency.ToString(),
                t.Description,
                t.BookedAt,
                CategoryId = t.CategoryId?.Value
            }),
            Invoices = invoices.Select(i => new
            {
                i.Id.Value,
                SupplierId = i.SupplierId.Value,
                Amount = i.Total.Amount,
                Currency = i.Total.Currency.ToString(),
                i.DueDate,
                Status = i.Status.ToString()
            }),
            Memberships = memberships.Select(m => new
            {
                m.Id.Value,
                ExternalId = m.ExternalId.Value,
                Email = m.Email.Value,
                RoleId = m.RoleId.Value,
                Status = m.Status.ToString()
            }),
            Suppliers = suppliers.Select(s => new
            {
                s.Id.Value,
                s.Name,
                Nif = s.Nif?.Value,
                Iban = s.Iban?.Value
            })
        };

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
        return Result.Success(json);
    }
}

[RequirePermission(Permission.ManageSettings)]
public sealed record AnonymizeTenantDataCommand : IRequest<Result>;

public sealed class AnonymizeTenantDataCommandHandler : IRequestHandler<AnonymizeTenantDataCommand, Result>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly IMembershipRepository _memberships;
    private readonly ISupplierRepository _suppliers;
    private readonly ITenantRepository _tenants;
    private readonly ICompanyRepository _companies;
    private readonly ITenantContext _tenantContext;
    private readonly IClock _clock;
    private readonly IUnitOfWork _uow;

    public AnonymizeTenantDataCommandHandler(
        IBankTransactionRepository transactions,
        IMembershipRepository memberships,
        ISupplierRepository suppliers,
        ITenantRepository tenants,
        ICompanyRepository companies,
        ITenantContext tenantContext,
        IClock clock,
        IUnitOfWork uow)
    {
        _transactions = transactions;
        _memberships = memberships;
        _suppliers = suppliers;
        _tenants = tenants;
        _companies = companies;
        _tenantContext = tenantContext;
        _clock = clock;
        _uow = uow;
    }

    public async Task<Result> Handle(AnonymizeTenantDataCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var tenantId = _tenantContext.TenantId;
        var tenant = await _tenants.GetByIdAsync(tenantId, cancellationToken);
        if (tenant is null)
            return Result.Failure(ApplicationErrors.Tenant.NotFound);

        var txs = await _transactions.ListByPeriodAsync(tenantId, _clock.Today.AddYears(-10), _clock.Today, cancellationToken);
        foreach (var tx in txs)
            tx.Anonymize();

        var suppliers = await _suppliers.ListByTenantAsync(tenantId, cancellationToken);
        foreach (var supplier in suppliers)
            supplier.Anonymize();

        var memberships = await _memberships.ListByTenantAsync(tenantId, cancellationToken);
        foreach (var membership in memberships)
            membership.Anonymize();

        var company = await _companies.GetByTenantAsync(tenantId, cancellationToken);
        company?.Anonymize();

        tenant.Anonymize();
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
