using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions.Ports;

public interface IReviewQueue
{
    Task EnqueueAsync(TenantId tenantId, Invoice invoice, Document? document, CancellationToken ct = default);
}
