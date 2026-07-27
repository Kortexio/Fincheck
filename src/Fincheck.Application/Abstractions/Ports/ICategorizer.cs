using Fincheck.Application.Abstractions.Models;
using Fincheck.Domain.Enums;

namespace Fincheck.Application.Abstractions.Ports;

public interface ICategorizer
{
    Task<CategorySuggestion> CategorizeAsync(
        string description,
        decimal amount,
        Currency currency,
        CancellationToken ct = default);
}
