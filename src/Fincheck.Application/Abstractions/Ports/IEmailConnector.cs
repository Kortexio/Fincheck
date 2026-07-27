using Fincheck.Application.Abstractions.Models;

namespace Fincheck.Application.Abstractions.Ports;

/// <summary>
/// Marker for email connectors. Concrete adapters (Gmail/Outlook/Imap) live in Infrastructure.
/// </summary>
public interface IEmailConnector
{
    Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct = default);
}
