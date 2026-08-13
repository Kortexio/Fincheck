using System.Text.Json.Serialization;

namespace Fincheck.Application.Models;

public sealed class WikiUpsertRequest
{
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("content")]
    public required string Content { get; init; }

    [JsonPropertyName("summary")]
    public string? Summary { get; init; }

    [JsonPropertyName("sourceId")]
    public string? SourceId { get; init; }

    [JsonPropertyName("metadata")]
    public Dictionary<string, string>? Metadata { get; init; }

    [JsonPropertyName("slug")]
    public string? Slug { get; init; }
}

public sealed class WikiUpsertResult
{
    [JsonPropertyName("documentId")]
    public string? DocumentId { get; init; }

    [JsonPropertyName("created")]
    public bool Created { get; init; }

    [JsonPropertyName("unchanged")]
    public bool Unchanged { get; init; }
}

public sealed class WikiQueryRequest
{
    [JsonPropertyName("query")]
    public required string Query { get; init; }

    [JsonPropertyName("sourceId")]
    public string? SourceId { get; init; }

    [JsonPropertyName("topK")]
    public int TopK { get; init; } = 8;

    [JsonPropertyName("budgetChars")]
    public int BudgetChars { get; init; } = 12000;

    [JsonPropertyName("includeIndex")]
    public bool IncludeIndex { get; init; } = true;
}

public sealed class WikiQueryResult
{
    [JsonPropertyName("compiledMarkdown")]
    public string CompiledMarkdown { get; init; } = string.Empty;

    [JsonPropertyName("charCount")]
    public int CharCount { get; init; }

    [JsonPropertyName("includedDocuments")]
    public int IncludedDocuments { get; init; }
}

public sealed class FinancialChatReply
{
    public required string Answer { get; init; }
    public string? SessionId { get; init; }
}

public sealed class LegacyNativeChatRequest
{
    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("messages")]
    public List<LegacyNativeChatMessage> Messages { get; set; } = [];

    [JsonPropertyName("stream")]
    public bool Stream { get; set; }

    [JsonPropertyName("think")]
    public bool Think { get; set; }

    [JsonPropertyName("options")]
    public LegacyNativeChatOptions? Options { get; set; }
}

public sealed class LegacyNativeChatOptions
{
    [JsonPropertyName("num_ctx")]
    public int? NumCtx { get; set; }
}

public sealed class LegacyNativeChatMessage
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = "user";

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;
}

public sealed class LegacyNativeChatResponse
{
    [JsonPropertyName("message")]
    public LegacyNativeChatMessage? Message { get; set; }

    [JsonPropertyName("response")]
    public string? Response { get; set; }

    [JsonPropertyName("done")]
    public bool Done { get; set; }
}

public sealed class OpenAiChatCompletionRequest
{
    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("messages")]
    public List<OpenAiChatMessageDto> Messages { get; set; } = [];

    [JsonPropertyName("stream")]
    public bool Stream { get; set; }

    [JsonPropertyName("temperature")]
    public float? Temperature { get; set; }

    [JsonPropertyName("max_tokens")]
    public int? MaxTokens { get; set; }
}

public sealed class OpenAiChatMessageDto
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = "user";

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;
}

public sealed class OpenAiChatCompletionResponse
{
    [JsonPropertyName("choices")]
    public List<OpenAiChatChoiceDto>? Choices { get; set; }
}

public sealed class OpenAiChatChoiceDto
{
    [JsonPropertyName("message")]
    public OpenAiChatMessageDto? Message { get; set; }

    [JsonPropertyName("delta")]
    public OpenAiChatMessageDto? Delta { get; set; }

    [JsonPropertyName("finish_reason")]
    public string? FinishReason { get; set; }
}
