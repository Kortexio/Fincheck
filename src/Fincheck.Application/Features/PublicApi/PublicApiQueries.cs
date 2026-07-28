using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Application.Features.Invoices;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.PublicApi;

/// <summary>
/// Public API queries — no MediatR permission attribute; authenticated via API key at the endpoint.
/// </summary>
public sealed record PublicListAccountsQuery : IRequest<Result<IReadOnlyList<BankAccountDto>>>;

public sealed class PublicListAccountsQueryHandler
    : IRequestHandler<PublicListAccountsQuery, Result<IReadOnlyList<BankAccountDto>>>
{
    private readonly IBankAccountRepository _accounts;
    private readonly ITenantContext _tenantContext;

    public PublicListAccountsQueryHandler(IBankAccountRepository accounts, ITenantContext tenantContext)
    {
        _accounts = accounts;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<BankAccountDto>>> Handle(
        PublicListAccountsQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<BankAccountDto>>(ApplicationErrors.Common.TenantRequired);

        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var dtos = accounts.Select(a => new BankAccountDto(
            a.Id.Value,
            a.Iban.Value,
            a.BankName,
            a.Currency.ToString(),
            a.Balance.Amount,
            a.LastSyncedAt,
            a.Swift?.Value)).ToList();

        return Result.Success<IReadOnlyList<BankAccountDto>>(dtos);
    }
}

public sealed record PublicListTransactionsQuery(DateOnly? From = null, DateOnly? To = null)
    : IRequest<Result<IReadOnlyList<BankTransactionDto>>>;

public sealed class PublicListTransactionsQueryHandler
    : IRequestHandler<PublicListTransactionsQuery, Result<IReadOnlyList<BankTransactionDto>>>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ITenantContext _tenantContext;

    public PublicListTransactionsQueryHandler(
        IBankTransactionRepository transactions,
        ITenantContext tenantContext)
    {
        _transactions = transactions;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<BankTransactionDto>>> Handle(
        PublicListTransactionsQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<BankTransactionDto>>(ApplicationErrors.Common.TenantRequired);

        var to = request.To ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var from = request.From ?? to.AddMonths(-1);

        var items = await _transactions.ListByPeriodAsync(_tenantContext.TenantId, from, to, cancellationToken);
        var dtos = items.Select(t => new BankTransactionDto(
            t.Id.Value,
            t.BankAccountId.Value,
            t.Amount.Amount,
            t.Amount.Currency.ToString(),
            t.Description,
            t.BookedAt,
            t.CategoryId?.Value,
            t.IsCategorized,
            t.IsAnomaly)).ToList();

        return Result.Success<IReadOnlyList<BankTransactionDto>>(dtos);
    }
}

public sealed record PublicListInvoicesQuery : IRequest<Result<IReadOnlyList<InvoiceDto>>>;

public sealed class PublicListInvoicesQueryHandler
    : IRequestHandler<PublicListInvoicesQuery, Result<IReadOnlyList<InvoiceDto>>>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenantContext;

    public PublicListInvoicesQueryHandler(IInvoiceRepository invoices, ITenantContext tenantContext)
    {
        _invoices = invoices;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(
        PublicListInvoicesQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<InvoiceDto>>(ApplicationErrors.Common.TenantRequired);

        var invoices = await _invoices.ListAsync(
            _tenantContext.TenantId,
            status: null,
            dueBefore: null,
            cancellationToken);

        return Result.Success<IReadOnlyList<InvoiceDto>>(
            invoices.Select(ListPendingReviewQueryHandler.Map).ToList());
    }
}
