using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.Events;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

public sealed class Tenant : AggregateRoot
{
    private Tenant(
        TenantId id,
        string name,
        string schemaName,
        SubscriptionPlan plan,
        TenantStatus status,
        DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        SchemaName = schemaName;
        Plan = plan;
        Status = status;
        CreatedAt = createdAt;
    }

    public TenantId Id { get; }
    public string Name { get; private set; }
    public string SchemaName { get; }
    public SubscriptionPlan Plan { get; private set; }
    public TenantStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }

    public static Result<Tenant> Create(string name, string schemaName, SubscriptionPlan plan = SubscriptionPlan.Starter)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.Tenant.NameRequired;

        if (string.IsNullOrWhiteSpace(schemaName))
            return DomainErrors.Tenant.SchemaRequired;

        return new Tenant(
            TenantId.New(),
            name.Trim(),
            schemaName.Trim().ToLowerInvariant(),
            plan,
            TenantStatus.Active,
            DateTimeOffset.UtcNow);
    }

    public Result ChangePlan(SubscriptionPlan newPlan)
    {
        if (Plan == newPlan)
            return Result.Success();

        var oldPlan = Plan;
        Plan = newPlan;
        Raise(new TenantPlanChanged(Id, oldPlan, newPlan, DateTimeOffset.UtcNow));
        return Result.Success();
    }

    public void Suspend() => Status = TenantStatus.Suspended;

    public void Activate() => Status = TenantStatus.Active;

    public void Cancel() => Status = TenantStatus.Cancelled;

    /// <summary>RGPD anonymization — redacts company name and suspends the tenant.</summary>
    public void Anonymize()
    {
        Name = "REDACTED";
        Status = TenantStatus.Suspended;
    }

    internal static Tenant Rehydrate(
        TenantId id,
        string name,
        string schemaName,
        SubscriptionPlan plan,
        TenantStatus status,
        DateTimeOffset createdAt) =>
        new(id, name, schemaName, plan, status, createdAt);
}
