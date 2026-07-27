using System.Security.Claims;
using System.Text.Encodings.Web;
using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Auth;

public sealed class ApiKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = "X-Api-Key";
    public const string TenantIdClaim = "tenant_id";
    public const string ApiKeyIdClaim = "api_key_id";

    private readonly IApiKeyRepository _apiKeys;
    private readonly ITenantRepository _tenants;
    private readonly TenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public ApiKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IApiKeyRepository apiKeys,
        ITenantRepository tenants,
        TenantContext tenantContext,
        IUnitOfWork uow)
        : base(options, logger, encoder)
    {
        _apiKeys = apiKeys;
        _tenants = tenants;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var headerValues))
            return AuthenticateResult.NoResult();

        var plaintext = headerValues.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(plaintext))
            return AuthenticateResult.Fail("API key header is empty.");

        var hash = ApiKey.HashKey(plaintext.Trim());
        var key = await _apiKeys.GetByHashAsync(hash, Context.RequestAborted);
        if (key is null)
            return AuthenticateResult.Fail("Invalid API key.");

        if (key.IsRevoked)
            return AuthenticateResult.Fail("API key has been revoked.");

        var tenant = await _tenants.GetByIdAsync(key.TenantId, Context.RequestAborted);
        if (tenant is null)
            return AuthenticateResult.Fail("Tenant not found for API key.");

        key.MarkUsed();
        await _apiKeys.UpdateAsync(key, Context.RequestAborted);
        await _uow.SaveChangesAsync(Context.RequestAborted);

        _tenantContext.SetTenant(key.TenantId, tenant.SchemaName);

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, $"api-key:{key.KeyPrefix}"),
            new Claim(ClaimTypes.NameIdentifier, key.Id.Value.ToString()),
            new Claim(TenantIdClaim, key.TenantId.Value.ToString()),
            new Claim(ApiKeyIdClaim, key.Id.Value.ToString()),
            new Claim("auth_method", SchemeName)
        };

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);
        return AuthenticateResult.Success(ticket);
    }
}
