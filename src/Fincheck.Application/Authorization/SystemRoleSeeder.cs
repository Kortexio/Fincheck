using Fincheck.Domain.Enums;

namespace Fincheck.Application.Authorization;

/// <summary>
/// Static system role definitions seeded per tenant by Infrastructure.
/// </summary>
public static class SystemRoleSeeder
{
    public const string Owner = "Owner";
    public const string Admin = "Admin";
    public const string Finance = "Finance";
    public const string Viewer = "Viewer";

    public static IReadOnlyDictionary<string, IReadOnlySet<Permission>> Definitions { get; } =
        new Dictionary<string, IReadOnlySet<Permission>>(StringComparer.OrdinalIgnoreCase)
        {
            [Owner] = Enum.GetValues<Permission>().ToHashSet(),
            [Admin] = new HashSet<Permission>
            {
                Permission.ViewDashboard,
                Permission.ManageBankAccounts,
                Permission.ViewTransactions,
                Permission.CategorizeTransactions,
                Permission.ViewInvoices,
                Permission.ManageInvoices,
                Permission.ApproveInvoices,
                Permission.ViewCashFlow,
                Permission.ManageAlerts,
                Permission.ViewInsights,
                Permission.GenerateInsights,
                Permission.ManageTeam,
                Permission.ManageRoles,
                Permission.ManageSettings,
                Permission.ExportReports,
                Permission.ManageDocuments,
                Permission.ReviewDocuments
            },
            [Finance] = new HashSet<Permission>
            {
                Permission.ViewDashboard,
                Permission.ViewTransactions,
                Permission.CategorizeTransactions,
                Permission.ViewInvoices,
                Permission.ManageInvoices,
                Permission.ApproveInvoices,
                Permission.ViewCashFlow,
                Permission.ManageAlerts,
                Permission.ViewInsights,
                Permission.GenerateInsights,
                Permission.ExportReports,
                Permission.ManageDocuments,
                Permission.ReviewDocuments
            },
            [Viewer] = new HashSet<Permission>
            {
                Permission.ViewDashboard,
                Permission.ViewTransactions,
                Permission.ViewInvoices,
                Permission.ViewCashFlow,
                Permission.ViewInsights
            }
        };

    public static IReadOnlySet<Permission> GetPermissions(string roleName) =>
        Definitions.TryGetValue(roleName, out var permissions)
            ? permissions
            : throw new ArgumentException($"Unknown system role '{roleName}'.", nameof(roleName));
}
