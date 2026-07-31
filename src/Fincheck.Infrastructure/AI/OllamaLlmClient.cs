using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Options;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.AI;

/// <summary>Direct OpenAI-compatible LLM when ContextMemory is not configured.</summary>
public sealed class OllamaLlmClient : ILlmCompletionClient
{
    private readonly OpenAiCompatibleLlmClient _inner;

    public OllamaLlmClient(
        HttpClient http,
        IOptions<ContextMemoryOptions> cmOptions,
        IOptions<AiOptions> options,
        ILogger<OpenAiCompatibleLlmClient> logger)
    {
        _inner = new OpenAiCompatibleLlmClient(http, cmOptions, options, logger);
    }

    public Task<string> CompleteAsync(string prompt, CancellationToken ct = default) =>
        _inner.CompleteAsync(prompt, ct);
}
