using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Options;
using Fincheck.Infrastructure.AI;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.ContextMemory;

/// <summary>Backward-compatible alias — prefer <see cref="OpenAiCompatibleLlmClient"/>.</summary>
public sealed class ContextMemoryLlmClient : ILlmCompletionClient
{
    private readonly OpenAiCompatibleLlmClient _inner;

    public ContextMemoryLlmClient(
        HttpClient http,
        IOptions<ContextMemoryOptions> options,
        IOptions<AiOptions> aiOptions,
        ILogger<OpenAiCompatibleLlmClient> logger)
    {
        _inner = new OpenAiCompatibleLlmClient(http, options, aiOptions, logger);
    }

    public Task<string> CompleteAsync(string prompt, CancellationToken ct = default) =>
        _inner.CompleteAsync(prompt, ct);
}
