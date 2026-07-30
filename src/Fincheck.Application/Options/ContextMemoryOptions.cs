namespace Fincheck.Application.Options;

public sealed class ContextMemoryOptions
{
    public const string SectionName = "ContextMemory";

    public string BaseUrl { get; set; } = "https://context.kortexio.io";

    public string AppId { get; set; } = "fincheck";

    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Optional default user id when the request has no authenticated subject.</summary>
    public string? UserId { get; set; }

    /// <summary>Ollama <c>options.num_ctx</c> on chat requests.</summary>
    public int NumCtx { get; set; } = 32768;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ApiKey);
}
