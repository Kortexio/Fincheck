using Fincheck.Domain.Enums;

namespace Fincheck.Application.Abstractions.Ports;

public interface IFxRateProvider
{
    Task<decimal> GetRateAsync(Currency from, Currency to, DateOnly date, CancellationToken ct = default);
}
