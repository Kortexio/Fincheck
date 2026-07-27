using Fincheck.Application.Abstractions.Models;

namespace Fincheck.Application.Abstractions.Ports;

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}
