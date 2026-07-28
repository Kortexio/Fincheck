namespace Fincheck.Domain.Enums;

/// <summary>
/// Closed vocabulary of permissions. Roles compose these; code never checks role names.
/// </summary>
public enum Permission
{
    ViewDashboard = 1,

    ManageBankAccounts = 10,
    ViewTransactions = 11,
    CategorizeTransactions = 12,

    ViewInvoices = 20,
    ManageInvoices = 21,
    ApproveInvoices = 22,

    ViewCashFlow = 30,
    ManageAlerts = 31,
    ViewInsights = 32,
    GenerateInsights = 33,

    ManageTeam = 40,
    ManageRoles = 41,

    ManageBilling = 50,
    ManageSettings = 51,

    ExportReports = 60,

    ManageDocuments = 70,
    ReviewDocuments = 71,

    AdminPanel = 100
}
