using Fincheck.Application.Abstractions.Models;

namespace Fincheck.Application.Abstractions.Ports;

public interface IDocumentParser
{
    Task<ExtractedInvoice> ParseAsync(string pdfText, CancellationToken ct = default);
}
