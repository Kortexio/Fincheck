using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Domain.Events;

public sealed record PermissionGranted(
    TenantId TenantId,
    RoleId RoleId,
    Permission Permission,
    MembershipId ActorId,
    string Reason,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record PermissionRevoked(
    TenantId TenantId,
    RoleId RoleId,
    Permission Permission,
    MembershipId ActorId,
    string Reason,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record InvoiceApproved(
    TenantId TenantId,
    InvoiceId InvoiceId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record InvoiceRejected(
    TenantId TenantId,
    InvoiceId InvoiceId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record InvoicePaid(
    TenantId TenantId,
    InvoiceId InvoiceId,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record TenantPlanChanged(
    TenantId TenantId,
    SubscriptionPlan OldPlan,
    SubscriptionPlan NewPlan,
    DateTimeOffset OccurredAt) : IDomainEvent;
