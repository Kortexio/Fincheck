using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Infrastructure.Options;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Fincheck.Infrastructure.Email;

public sealed class DemoEmailConnector : IEmailConnector
{
    private readonly EmailOptions _options;
    private readonly ITenantRepository _tenants;

    public DemoEmailConnector(IOptions<EmailOptions> options, ITenantRepository tenants)
    {
        _options = options.Value;
        _tenants = tenants;
    }

    public async Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default)
    {
        var pdf = Encoding.UTF8.GetBytes("%PDF-1.4 demo invoice content Supplier Demo Lda NIF 123456789 Total 150.00 EUR Due 2026-08-15");
        var domain = string.IsNullOrWhiteSpace(_options.DedicatedInboxDomain)
            ? "fincheck.local"
            : _options.DedicatedInboxDomain.Trim();

        var tenants = await _tenants.ListAsync(ct);
        var emails = new List<IncomingEmail>();
        foreach (var tenant in tenants.Where(t => t.Status == Domain.Enums.TenantStatus.Active).Take(5))
        {
            var to = $"invoices+{tenant.SchemaName}@{domain}";
            emails.Add(new IncomingEmail(
                $"demo-msg-{tenant.SchemaName}-{DateTime.UtcNow:yyyyMMddHH}",
                $"Fatura Demo [{tenant.SchemaName}]",
                "faturacao@demo.pt",
                DateTimeOffset.UtcNow.AddMinutes(-10),
                [new EmailAttachment("fatura-demo.pdf", "application/pdf", pdf)],
                to));
        }

        if (emails.Count == 0)
        {
            emails.Add(new IncomingEmail(
                $"demo-msg-{DateTime.UtcNow:yyyyMMddHH}",
                "Fatura Demo Lda",
                "faturacao@demo.pt",
                DateTimeOffset.UtcNow.AddMinutes(-10),
                [new EmailAttachment("fatura-demo.pdf", "application/pdf", pdf)],
                $"invoices+demo@{domain}"));
        }

        return emails;
    }
}

public sealed class GmailEmailConnector : IEmailConnector
{
    private readonly EmailOptions _options;
    private readonly DemoEmailConnector _demo;
    private readonly ImapEmailConnector _imap;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<GmailEmailConnector> _logger;

    public GmailEmailConnector(
        IOptions<EmailOptions> options,
        DemoEmailConnector demo,
        ImapEmailConnector imap,
        IHttpClientFactory httpClientFactory,
        ILogger<GmailEmailConnector> logger)
    {
        _options = options.Value;
        _demo = demo;
        _imap = imap;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default)
    {
        if (_options.Google.IsConfigured)
        {
            try
            {
                return await FetchViaGmailApiAsync(ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Gmail API fetch failed; trying IMAP or demo.");
            }
        }

        if (ImapEmailConnector.HasImapCredentials(_options))
            return await _imap.FetchUnprocessedAsync(ct);

        _logger.LogInformation("Gmail connector not fully configured; returning demo emails.");
        return await _demo.FetchUnprocessedAsync(ct);
    }

    private async Task<IReadOnlyList<IncomingEmail>> FetchViaGmailApiAsync(CancellationToken ct)
    {
        var http = _httpClientFactory.CreateClient();
        var token = await OAuthTokenHelper.RefreshGoogleAccessTokenAsync(http, _options.Google, ct);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var listResponse = await http.GetAsync(
            "https://gmail.googleapis.com/gmail/v1/users/me/messages?q=is:unread has:attachment filename:pdf&maxResults=10",
            ct);
        listResponse.EnsureSuccessStatusCode();

        using var listDoc = await JsonDocument.ParseAsync(await listResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!listDoc.RootElement.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array)
            return [];

        var results = new List<IncomingEmail>();
        foreach (var msg in messages.EnumerateArray())
        {
            var id = msg.GetProperty("id").GetString();
            if (string.IsNullOrWhiteSpace(id))
                continue;

            using var detailResponse = await http.GetAsync(
                $"https://gmail.googleapis.com/gmail/v1/users/me/messages/{id}?format=full",
                ct);
            if (!detailResponse.IsSuccessStatusCode)
                continue;

            using var detailDoc = await JsonDocument.ParseAsync(
                await detailResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var payload = detailDoc.RootElement.GetProperty("payload");
            var headers = payload.GetProperty("headers");
            var subject = GetHeader(headers, "Subject") ?? "(no subject)";
            var from = GetHeader(headers, "From") ?? string.Empty;

            if (!EmailFilter.Matches(_options, subject, from))
                continue;

            var attachments = await ExtractGmailPdfAttachmentsAsync(http, id, payload, ct);
            if (attachments.Count == 0)
                continue;

            results.Add(new IncomingEmail(id, subject, from, DateTimeOffset.UtcNow, attachments));
        }

        return results;
    }

    private static async Task<IReadOnlyList<EmailAttachment>> ExtractGmailPdfAttachmentsAsync(
        HttpClient http,
        string messageId,
        JsonElement payload,
        CancellationToken ct)
    {
        var attachments = new List<EmailAttachment>();
        CollectGmailParts(payload, attachments, out var pending);

        foreach (var (attachmentId, fileName) in pending)
        {
            using var attResponse = await http.GetAsync(
                $"https://gmail.googleapis.com/gmail/v1/users/me/messages/{messageId}/attachments/{attachmentId}",
                ct);
            if (!attResponse.IsSuccessStatusCode)
                continue;

            using var attDoc = await JsonDocument.ParseAsync(
                await attResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var data = attDoc.RootElement.GetProperty("data").GetString();
            if (string.IsNullOrWhiteSpace(data))
                continue;

            var bytes = Convert.FromBase64String(data.Replace('-', '+').Replace('_', '/'));
            attachments.Add(new EmailAttachment(fileName, "application/pdf", bytes));
        }

        return attachments;
    }

    private static void CollectGmailParts(
        JsonElement part,
        List<EmailAttachment> inline,
        out List<(string AttachmentId, string FileName)> pending)
    {
        pending = [];
        CollectGmailPartsRecursive(part, inline, pending);
    }

    private static void CollectGmailPartsRecursive(
        JsonElement part,
        List<EmailAttachment> inline,
        List<(string AttachmentId, string FileName)> pending)
    {
        var filename = part.TryGetProperty("filename", out var fn) ? fn.GetString() : null;
        var mime = part.TryGetProperty("mimeType", out var mt) ? mt.GetString() : null;
        var isPdf = (!string.IsNullOrWhiteSpace(filename) && filename.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    || (mime?.Contains("pdf", StringComparison.OrdinalIgnoreCase) ?? false);

        if (isPdf && part.TryGetProperty("body", out var body))
        {
            if (body.TryGetProperty("attachmentId", out var attId) && attId.GetString() is { } id)
                pending.Add((id, filename ?? "attachment.pdf"));
            else if (body.TryGetProperty("data", out var dataEl) && dataEl.GetString() is { } data)
            {
                var bytes = Convert.FromBase64String(data.Replace('-', '+').Replace('_', '/'));
                inline.Add(new EmailAttachment(filename ?? "attachment.pdf", "application/pdf", bytes));
            }
        }

        if (part.TryGetProperty("parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in parts.EnumerateArray())
                CollectGmailPartsRecursive(child, inline, pending);
        }
    }

    private static string? GetHeader(JsonElement headers, string name)
    {
        foreach (var h in headers.EnumerateArray())
        {
            if (string.Equals(h.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase))
                return h.GetProperty("value").GetString();
        }

        return null;
    }
}

public sealed class OutlookEmailConnector : IEmailConnector
{
    private readonly EmailOptions _options;
    private readonly DemoEmailConnector _demo;
    private readonly ImapEmailConnector _imap;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<OutlookEmailConnector> _logger;

    public OutlookEmailConnector(
        IOptions<EmailOptions> options,
        DemoEmailConnector demo,
        ImapEmailConnector imap,
        IHttpClientFactory httpClientFactory,
        ILogger<OutlookEmailConnector> logger)
    {
        _options = options.Value;
        _demo = demo;
        _imap = imap;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default)
    {
        if (_options.Microsoft.IsConfigured)
        {
            try
            {
                return await FetchViaGraphAsync(ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Microsoft Graph fetch failed; trying IMAP or demo.");
            }
        }

        if (ImapEmailConnector.HasImapCredentials(_options))
            return await _imap.FetchUnprocessedAsync(ct);

        _logger.LogInformation("Outlook connector not fully configured; returning demo emails.");
        return await _demo.FetchUnprocessedAsync(ct);
    }

    private async Task<IReadOnlyList<IncomingEmail>> FetchViaGraphAsync(CancellationToken ct)
    {
        var http = _httpClientFactory.CreateClient();
        var token = await OAuthTokenHelper.RefreshMicrosoftAccessTokenAsync(http, _options.Microsoft, ct);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var listResponse = await http.GetAsync(
            "https://graph.microsoft.com/v1.0/me/mailFolders/inbox/messages?$filter=isRead eq false&$top=10&$expand=attachments",
            ct);
        listResponse.EnsureSuccessStatusCode();

        using var listDoc = await JsonDocument.ParseAsync(await listResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!listDoc.RootElement.TryGetProperty("value", out var values) || values.ValueKind != JsonValueKind.Array)
            return [];

        var results = new List<IncomingEmail>();
        foreach (var msg in values.EnumerateArray())
        {
            var id = msg.GetProperty("id").GetString() ?? Guid.NewGuid().ToString("N");
            var subject = msg.TryGetProperty("subject", out var s) ? s.GetString() ?? "(no subject)" : "(no subject)";
            var from = string.Empty;
            if (msg.TryGetProperty("from", out var fromObj)
                && fromObj.TryGetProperty("emailAddress", out var addr)
                && addr.TryGetProperty("address", out var emailEl))
                from = emailEl.GetString() ?? string.Empty;

            if (!EmailFilter.Matches(_options, subject, from))
                continue;

            var attachments = new List<EmailAttachment>();
            if (msg.TryGetProperty("attachments", out var atts) && atts.ValueKind == JsonValueKind.Array)
            {
                foreach (var att in atts.EnumerateArray())
                {
                    var name = att.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var contentType = att.TryGetProperty("contentType", out var ctEl) ? ctEl.GetString() : null;
                    var isPdf = (name?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ?? false)
                                || (contentType?.Contains("pdf", StringComparison.OrdinalIgnoreCase) ?? false);
                    if (!isPdf)
                        continue;

                    if (!att.TryGetProperty("contentBytes", out var bytesEl) || bytesEl.GetString() is not { } b64)
                        continue;

                    attachments.Add(new EmailAttachment(
                        name ?? "attachment.pdf",
                        contentType ?? "application/pdf",
                        Convert.FromBase64String(b64)));
                }
            }

            if (attachments.Count == 0)
                continue;

            results.Add(new IncomingEmail(id, subject, from, DateTimeOffset.UtcNow, attachments));
        }

        return results;
    }
}

public sealed class ImapEmailConnector : IEmailConnector
{
    private readonly EmailOptions _options;
    private readonly DemoEmailConnector _demo;
    private readonly ILogger<ImapEmailConnector> _logger;

    public ImapEmailConnector(
        IOptions<EmailOptions> options,
        DemoEmailConnector demo,
        ILogger<ImapEmailConnector> logger)
    {
        _options = options.Value;
        _demo = demo;
        _logger = logger;
    }

    public static bool HasImapCredentials(EmailOptions options) =>
        !string.IsNullOrWhiteSpace(options.ImapHost)
        && !string.IsNullOrWhiteSpace(options.ImapUser)
        && !string.IsNullOrWhiteSpace(options.ImapPassword);

    public async Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default)
    {
        if (!HasImapCredentials(_options))
        {
            _logger.LogInformation("IMAP credentials missing; returning demo emails.");
            return await _demo.FetchUnprocessedAsync(ct);
        }

        try
        {
            using var client = new ImapClient();
                await client.ConnectAsync(_options.ImapHost!, _options.ImapPort, true, ct);
                await client.AuthenticateAsync(_options.ImapUser!, _options.ImapPassword!, ct);

            var folderName = string.IsNullOrWhiteSpace(_options.ImapFolder) ? "INBOX" : _options.ImapFolder;
            var folder = await client.GetFolderAsync(folderName, ct);
            await folder.OpenAsync(FolderAccess.ReadOnly, ct);

            var uids = await folder.SearchAsync(SearchQuery.NotSeen, ct);
            var results = new List<IncomingEmail>();

            foreach (var uid in uids.Take(25))
            {
                ct.ThrowIfCancellationRequested();
                var message = await folder.GetMessageAsync(uid, ct);
                var subject = message.Subject ?? "(no subject)";
                var from = message.From.Mailboxes.FirstOrDefault()?.Address ?? string.Empty;

                if (!EmailFilter.Matches(_options, subject, from))
                    continue;

                var attachments = new List<EmailAttachment>();
                foreach (var attachment in message.Attachments)
                {
                    if (attachment is not MimePart part)
                        continue;

                    var fileName = part.FileName ?? "attachment.bin";
                    var contentType = part.ContentType?.MimeType ?? "application/octet-stream";
                    var isPdf = fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                                || contentType.Contains("pdf", StringComparison.OrdinalIgnoreCase);
                    if (!isPdf)
                        continue;

                    if (part.Content is null)
                        continue;

                    await using var ms = new MemoryStream();
                    await part.Content.DecodeToAsync(ms, ct);
                    attachments.Add(new EmailAttachment(fileName, contentType, ms.ToArray()));
                }

                if (attachments.Count == 0)
                    continue;

                var messageId = message.MessageId ?? $"imap-{uid}";
                results.Add(new IncomingEmail(
                    messageId,
                    subject,
                    from,
                    message.Date,
                    attachments));
            }

            await client.DisconnectAsync(true, ct);
            return results;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "IMAP fetch failed; returning demo emails.");
            return await _demo.FetchUnprocessedAsync(ct);
        }
    }
}

internal static class EmailFilter
{
    public static bool Matches(EmailOptions options, string subject, string from)
    {
        if (!string.IsNullOrWhiteSpace(options.SubjectContains)
            && subject.IndexOf(options.SubjectContains, StringComparison.OrdinalIgnoreCase) < 0)
            return false;

        if (string.IsNullOrWhiteSpace(options.AllowedSenders))
            return true;

        var allowed = options.AllowedSenders
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return allowed.Any(a => from.Contains(a, StringComparison.OrdinalIgnoreCase));
    }
}

internal static class OAuthTokenHelper
{
    public static async Task<string> RefreshGoogleAccessTokenAsync(
        HttpClient http,
        OAuthClientOptions oauth,
        CancellationToken ct)
    {
        using var response = await http.PostAsync(
            "https://oauth2.googleapis.com/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = oauth.ClientId!,
                ["client_secret"] = oauth.ClientSecret!,
                ["refresh_token"] = oauth.RefreshToken!,
                ["grant_type"] = "refresh_token"
            }),
            ct);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
        return json.GetProperty("access_token").GetString()
               ?? throw new InvalidOperationException("Google token response missing access_token.");
    }

    public static async Task<string> RefreshMicrosoftAccessTokenAsync(
        HttpClient http,
        OAuthClientOptions oauth,
        CancellationToken ct)
    {
        using var response = await http.PostAsync(
            "https://login.microsoftonline.com/common/oauth2/v2.0/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = oauth.ClientId!,
                ["client_secret"] = oauth.ClientSecret!,
                ["refresh_token"] = oauth.RefreshToken!,
                ["grant_type"] = "refresh_token",
                ["scope"] = "https://graph.microsoft.com/.default offline_access"
            }),
            ct);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
        return json.GetProperty("access_token").GetString()
               ?? throw new InvalidOperationException("Microsoft token response missing access_token.");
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
