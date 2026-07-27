using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Repositories;

public interface ICashFlowForecastRepository
{
    Task<CashFlowForecast?> GetLatestAsync(TenantId tenantId, CancellationToken ct = default);
    Task AddAsync(CashFlowForecast forecast, CancellationToken ct = default);
}
