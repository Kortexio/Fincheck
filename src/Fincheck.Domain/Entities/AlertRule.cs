using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

public sealed class AlertRule : Entity
{
    private AlertRule(
        AlertRuleId id,
        TenantId tenantId,
        string name,
        AlertRuleType type,
        decimal? threshold,
        bool isEnabled)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        Type = type;
        Threshold = threshold;
        IsEnabled = isEnabled;
    }

    public AlertRuleId Id { get; }
    public TenantId TenantId { get; }
    public string Name { get; private set; }
    public AlertRuleType Type { get; }
    public decimal? Threshold { get; private set; }
    public bool IsEnabled { get; private set; }

    public static Result<AlertRule> Create(
        TenantId tenantId,
        string name,
        AlertRuleType type,
        decimal? threshold = null,
        bool isEnabled = true)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.AlertRule.NameRequired;

        return new AlertRule(
            AlertRuleId.New(),
            tenantId,
            name.Trim(),
            type,
            threshold,
            isEnabled);
    }

    public void Enable() => IsEnabled = true;

    public void Disable() => IsEnabled = false;

    public void UpdateThreshold(decimal? threshold) => Threshold = threshold;

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Alert rule name is required.", nameof(name));

        Name = name.Trim();
    }

    internal static AlertRule Rehydrate(
        AlertRuleId id,
        TenantId tenantId,
        string name,
        AlertRuleType type,
        decimal? threshold,
        bool isEnabled) =>
        new(id, tenantId, name, type, threshold, isEnabled);
}
