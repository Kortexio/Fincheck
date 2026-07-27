using Fincheck.Application.Abstractions.Models;
using Fincheck.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using AppEmailSender = Fincheck.Application.Abstractions.Ports.IEmailSender;

namespace Fincheck.Web.Components.Account;

/// <summary>
/// Bridges ASP.NET Identity emails to Fincheck <see cref="AppEmailSender"/>.
/// When Email:UseDemo is true, the app registers LoggingEmailSender so messages are logged instead of SMTP.
/// </summary>
internal sealed class IdentityEmailSenderBridge : IEmailSender<ApplicationUser>
{
    private readonly AppEmailSender _emailSender;

    public IdentityEmailSenderBridge(AppEmailSender emailSender) => _emailSender = emailSender;

    public Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink) =>
        _emailSender.SendAsync(new EmailMessage(
            email,
            "Confirm your email",
            $"Please confirm your account by <a href='{confirmationLink}'>clicking here</a>.",
            $"Please confirm your account: {confirmationLink}"));

    public Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink) =>
        _emailSender.SendAsync(new EmailMessage(
            email,
            "Reset your password",
            $"Please reset your password by <a href='{resetLink}'>clicking here</a>.",
            $"Please reset your password: {resetLink}"));

    public Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode) =>
        _emailSender.SendAsync(new EmailMessage(
            email,
            "Reset your password",
            $"Please reset your password using the following code: {resetCode}",
            $"Please reset your password using the following code: {resetCode}"));
}
