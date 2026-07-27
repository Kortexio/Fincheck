namespace Fincheck.Infrastructure.Options;

public sealed class IntegrationOptions
{
    public const string SectionName = "Integrations";
    public bool UseDemoProviders { get; set; } = true;
}

public sealed class AiOptions
{
    public const string SectionName = "Ai";
    public string BaseUrl { get; set; } = "https://server.kortexio.io";
    public string Model { get; set; } = "bonsai27b-server:latest";
    public bool UseDemo { get; set; } = false;
    public int TimeoutSeconds { get; set; } = 180;
}

public sealed class EnableBankingOptions
{
    public const string SectionName = "EnableBanking";
    public string BaseUrl { get; set; } = "https://api.enablebanking.com";
    public string ApplicationId { get; set; } = string.Empty;
    public string PrivateKeyPath { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;
    public string AspspName { get; set; } = "Model Bank";
    public string AspspCountry { get; set; } = "FI";
    public bool UseDemo { get; set; } = true;

    /// <summary>Optional shared secret for inbound banking webhooks (X-EnableBanking-Signature / X-Webhook-Secret).</summary>
    public string? WebhookSecret { get; set; }
}

public sealed class MollieOptions
{
    public const string SectionName = "Mollie";
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.mollie.com/v2";
    public string RedirectUrl { get; set; } = string.Empty;
    public string WebhookUrl { get; set; } = string.Empty;
    public bool UseDemo { get; set; } = true;
}

public sealed class EmailOptions
{
    public const string SectionName = "Email";
    public string Provider { get; set; } = "Demo";
    public string SmtpHost { get; set; } = "localhost";
    public int SmtpPort { get; set; } = 25;
    public string FromAddress { get; set; } = "noreply@fincheck.local";
    public string? Username { get; set; }
    public string? Password { get; set; }
    public bool UseDemo { get; set; } = true;

    public string? ImapHost { get; set; }
    public int ImapPort { get; set; } = 993;
    public string? ImapUser { get; set; }
    public string? ImapPassword { get; set; }
    public string ImapFolder { get; set; } = "INBOX";

    /// <summary>Dedicated inbox domain for per-tenant addresses: invoices+{schema}@domain.</summary>
    public string? DedicatedInboxDomain { get; set; } = "fincheck.local";

    public string? SubjectContains { get; set; }
    public string? AllowedSenders { get; set; }

    public OAuthClientOptions Google { get; set; } = new();
    public OAuthClientOptions Microsoft { get; set; } = new();
}

public sealed class OAuthClientOptions
{
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? RefreshToken { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(ClientSecret)
        && !string.IsNullOrWhiteSpace(RefreshToken);
}

public sealed class DocumentsOptions
{
    public const string SectionName = "Documents";
    public string? TessDataPath { get; set; }

    /// <summary>Optional AT NIF lookup base URL. When empty, HttpAtNifValidator uses checksum fallback.</summary>
    public string? NifValidationUrl { get; set; }

    /// <summary>Optional supplier enrichment base URL. When empty, HttpSupplierEnricher falls back to NifValidationUrl then demo.</summary>
    public string? EnrichmentUrl { get; set; }

    /// <summary>When true, force DemoSupplierEnricher regardless of Integrations:UseDemoProviders.</summary>
    public bool UseDemoEnrichment { get; set; }
}

public sealed class FxOptions
{
    public const string SectionName = "Fx";

    /// <summary>When true (default), use fixed demo EUR/BRL rate. When false, try ECB HTTP with demo fallback.</summary>
    public bool UseDemo { get; set; } = true;
}

public sealed class PushOptions
{
    public const string SectionName = "Push";

    /// <summary>When true (default), use DemoPushNotifier that only logs.</summary>
    public bool UseDemo { get; set; } = true;

    public string? VapidPublicKey { get; set; }
    public string? VapidPrivateKey { get; set; }

    /// <summary>mailto: or https: contact for VAPID subject.</summary>
    public string Subject { get; set; } = "mailto:noreply@fincheck.local";
}
