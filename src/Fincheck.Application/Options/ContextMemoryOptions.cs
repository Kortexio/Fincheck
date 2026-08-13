namespace Fincheck.Application.Options;

public sealed class ContextMemoryOptions
{
    public const string SectionName = "ContextMemory";

    /// <summary>Self-host ContextMemory API (default empty = disabled until configured).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    public string AppId { get; set; } = "fincheck";

    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Optional default user id when the request has no authenticated subject.</summary>
    public string? UserId { get; set; }

    /// <summary>Optional context-window hint for chat requests.</summary>
    public int NumCtx { get; set; } = 32768;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ApiKey);
}
