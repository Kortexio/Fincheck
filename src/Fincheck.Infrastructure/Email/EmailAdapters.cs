using System.Net;
using System.Net.Mail;
using System.Text;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Email;

public sealed class DemoEmailConnector : IEmailConnector
{
    public Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default)
    {
        var pdf = Encoding.UTF8.GetBytes("%PDF-1.4 demo invoice content Supplier Demo Lda NIF 123456789 Total 150.00 EUR Due 2026-08-15");
        IReadOnlyList<IncomingEmail> emails =
        [
            new IncomingEmail(
                $"demo-msg-{DateTime.UtcNow:yyyyMMddHH}",
                "Fatura Demo Lda",
                "faturacao@demo.pt",
                DateTimeOffset.UtcNow.AddMinutes(-10),
                [new EmailAttachment("fatura-demo.pdf", "application/pdf", pdf)])
        ];
        return Task.FromResult(emails);
    }
}

public sealed class GmailEmailConnector : IEmailConnector
{
    private readonly DemoEmailConnector _demo;
    private readonly ILogger<GmailEmailConnector> _logger;

    public GmailEmailConnector(DemoEmailConnector demo, ILogger<GmailEmailConnector> logger)
    {
        _demo = demo;
        _logger = logger;
    }

    public Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default)
    {
        _logger.LogInformation("Gmail connector not fully configured; returning demo emails.");
        return _demo.FetchUnprocessedAsync(ct);
    }
}

public sealed class OutlookEmailConnector : IEmailConnector
{
    private readonly DemoEmailConnector _demo;
    private readonly ILogger<OutlookEmailConnector> _logger;

    public OutlookEmailConnector(DemoEmailConnector demo, ILogger<OutlookEmailConnector> logger)
    {
        _demo = demo;
        _logger = logger;
    }

    public Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default)
    {
        _logger.LogInformation("Outlook connector not fully configured; returning demo emails.");
        return _demo.FetchUnprocessedAsync(ct);
    }
}

public sealed class ImapEmailConnector : IEmailConnector
{
    private readonly DemoEmailConnector _demo;
    private readonly ILogger<ImapEmailConnector> _logger;

    public ImapEmailConnector(DemoEmailConnector demo, ILogger<ImapEmailConnector> logger)
    {
        _demo = demo;
        _logger = logger;
    }

    public Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default)
    {
        _logger.LogInformation("IMAP connector not fully configured; returning demo emails.");
        return _demo.FetchUnprocessedAsync(ct);
    }
}

public sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(ILogger<LoggingEmailSender> logger) => _logger = logger;

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        _logger.LogInformation("Email to {To}: {Subject}\n{Body}", message.To, message.Subject, message.BodyText ?? message.BodyHtml);
        return Task.CompletedTask;
    }
}

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        using var client = new SmtpClient(_options.SmtpHost, _options.SmtpPort)
        {
            EnableSsl = _options.SmtpPort == 587 || _options.SmtpPort == 465
        };

        if (!string.IsNullOrWhiteSpace(_options.Username))
            client.Credentials = new NetworkCredential(_options.Username, _options.Password);

        using var mail = new MailMessage(_options.FromAddress, message.To, message.Subject, message.BodyText ?? message.BodyHtml)
        {
            IsBodyHtml = message.BodyText is null
        };

        await client.SendMailAsync(mail, ct);
        _logger.LogInformation("SMTP email sent to {To}", message.To);
    }
}
