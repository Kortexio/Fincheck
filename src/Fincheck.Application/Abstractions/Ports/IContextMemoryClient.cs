using Fincheck.Application.Models;
using Fincheck.Domain.Entities;

namespace Fincheck.Application.Abstractions.Ports;

public interface IContextMemoryClient
{
    bool IsConfigured { get; }

    Task<WikiUpsertResult> IngestDocumentAsync(
        string documentId,
        WikiUpsertRequest request,
        CancellationToken cancellationToken = default);

    Task<WikiQueryResult> QueryAsync(
        WikiQueryRequest request,
        CancellationToken cancellationToken = default);

    Task UpsertInsightAsync(AiInsight insight, CancellationToken cancellationToken = default);
}
