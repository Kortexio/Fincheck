using Fincheck.Shared;

namespace Fincheck.Application.Common;

public static class ApplicationErrors
{
    public static class Common
    {
        public static readonly Error Forbidden =
            Error.Forbidden("Auth.Forbidden", "You are not allowed to perform this action.");

        public static readonly Error Unauthorized =
            Error.Forbidden("Auth.Unauthorized", "Authentication is required.");

        public static readonly Error TenantRequired =
            Error.Validation("Tenant.Required", "A tenant context is required for this operation.");

        public static readonly Error Validation =
            Error.Validation("Validation.Failed", "One or more validation errors occurred.");
    }

    public static class Tenant
    {
        public static readonly Error NotFound =
            Error.NotFound("Tenant.NotFound", "Tenant was not found.");

        public static Error ValidationFailed(string message) =>
            Error.Validation("Tenant.Validation", message);

        public static readonly Error Suspended =
            Error.Forbidden(
                "Tenant.Suspended",
                "A sua conta está suspensa. Regularize o pagamento do plano em \"Plano e pagamento\" para voltar a usar esta funcionalidade.");
    }

    public static class Membership
    {
        public static readonly Error NotFound =
            Error.NotFound("Membership.NotFound", "Membership was not found.");

        public static readonly Error RoleNotFound =
            Error.NotFound("Membership.RoleNotFound", "Role was not found.");

        public static readonly Error AlreadyHasEntity =
            Error.Conflict(
                "Membership.AlreadyHasEntity",
                "Cada utilizador só pode gerir uma entidade. Já tem uma entidade associada à sua conta.");

        public static readonly Error InviteeAlreadyHasEntity =
            Error.Conflict(
                "Membership.InviteeAlreadyHasEntity",
                "Este email já está associado a outra entidade. Cada utilizador só pode pertencer a uma entidade.");

        public static readonly Error AlreadyMember =
            Error.Conflict(
                "Membership.AlreadyMember",
                "Este email já faz parte desta entidade.");
    }

    public static class Invoice
    {
        public static readonly Error NotFound =
            Error.NotFound("Invoice.NotFound", "Invoice was not found.");
    }

    public static class Category
    {
        public static readonly Error NotFound =
            Error.NotFound("Category.NotFound", "Category was not found.");

        public static readonly Error InvalidParent =
            Error.Validation("Category.InvalidParent", "Parent category is invalid or is not a root category.");

        public static readonly Error CircularParent =
            Error.Validation("Category.CircularParent", "Circular category parent relationship is not allowed.");
    }

    public static class CategorizationRule
    {
        public static readonly Error NotFound =
            Error.NotFound("CategorizationRule.NotFound", "Categorization rule was not found.");

        public static readonly Error PatternRequired =
            Error.Validation("CategorizationRule.PatternRequired", "Match pattern is required.");
    }

    public static class BankAccount
    {
        public static readonly Error NotFound =
            Error.NotFound("BankAccount.NotFound", "Bank account was not found.");
    }

    public static class BankTransaction
    {
        public static readonly Error NotFound =
            Error.NotFound("BankTransaction.NotFound", "Bank transaction was not found.");
    }

    public static class BankConnection
    {
        public static readonly Error NotFound =
            Error.NotFound("BankConnection.NotFound", "Bank connection was not found.");
    }

    public static class Alert
    {
        public static readonly Error NotFound =
            Error.NotFound("Alert.NotFound", "Alert was not found.");
    }

    public static class AlertRule
    {
        public static readonly Error NotFound =
            Error.NotFound("AlertRule.NotFound", "Alert rule was not found.");
    }

    public static class Document
    {
        public static readonly Error NotFound =
            Error.NotFound("Document.NotFound", "Document was not found.");
    }

    public static class Subscription
    {
        public static readonly Error NotActive =
            Error.Conflict("Subscription.NotActive", "Subscription is not active.");
    }

    public static class Push
    {
        public static readonly Error InvalidSubscription =
            Error.Validation("Push.InvalidSubscription", "Push subscription endpoint and keys are required.");
    }

    public static class ApiKey
    {
        public static readonly Error NotFound =
            Error.NotFound("ApiKey.NotFound", "API key was not found.");
    }
}
