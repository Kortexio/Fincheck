using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Categories;

[RequirePermission(Permission.ViewTransactions)]
public sealed record ListCategoriesQuery : IRequest<Result<IReadOnlyList<CategoryDto>>>;

public sealed class ListCategoriesQueryHandler : IRequestHandler<ListCategoriesQuery, Result<IReadOnlyList<CategoryDto>>>
{
    private readonly ICategoryRepository _categories;
    private readonly ITenantContext _tenantContext;

    public ListCategoriesQueryHandler(ICategoryRepository categories, ITenantContext tenantContext)
    {
        _categories = categories;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<CategoryDto>>> Handle(ListCategoriesQuery request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<CategoryDto>>(ApplicationErrors.Common.TenantRequired);

        var categories = await _categories.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var dtos = categories.Select(c => new CategoryDto(c.Id.Value, c.Name, c.ParentId?.Value, c.Color)).ToList();
        return Result.Success<IReadOnlyList<CategoryDto>>(dtos);
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record CreateCategoryCommand(string Name, string? Color) : IRequest<Result<Guid>>;

public sealed class CreateCategoryCommandHandler : IRequestHandler<CreateCategoryCommand, Result<Guid>>
{
    private readonly ICategoryRepository _categories;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public CreateCategoryCommandHandler(
        ICategoryRepository categories,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _categories = categories;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateCategoryCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        var result = Category.Create(_tenantContext.TenantId, request.Name, color: request.Color);
        if (result.IsFailure)
            return Result.Failure<Guid>(result.Error);

        await _categories.AddAsync(result.Value, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(result.Value.Id.Value);
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record RecategorizeTransactionCommand(Guid TransactionId, Guid CategoryId) : IRequest<Result>;

public sealed class RecategorizeTransactionCommandHandler : IRequestHandler<RecategorizeTransactionCommand, Result>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ICategoryRepository _categories;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public RecategorizeTransactionCommandHandler(
        IBankTransactionRepository transactions,
        ICategoryRepository categories,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _transactions = transactions;
        _categories = categories;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(RecategorizeTransactionCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var transaction = await _transactions.GetByIdAsync(
            BankTransactionId.From(request.TransactionId),
            _tenantContext.TenantId,
            cancellationToken);

        if (transaction is null)
            return Result.Failure(ApplicationErrors.BankTransaction.NotFound);

        var category = await _categories.GetByIdAsync(
            CategoryId.From(request.CategoryId),
            _tenantContext.TenantId,
            cancellationToken);

        if (category is null)
            return Result.Failure(ApplicationErrors.Category.NotFound);

        transaction.Categorize(category.Id);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record SuggestCategoryCommand(Guid TransactionId) : IRequest<Result<CategorySuggestionDto>>;

public sealed class SuggestCategoryCommandHandler : IRequestHandler<SuggestCategoryCommand, Result<CategorySuggestionDto>>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ICategoryRepository _categories;
    private readonly ICategorizer _categorizer;
    private readonly ITenantContext _tenantContext;

    public SuggestCategoryCommandHandler(
        IBankTransactionRepository transactions,
        ICategoryRepository categories,
        ICategorizer categorizer,
        ITenantContext tenantContext)
    {
        _transactions = transactions;
        _categories = categories;
        _categorizer = categorizer;
        _tenantContext = tenantContext;
    }

    public async Task<Result<CategorySuggestionDto>> Handle(SuggestCategoryCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<CategorySuggestionDto>(ApplicationErrors.Common.TenantRequired);

        var transaction = await _transactions.GetByIdAsync(
            BankTransactionId.From(request.TransactionId),
            _tenantContext.TenantId,
            cancellationToken);

        if (transaction is null)
            return Result.Failure<CategorySuggestionDto>(ApplicationErrors.BankTransaction.NotFound);

        var suggestion = await _categorizer.CategorizeAsync(
            transaction.Description,
            transaction.Amount.Amount,
            transaction.Amount.Currency,
            cancellationToken);

        CategoryId? categoryId = suggestion.CategoryId;
        if (categoryId is null)
        {
            var byName = await _categories.GetByNameAsync(suggestion.CategoryName, _tenantContext.TenantId, cancellationToken);
            categoryId = byName?.Id;
        }

        return Result.Success(new CategorySuggestionDto(
            transaction.Id.Value,
            categoryId?.Value,
            suggestion.CategoryName,
            suggestion.Confidence));
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record RunAutoCategorizationCommand(int Take = 100) : IRequest<Result<int>>;

public sealed class RunAutoCategorizationCommandHandler : IRequestHandler<RunAutoCategorizationCommand, Result<int>>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ICategoryRepository _categories;
    private readonly ICategorizer _categorizer;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public RunAutoCategorizationCommandHandler(
        IBankTransactionRepository transactions,
        ICategoryRepository categories,
        ICategorizer categorizer,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _transactions = transactions;
        _categories = categories;
        _categorizer = categorizer;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(RunAutoCategorizationCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        var uncategorized = await _transactions.ListUncategorizedAsync(
            _tenantContext.TenantId,
            request.Take,
            cancellationToken);

        var categorized = 0;
        foreach (var tx in uncategorized)
        {
            var suggestion = await _categorizer.CategorizeAsync(
                tx.Description,
                tx.Amount.Amount,
                tx.Amount.Currency,
                cancellationToken);

            Category? category = null;
            if (suggestion.CategoryId is not null)
                category = await _categories.GetByIdAsync(suggestion.CategoryId.Value, _tenantContext.TenantId, cancellationToken);

            category ??= await _categories.GetByNameAsync(suggestion.CategoryName, _tenantContext.TenantId, cancellationToken);
            if (category is null)
                continue;

            tx.Categorize(category.Id);
            categorized++;
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(categorized);
    }
}
