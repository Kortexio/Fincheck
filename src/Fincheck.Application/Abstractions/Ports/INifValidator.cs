namespace Fincheck.Application.Abstractions.Ports;

public sealed record NifValidationResult(bool IsValid, string? Message = null);

public interface INifValidator
{
    Task<NifValidationResult> ValidateAsync(string? nif, CancellationToken ct = default);
}
