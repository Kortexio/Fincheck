using Fincheck.Application.Abstractions.Models;

namespace Fincheck.Application.Abstractions.Ports;

public interface IBankStatementParser
{
    Task<ExtractedBankStatement> ParseAsync(string pdfText, CancellationToken ct = default);
}
