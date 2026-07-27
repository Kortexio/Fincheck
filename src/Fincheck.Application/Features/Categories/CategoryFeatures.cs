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
        var byId = categories.ToDictionary(c => c.Id.Value);

        var dtos = categories
            .Select(c =>
            {
                string? parentName = null;
                if (c.ParentId is not null && byId.TryGetValue(c.ParentId.Value.Value, out var parent))
                    parentName = parent.Name;

                return new CategoryDto(c.Id.Value, c.Name, c.ParentId?.Value, c.Color, parentName);
            })
            .OrderBy(c => c.ParentId.HasValue ? 1 : 0)
            .ThenBy(c => c.ParentName ?? c.Name)
            .ThenBy(c => c.Name)
            .ToList();

        return Result.Success<IReadOnlyList<CategoryDto>>(dtos);
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record CreateCategoryCommand(string Name, string? Color, Guid? ParentId = null) : IRequest<Result<Guid>>;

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

        var result = Category.Create(_tenantContext.TenantId, request.Name, request.Color);
        if (result.IsFailure)
            return Result.Failure<Guid>(result.Error);

        var category = result.Value;

        if (request.ParentId is Guid parentGuid)
        {
            var parent = await _categories.GetByIdAsync(
                CategoryId.From(parentGuid),
                _tenantContext.TenantId,
                cancellationToken);
            if (parent is null)
                return Result.Failure<Guid>(ApplicationErrors.Category.NotFound);

            var assign = category.AssignParent(parent);
            if (assign.IsFailure)
                return Result.Failure<Guid>(MapParentError(assign.Error));
        }

        await _categories.AddAsync(category, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(category.Id.Value);
    }

    internal static Error MapParentError(Error error)
    {
        if (error == DomainErrors.Category.CircularParent)
            return ApplicationErrors.Category.CircularParent;
        if (error == DomainErrors.Category.SelfParent
            || error == DomainErrors.Category.ParentMustBeRoot
            || error == DomainErrors.Category.MaxDepthExceeded)
            return ApplicationErrors.Category.InvalidParent;
        return error;
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record UpdateCategoryCommand(
    Guid CategoryId,
    string Name,
    string? Color,
    Guid? ParentId) : IRequest<Result>;

public sealed class UpdateCategoryCommandHandler : IRequestHandler<UpdateCategoryCommand, Result>
{
    private readonly ICategoryRepository _categories;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public UpdateCategoryCommandHandler(
        ICategoryRepository categories,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _categories = categories;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(UpdateCategoryCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var category = await _categories.GetByIdAsync(
            CategoryId.From(request.CategoryId),
            _tenantContext.TenantId,
            cancellationToken);
        if (category is null)
            return Result.Failure(ApplicationErrors.Category.NotFound);

        Category? parent = null;
        if (request.ParentId is Guid parentGuid)
        {
            if (parentGuid == request.CategoryId)
                return Result.Failure(ApplicationErrors.Category.InvalidParent);

            parent = await _categories.GetByIdAsync(
                CategoryId.From(parentGuid),
                _tenantContext.TenantId,
                cancellationToken);
            if (parent is null)
                return Result.Failure(ApplicationErrors.Category.NotFound);
        }

        var all = await _categories.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var hasChildren = all.Any(c => c.ParentId == category.Id);

        var assign = category.AssignParent(parent, hasChildren);
        if (assign.IsFailure)
            return Result.Failure(CreateCategoryCommandHandler.MapParentError(assign.Error));

        category.Rename(request.Name);
        category.SetColor(request.Color);

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ViewTransactions)]
public sealed record ListCategorizationRulesQuery : IRequest<Result<IReadOnlyList<CategorizationRuleDto>>>;

public sealed class ListCategorizationRulesQueryHandler
    : IRequestHandler<ListCategorizationRulesQuery, Result<IReadOnlyList<CategorizationRuleDto>>>
{
    private readonly ICategorizationRuleRepository _rules;
    private readonly ICategoryRepository _categories;
    private readonly ITenantContext _tenantContext;

    public ListCategorizationRulesQueryHandler(
        ICategorizationRuleRepository rules,
        ICategoryRepository categories,
        ITenantContext tenantContext)
    {
        _rules = rules;
        _categories = categories;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<CategorizationRuleDto>>> Handle(
        ListCategorizationRulesQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<CategorizationRuleDto>>(ApplicationErrors.Common.TenantRequired);

        var rules = await _rules.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var categories = await _categories.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var names = categories.ToDictionary(c => c.Id.Value, c => c.Name);

        var dtos = rules
            .OrderByDescending(r => r.Priority)
            .ThenBy(r => r.Name)
            .Select(r => new CategorizationRuleDto(
                r.Id.Value,
                r.Name,
                r.MatchPattern,
                r.CategoryId.Value,
                names.GetValueOrDefault(r.CategoryId.Value),
                r.IsEnabled,
                r.Priority))
            .ToList();

        return Result.Success<IReadOnlyList<CategorizationRuleDto>>(dtos);
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record CreateCategorizationRuleCommand(
    string Name,
    string MatchPattern,
    Guid CategoryId,
    int Priority = 0) : IRequest<Result<Guid>>;

public sealed class CreateCategorizationRuleCommandHandler
    : IRequestHandler<CreateCategorizationRuleCommand, Result<Guid>>
{
    private readonly ICategorizationRuleRepository _rules;
    private readonly ICategoryRepository _categories;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public CreateCategorizationRuleCommandHandler(
        ICategorizationRuleRepository rules,
        ICategoryRepository categories,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _rules = rules;
        _categories = categories;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateCategorizationRuleCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<Guid>(ApplicationErrors.Common.TenantRequired);

        if (string.IsNullOrWhiteSpace(request.MatchPattern))
            return Result.Failure<Guid>(ApplicationErrors.CategorizationRule.PatternRequired);

        var category = await _categories.GetByIdAsync(
            CategoryId.From(request.CategoryId),
            _tenantContext.TenantId,
            cancellationToken);
        if (category is null)
            return Result.Failure<Guid>(ApplicationErrors.Category.NotFound);

        var name = string.IsNullOrWhiteSpace(request.Name)
            ? $"Rule: {request.MatchPattern.Trim()}"
            : request.Name;

        var rule = CategorizationRule.Create(
            _tenantContext.TenantId,
            name,
            request.MatchPattern,
            category.Id,
            request.Priority);

        await _rules.AddAsync(rule, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(rule.Id.Value);
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record DeleteCategorizationRuleCommand(Guid RuleId) : IRequest<Result>;

public sealed class DeleteCategorizationRuleCommandHandler
    : IRequestHandler<DeleteCategorizationRuleCommand, Result>
{
    private readonly ICategorizationRuleRepository _rules;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public DeleteCategorizationRuleCommandHandler(
        ICategorizationRuleRepository rules,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _rules = rules;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(DeleteCategorizationRuleCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var rule = await _rules.GetByIdAsync(
            CategorizationRuleId.From(request.RuleId),
            _tenantContext.TenantId,
            cancellationToken);
        if (rule is null)
            return Result.Failure(ApplicationErrors.CategorizationRule.NotFound);

        await _rules.DeleteAsync(rule, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record RecategorizeTransactionCommand(Guid TransactionId, Guid CategoryId) : IRequest<Result>;

public sealed class RecategorizeTransactionCommandHandler : IRequestHandler<RecategorizeTransactionCommand, Result>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ICategoryRepository _categories;
    private readonly ICategorizationRuleRepository _rules;
    private readonly IActionAuditWriter _audit;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public RecategorizeTransactionCommandHandler(
        IBankTransactionRepository transactions,
        ICategoryRepository categories,
        ICategorizationRuleRepository rules,
        IActionAuditWriter audit,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _transactions = transactions;
        _categories = categories;
        _rules = rules;
        _audit = audit;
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
        await StoreFeedbackRuleAsync(transaction.Description, category, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);

        await _audit.WriteAsync(
            "RecategorizeTransaction",
            request.TransactionId.ToString(),
            $"Category set to {request.CategoryId}",
            Permission.CategorizeTransactions,
            cancellationToken);

        return Result.Success();
    }

    private async Task StoreFeedbackRuleAsync(
        string description,
        Category category,
        CancellationToken ct)
    {
        var pattern = CategorizationFeedback.ExtractPattern(description);
        if (string.IsNullOrWhiteSpace(pattern))
            return;

        var existing = await _rules.ListEnabledAsync(_tenantContext.TenantId, ct);
        if (existing.Any(r =>
                r.MatchPattern.Equals(pattern, StringComparison.OrdinalIgnoreCase)
                && r.CategoryId == category.Id))
            return;

        var maxPriority = existing.Count == 0 ? 0 : existing.Max(r => r.Priority);
        var rule = CategorizationRule.Create(
            _tenantContext.TenantId,
            $"Hint: {pattern}",
            pattern,
            category.Id,
            priority: maxPriority + 10);

        await _rules.AddAsync(rule, ct);
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record BatchRecategorizeCommand(
    IReadOnlyList<Guid> TransactionIds,
    Guid CategoryId) : IRequest<Result<int>>;

public sealed class BatchRecategorizeCommandHandler : IRequestHandler<BatchRecategorizeCommand, Result<int>>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ICategoryRepository _categories;
    private readonly ICategorizationRuleRepository _rules;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public BatchRecategorizeCommandHandler(
        IBankTransactionRepository transactions,
        ICategoryRepository categories,
        ICategorizationRuleRepository rules,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _transactions = transactions;
        _categories = categories;
        _rules = rules;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(BatchRecategorizeCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<int>(ApplicationErrors.Common.TenantRequired);

        if (request.TransactionIds is null || request.TransactionIds.Count == 0)
            return Result.Success(0);

        var category = await _categories.GetByIdAsync(
            CategoryId.From(request.CategoryId),
            _tenantContext.TenantId,
            cancellationToken);
        if (category is null)
            return Result.Failure<int>(ApplicationErrors.Category.NotFound);

        var txs = await _transactions.ListByIdsAsync(
            _tenantContext.TenantId,
            request.TransactionIds,
            cancellationToken);

        foreach (var tx in txs)
            tx.Categorize(category.Id);

        // Store one feedback hint from the first transaction description.
        if (txs.Count > 0)
        {
            var pattern = CategorizationFeedback.ExtractPattern(txs[0].Description);
            if (!string.IsNullOrWhiteSpace(pattern))
            {
                var existing = await _rules.ListEnabledAsync(_tenantContext.TenantId, cancellationToken);
                if (!existing.Any(r =>
                        r.MatchPattern.Equals(pattern, StringComparison.OrdinalIgnoreCase)
                        && r.CategoryId == category.Id))
                {
                    var maxPriority = existing.Count == 0 ? 0 : existing.Max(r => r.Priority);
                    await _rules.AddAsync(
                        CategorizationRule.Create(
                            _tenantContext.TenantId,
                            $"Hint: {pattern}",
                            pattern,
                            category.Id,
                            priority: maxPriority + 10),
                        cancellationToken);
                }
            }
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(txs.Count);
    }
}

[RequirePermission(Permission.CategorizeTransactions)]
public sealed record SuggestCategoryCommand(Guid TransactionId) : IRequest<Result<CategorySuggestionDto>>;

public sealed class SuggestCategoryCommandHandler : IRequestHandler<SuggestCategoryCommand, Result<CategorySuggestionDto>>
{
    private readonly IBankTransactionRepository _transactions;
    private readonly ICategoryRepository _categories;
    private readonly ICategorizationRuleRepository _rules;
    private readonly ICategorizer _categorizer;
    private readonly ITenantContext _tenantContext;

    public SuggestCategoryCommandHandler(
        IBankTransactionRepository transactions,
        ICategoryRepository categories,
        ICategorizationRuleRepository rules,
        ICategorizer categorizer,
        ITenantContext tenantContext)
    {
        _transactions = transactions;
        _categories = categories;
        _rules = rules;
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

        var fromRule = await CategorizationFeedback.TryMatchRuleAsync(
            transaction.Description,
            _rules,
            _categories,
            _tenantContext.TenantId,
            cancellationToken);
        if (fromRule is not null)
        {
            return Result.Success(new CategorySuggestionDto(
                transaction.Id.Value,
                fromRule.Value.CategoryId,
                fromRule.Value.CategoryName,
                0.99m));
        }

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
    private readonly ICategorizationRuleRepository _rules;
    private readonly ICategorizer _categorizer;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public RunAutoCategorizationCommandHandler(
        IBankTransactionRepository transactions,
        ICategoryRepository categories,
        ICategorizationRuleRepository rules,
        ICategorizer categorizer,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _transactions = transactions;
        _categories = categories;
        _rules = rules;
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

        var enabledRules = (await _rules.ListEnabledAsync(_tenantContext.TenantId, cancellationToken))
            .OrderByDescending(r => r.Priority)
            .ToList();

        var categorized = 0;
        foreach (var tx in uncategorized)
        {
            Category? category = null;

            var matched = enabledRules.FirstOrDefault(r => r.Matches(tx.Description));
            if (matched is not null)
                category = await _categories.GetByIdAsync(matched.CategoryId, _tenantContext.TenantId, cancellationToken);

            if (category is null)
            {
                var suggestion = await _categorizer.CategorizeAsync(
                    tx.Description,
                    tx.Amount.Amount,
                    tx.Amount.Currency,
                    cancellationToken);

                if (suggestion.CategoryId is not null)
                    category = await _categories.GetByIdAsync(suggestion.CategoryId.Value, _tenantContext.TenantId, cancellationToken);

                category ??= await _categories.GetByNameAsync(suggestion.CategoryName, _tenantContext.TenantId, cancellationToken);
            }

            if (category is null)
                continue;

            tx.Categorize(category.Id);
            categorized++;
        }

        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success(categorized);
    }
}

internal static class CategorizationFeedback
{
    public static string ExtractPattern(string description)
    {
        if (string.IsNullOrWhiteSpace(description))
            return string.Empty;

        var tokens = description.Split(
            [' ', '\t', '-', '/', ',', ';'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var token = tokens.FirstOrDefault(t => t.Length >= 3)
                    ?? tokens.FirstOrDefault()
                    ?? description.Trim();

        return token.Length > 48 ? token[..48] : token;
    }

    public static async Task<(Guid CategoryId, string CategoryName)?> TryMatchRuleAsync(
        string description,
        ICategorizationRuleRepository rules,
        ICategoryRepository categories,
        TenantId tenantId,
        CancellationToken ct)
    {
        var enabled = (await rules.ListEnabledAsync(tenantId, ct))
            .OrderByDescending(r => r.Priority)
            .ToList();

        var match = enabled.FirstOrDefault(r => r.Matches(description));
        if (match is null)
            return null;

        var category = await categories.GetByIdAsync(match.CategoryId, tenantId, ct);
        if (category is null)
            return null;

        return (category.Id.Value, category.Name);
    }
}
