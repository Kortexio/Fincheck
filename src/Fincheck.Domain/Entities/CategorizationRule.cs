using Fincheck.Domain.Common;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Entities;

/// <summary>
/// V2 scaffold: rule-based transaction categorization by description pattern.
/// </summary>
public sealed class CategorizationRule : Entity
{
    private CategorizationRule(
        CategorizationRuleId id,
        TenantId tenantId,
        string name,
        string matchPattern,
        CategoryId categoryId,
        bool isEnabled,
        int priority)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        MatchPattern = matchPattern;
        CategoryId = categoryId;
        IsEnabled = isEnabled;
        Priority = priority;
    }

    public CategorizationRuleId Id { get; }
    public TenantId TenantId { get; }
    public string Name { get; private set; }
    public string MatchPattern { get; private set; }
    public CategoryId CategoryId { get; private set; }
    public bool IsEnabled { get; private set; }
    public int Priority { get; private set; }

    public static CategorizationRule Create(
        TenantId tenantId,
        string name,
        string matchPattern,
        CategoryId categoryId,
        int priority = 0)
    {
        return new CategorizationRule(
            CategorizationRuleId.New(),
            tenantId,
            name.Trim(),
            matchPattern.Trim(),
            categoryId,
            isEnabled: true,
            priority);
    }

    public void Enable() => IsEnabled = true;

    public void Disable() => IsEnabled = false;

    public void Update(string name, string matchPattern, CategoryId categoryId, int priority)
    {
        Name = name.Trim();
        MatchPattern = matchPattern.Trim();
        CategoryId = categoryId;
        Priority = priority;
    }

    /// <summary>
    /// Case-insensitive substring match of <see cref="MatchPattern"/> against a transaction description.
    /// </summary>
    public bool Matches(string description)
    {
        if (string.IsNullOrWhiteSpace(MatchPattern) || string.IsNullOrWhiteSpace(description))
            return false;

        return description.Contains(MatchPattern, StringComparison.OrdinalIgnoreCase);
    }

    internal static CategorizationRule Rehydrate(
        CategorizationRuleId id,
        TenantId tenantId,
        string name,
        string matchPattern,
        CategoryId categoryId,
        bool isEnabled,
        int priority) =>
        new(id, tenantId, name, matchPattern, categoryId, isEnabled, priority);
}
