using Fincheck.Application.Abstractions;
using Fincheck.Application.Options;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Tenancy;

public sealed class OptionsTenancySettings(IOptionsMonitor<TenancyOptions> options) : ITenancySettings
{
    public bool AllowMultipleEntitiesPerUser => options.CurrentValue.AllowMultipleEntitiesPerUser;
}
