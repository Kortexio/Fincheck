using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Xunit;

namespace Fincheck.Integration.Tests;

/// <summary>
/// Smoke documentation test: tenant ids are distinct value objects used for repository scoping.
/// Full DB isolation tests require Postgres Testcontainers (follow-up).
/// </summary>
public sealed class TenantIsolationSmokeTests
{
    [Fact]
    public void Distinct_tenant_ids_are_not_equal()
    {
        var a = TenantId.From(Guid.NewGuid());
        var b = TenantId.From(Guid.NewGuid());
        Assert.NotEqual(a, b);
        Assert.NotEqual(a.Value, b.Value);
    }

    [Fact]
    public void Entity_types_are_stable_for_gate_copy()
    {
        Assert.Equal(0, (int)EntityType.Company);
        Assert.Equal(1, (int)EntityType.Individual);
    }
}
