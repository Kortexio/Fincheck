using Fincheck.Domain.Common;
using Fincheck.Domain.Enums;
using Fincheck.Domain.Errors;
using Fincheck.Domain.Events;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

public sealed class Role : AggregateRoot
{
    private readonly HashSet<Permission> _permissions;

    private Role(
        RoleId id,
        TenantId tenantId,
        string name,
        bool isSystem,
        IEnumerable<Permission> permissions)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        IsSystem = isSystem;
        _permissions = [..permissions];
    }

    public RoleId Id { get; }
    public TenantId TenantId { get; }
    public string Name { get; private set; }
    public bool IsSystem { get; }
    public IReadOnlyCollection<Permission> Permissions => _permissions;

    public static Result<Role> Create(
        TenantId tenantId,
        string name,
        IEnumerable<Permission>? permissions = null,
        bool isSystem = false)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.Role.NameRequired;

        return new Role(
            RoleId.New(),
            tenantId,
            name.Trim(),
            isSystem,
            permissions ?? []);
    }

    public bool Can(Permission permission) => _permissions.Contains(permission);

    public bool HasPermission(Permission permission) => Can(permission);

    public Result Grant(Permission permission)
    {
        if (IsSystem)
            return Result.Failure(DomainErrors.Role.CannotEditSystemRole);

        _permissions.Add(permission);
        return Result.Success();
    }

    public Result Grant(Permission permission, Membership actor, string reason)
    {
        if (IsSystem)
            return Result.Failure(DomainErrors.Role.CannotEditSystemRole);

        // Actor permission checks belong with the loaded Role of the actor;
        // this overload records intent and raises an audit event after a successful grant.
        _permissions.Add(permission);
        Raise(new PermissionGranted(TenantId, Id, permission, actor.Id, reason, DateTimeOffset.UtcNow));
        return Result.Success();
    }

    public Result Revoke(Permission permission)
    {
        if (IsSystem)
            return Result.Failure(DomainErrors.Role.CannotEditSystemRole);

        _permissions.Remove(permission);
        return Result.Success();
    }

    public Result Revoke(Permission permission, Membership actor, string reason)
    {
        if (IsSystem)
            return Result.Failure(DomainErrors.Role.CannotEditSystemRole);

        _permissions.Remove(permission);
        Raise(new PermissionRevoked(TenantId, Id, permission, actor.Id, reason, DateTimeOffset.UtcNow));
        return Result.Success();
    }

    internal static Role Rehydrate(
        RoleId id,
        TenantId tenantId,
        string name,
        bool isSystem,
        IEnumerable<Permission> permissions) =>
        new(id, tenantId, name, isSystem, permissions);
}
