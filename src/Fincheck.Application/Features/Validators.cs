using Fincheck.Application.Features.ApiKeys;
using Fincheck.Application.Features.Categories;
using Fincheck.Application.Features.Invoices;
using Fincheck.Application.Features.Team;
using Fincheck.Application.Features.Tenants;
using FluentValidation;

namespace Fincheck.Application.Features;

public sealed class RegisterTenantCommandValidator : AbstractValidator<RegisterTenantCommand>
{
    public RegisterTenantCommandValidator()
    {
        RuleFor(x => x.CompanyName)
            .NotEmpty().WithMessage("Company name is required.")
            .MaximumLength(200);

        RuleFor(x => x.OwnerEmail)
            .NotEmpty().WithMessage("Owner email is required.")
            .EmailAddress().WithMessage("Owner email is invalid.");

        RuleFor(x => x.OwnerPassword)
            .NotEmpty().WithMessage("Owner password is required.")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters.");

        RuleFor(x => x.Nif)
            .Matches(@"^\d{9}$").WithMessage("NIF deve ter 9 dígitos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Nif));

        RuleFor(x => x.LegalName).MaximumLength(200);
        RuleFor(x => x.AddressLine).MaximumLength(300);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.PostalCode).MaximumLength(20);
        RuleFor(x => x.Country).MaximumLength(2);
        RuleFor(x => x.Phone).MaximumLength(40);
        RuleFor(x => x.ContactEmail)
            .EmailAddress().WithMessage("Email de contacto inválido.")
            .When(x => !string.IsNullOrWhiteSpace(x.ContactEmail));
    }
}

public sealed class UpdateTenantProfileCommandValidator : AbstractValidator<UpdateTenantProfileCommand>
{
    public UpdateTenantProfileCommandValidator()
    {
        RuleFor(x => x.CompanyName)
            .NotEmpty().WithMessage("Company name is required.")
            .MaximumLength(200);

        RuleFor(x => x.Nif)
            .Matches(@"^\d{9}$").WithMessage("NIF deve ter 9 dígitos.")
            .When(x => !string.IsNullOrWhiteSpace(x.Nif));

        RuleFor(x => x.LegalName).MaximumLength(200);
        RuleFor(x => x.AddressLine).MaximumLength(300);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.PostalCode).MaximumLength(20);
        RuleFor(x => x.Country).MaximumLength(2);
        RuleFor(x => x.Phone).MaximumLength(40);
        RuleFor(x => x.ContactEmail)
            .EmailAddress().WithMessage("Email de contacto inválido.")
            .When(x => !string.IsNullOrWhiteSpace(x.ContactEmail));
    }
}

public sealed class CreateCategoryCommandValidator : AbstractValidator<CreateCategoryCommand>
{
    public CreateCategoryCommandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Category name is required.")
            .MaximumLength(100);

        RuleFor(x => x.Color)
            .MaximumLength(32)
            .When(x => x.Color is not null);
    }
}

public sealed class UpdateCategoryCommandValidator : AbstractValidator<UpdateCategoryCommand>
{
    public UpdateCategoryCommandValidator()
    {
        RuleFor(x => x.CategoryId)
            .NotEmpty().WithMessage("Category id is required.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Category name is required.")
            .MaximumLength(100);

        RuleFor(x => x.Color)
            .MaximumLength(32)
            .When(x => x.Color is not null);
    }
}

public sealed class InviteMemberCommandValidator : AbstractValidator<InviteMemberCommand>
{
    public InviteMemberCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("Email is invalid.");

        RuleFor(x => x.RoleName)
            .NotEmpty().WithMessage("Role name is required.");
    }
}

public sealed class ApproveInvoiceCommandValidator : AbstractValidator<ApproveInvoiceCommand>
{
    public ApproveInvoiceCommandValidator()
    {
        RuleFor(x => x.InvoiceId)
            .NotEmpty().WithMessage("Invoice id is required.");
    }
}

public sealed class ApproveInvoicesBatchCommandValidator : AbstractValidator<ApproveInvoicesBatchCommand>
{
    public ApproveInvoicesBatchCommandValidator()
    {
        RuleFor(x => x.InvoiceIds)
            .NotNull().WithMessage("Invoice ids are required.")
            .Must(ids => ids is { Count: > 0 }).WithMessage("Select at least one invoice.");
    }
}

public sealed class CreateApiKeyCommandValidator : AbstractValidator<CreateApiKeyCommand>
{
    public CreateApiKeyCommandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("API key name is required.")
            .MaximumLength(120);
    }
}

public sealed class RevokeApiKeyCommandValidator : AbstractValidator<RevokeApiKeyCommand>
{
    public RevokeApiKeyCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("API key id is required.");
    }
}
