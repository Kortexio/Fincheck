namespace Fincheck.Infrastructure.Options;

public sealed class IntegrationOptions
{
    public const string SectionName = "Integrations";
    public bool UseDemoProviders { get; set; } = true;
}

public sealed class AiOptions
{
    public const string SectionName = "Ai";
    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "deepseek-r1";
    public bool UseDemo { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 60;
}

public sealed class EnableBankingOptions
{
    public const string SectionName = "EnableBanking";
    public string BaseUrl { get; set; } = "https://api.enablebanking.com";
    public string ApplicationId { get; set; } = string.Empty;
    public string PrivateKeyPath { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;
    public bool UseDemo { get; set; } = true;
}

public sealed class MollieOptions
{
    public const string SectionName = "Mollie";
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.mollie.com/v2";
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
}
