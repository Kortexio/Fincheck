namespace Fincheck.Application.Abstractions.Ports;

public sealed record SupplierEnrichment(
    string Nif,
    string? LegalName,
    string? Sector,
    string? Address,
    bool IsValid);

public interface ISupplierEnricher
{
    Task<SupplierEnrichment?> EnrichByNifAsync(string nif, CancellationToken ct = default);
}
