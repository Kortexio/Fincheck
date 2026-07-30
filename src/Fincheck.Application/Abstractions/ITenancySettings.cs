namespace Fincheck.Application.Abstractions;

/// <summary>
/// Product tenancy policy. When <see cref="AllowMultipleEntitiesPerUser"/> is false,
/// each user/email may only have one Active/Invited membership.
/// </summary>
public interface ITenancySettings
{
    bool AllowMultipleEntitiesPerUser { get; }
}
