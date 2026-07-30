namespace Fincheck.Application.Options;

public sealed class TenancyOptions
{
    public const string SectionName = "Tenancy";

    /// <summary>
    /// When true, a user may own/join multiple entities and switch between them.
    /// When false (strict PME), one Active/Invited membership per email.
    /// </summary>
    public bool AllowMultipleEntitiesPerUser { get; set; } = true;
}
