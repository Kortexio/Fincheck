namespace Fincheck.Application.Abstractions.Ports;

/// <summary>
/// Single gateway for LLM completions. Prefer ContextMemory or any OpenAI-compatible host
/// (<c>POST /v1/chat/completions</c> — vLLM, llama.cpp, enterprise gateways, etc.).
/// </summary>
public interface ILlmCompletionClient
{
    Task<string> CompleteAsync(string prompt, CancellationToken ct = default);
}
