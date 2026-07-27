namespace Fincheck.Application.Abstractions.Ports;

public interface IPdfTextExtractor
{
    Task<string> ExtractTextAsync(byte[] pdfContent, CancellationToken ct = default);
}
