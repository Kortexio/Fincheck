using Fincheck.Application.Abstractions.Models;

namespace Fincheck.Application.Abstractions.Ports;

public interface IDocumentNormalizer
{
    Task<NormalizedInvoice> NormalizeAsync(ExtractedInvoice extracted, CancellationToken ct = default);
}
