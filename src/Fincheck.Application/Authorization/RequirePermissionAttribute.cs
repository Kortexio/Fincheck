using Fincheck.Domain.Enums;

namespace Fincheck.Application.Authorization;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class RequirePermissionAttribute : Attribute
{
    public RequirePermissionAttribute(Permission permission)
    {
        Permission = permission;
    }

    public Permission Permission { get; }
}
