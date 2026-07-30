using Fincheck.Shared;

namespace Fincheck.Domain.Errors;

public static class DomainErrors
{
    public static class Money
    {
        public static readonly Error Negative =
            Error.Validation("Money.Negative", "Amount cannot be negative.");
    }

    public static class Nif
    {
        public static readonly Error Empty =
            Error.Validation("Nif.Empty", "NIF cannot be empty.");

        public static readonly Error Invalid =
            Error.Validation("Nif.Invalid", "NIF format is invalid.");
    }

    public static class Iban
    {
        public static readonly Error Empty =
            Error.Validation("Iban.Empty", "IBAN cannot be empty.");

        public static readonly Error Invalid =
            Error.Validation("Iban.Invalid", "IBAN format is invalid.");
    }

    public static class Swift
    {
        public static readonly Error Invalid =
            Error.Validation("Swift.Invalid", "SWIFT/BIC must have 8 or 11 characters (e.g. CGDIPTPL).");
    }

    public static class Email
    {
        public static readonly Error Empty =
            Error.Validation("Email.Empty", "Email cannot be empty.");

        public static readonly Error Invalid =
            Error.Validation("Email.Invalid", "Email format is invalid.");
    }

    public static class ConfidenceScore
    {
        public static readonly Error OutOfRange =
            Error.Validation("ConfidenceScore.OutOfRange", "Confidence score must be between 0 and 100.");
    }

    public static class Tenant
    {
        public static readonly Error NameRequired =
            Error.Validation("Tenant.NameRequired", "Tenant name is required.");

        public static readonly Error SchemaRequired =
            Error.Validation("Tenant.SchemaRequired", "Schema name is required.");

        public static readonly Error NotFound =
            Error.NotFound("Tenant.NotFound", "Tenant was not found.");
    }

    public static class Company
    {
        public static readonly Error NameRequired =
            Error.Validation("Company.NameRequired", "Name is required.");

        public static readonly Error InvalidEntityType =
            Error.Validation("Company.InvalidEntityType", "Entity type must be Company or Individual.");

        public static readonly Error NotFound =
            Error.NotFound("Company.NotFound", "Company profile was not found.");
    }

    public static class Membership
    {
        public static readonly Error NotFound =
            Error.NotFound("Membership.NotFound", "Membership was not found.");

        public static readonly Error CannotActivate =
            Error.Conflict("Membership.CannotActivate", "Membership cannot be activated from its current status.");

        public static readonly Error CannotSuspend =
            Error.Conflict("Membership.CannotSuspend", "Membership cannot be suspended from its current status.");

        public static readonly Error AlreadyActive =
            Error.Conflict("Membership.AlreadyActive", "Membership is already active.");
    }

    public static class Role
    {
        public static readonly Error NotFound =
            Error.NotFound("Role.NotFound", "Role was not found.");

        public static readonly Error CannotEditSystemRole =
            Error.Forbidden("Role.CannotEditSystemRole", "System roles cannot be modified.");

        public static readonly Error Forbidden =
            Error.Forbidden("Role.Forbidden", "Actor is not allowed to manage roles.");

        public static readonly Error PrivilegeEscalation =
            Error.Forbidden("Role.PrivilegeEscalation", "Cannot grant a permission the actor does not hold.");

        public static readonly Error NameRequired =
            Error.Validation("Role.NameRequired", "Role name is required.");
    }

    public static class Invoice
    {
        public static readonly Error NotFound =
            Error.NotFound("Invoice.NotFound", "Invoice was not found.");

        public static readonly Error CannotApproveNonPending =
            Error.Conflict("Invoice.CannotApproveNonPending", "Only invoices pending review can be approved.");

        public static readonly Error CannotRejectNonPending =
            Error.Conflict("Invoice.CannotRejectNonPending", "Only invoices pending review can be rejected.");

        public static readonly Error CannotMarkPaid =
            Error.Conflict("Invoice.CannotMarkPaid", "Only approved or overdue invoices can be marked as paid.");
    }

    public static class Supplier
    {
        public static readonly Error NotFound =
            Error.NotFound("Supplier.NotFound", "Supplier was not found.");

        public static readonly Error NameRequired =
            Error.Validation("Supplier.NameRequired", "Supplier name is required.");

        public static readonly Error NifRequired =
            Error.Validation("Supplier.NifRequired", "Supplier NIF is required for enrichment.");

        public static readonly Error EnrichmentFailed =
            Error.Validation("Supplier.EnrichmentFailed", "Could not enrich supplier from NIF.");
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

    public static class Category
    {
        public static readonly Error NotFound =
            Error.NotFound("Category.NotFound", "Category was not found.");

        public static readonly Error NameRequired =
            Error.Validation("Category.NameRequired", "Category name is required.");

        public static readonly Error SelfParent =
            Error.Validation("Category.SelfParent", "A category cannot be its own parent.");

        public static readonly Error CircularParent =
            Error.Validation("Category.CircularParent", "Circular category parent relationship is not allowed.");

        public static readonly Error ParentMustBeRoot =
            Error.Validation("Category.ParentMustBeRoot", "Parent category must be a root category.");

        public static readonly Error MaxDepthExceeded =
            Error.Validation("Category.MaxDepthExceeded", "Category hierarchy is limited to one level.");
    }

    public static class Document
    {
        public static readonly Error NotFound =
            Error.NotFound("Document.NotFound", "Document was not found.");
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

        public static readonly Error NameRequired =
            Error.Validation("AlertRule.NameRequired", "Alert rule name is required.");
    }

    public static class ApiKey
    {
        public static readonly Error NotFound =
            Error.NotFound("ApiKey.NotFound", "API key was not found.");

        public static readonly Error NameRequired =
            Error.Validation("ApiKey.NameRequired", "API key name is required.");

        public static readonly Error AlreadyRevoked =
            Error.Conflict("ApiKey.AlreadyRevoked", "API key is already revoked.");
    }
}
