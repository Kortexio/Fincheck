namespace Fincheck.Infrastructure.Options;

public sealed class IntegrationOptions
{
    public const string SectionName = "Integrations";
    public bool UseDemoProviders { get; set; } = true;

    /// <summary>
    /// When false, missing credentials for a non-demo integration throw at startup instead of silently using demo adapters.
    /// Prefer false in Production.
    /// </summary>
    public bool AllowDemoFallback { get; set; } = true;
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

    /// <summary>
    /// Optional shared secret for the inbound Mollie webhook. Mollie itself does not sign webhook
    /// calls, so when this is set we require a matching value on the "X-Mollie-Signature" header
    /// (or "signature" query string) as a simple anti-spoofing measure. Empty means no check (demo default).
    /// </summary>
    public string? WebhookSecret { get; set; }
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

/// <summary>
/// Optional OpenID Connect (Keycloak) external login. When Enabled and Authority is set,
/// Identity registers the Keycloak scheme without replacing the embedded Identity store.
/// </summary>
public sealed class KeycloakOptions
{
    public const string SectionName = "Keycloak";

    public bool Enabled { get; set; }

    /// <summary>Public authority URL used in browser redirects (e.g. http://localhost:8081/realms/fincheck).</summary>
    public string Authority { get; set; } = string.Empty;

    /// <summary>
    /// Optional internal metadata URL for Docker (e.g. http://keycloak:8080/realms/fincheck/.well-known/openid-configuration).
    /// When empty, metadata is resolved from Authority.
    /// </summary>
    public string? MetadataAddress { get; set; }

    public string ClientId { get; set; } = "fincheck-web";
    public string ClientSecret { get; set; } = string.Empty;
    public string DisplayName { get; set; } = "Keycloak (SSO)";
    public string CallbackPath { get; set; } = "/signin-oidc";
    public string SignedOutCallbackPath { get; set; } = "/signout-callback-oidc";
    public bool RequireHttpsMetadata { get; set; }

    public bool IsConfigured =>
        Enabled
        && !string.IsNullOrWhiteSpace(Authority)
        && !string.IsNullOrWhiteSpace(ClientId);
}
