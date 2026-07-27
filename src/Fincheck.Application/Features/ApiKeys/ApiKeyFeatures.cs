using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;
using ApiKeyEntity = Fincheck.Domain.Entities.ApiKey;

namespace Fincheck.Application.Features.ApiKeys;

public sealed record CreatedApiKeyDto(
    Guid Id,
    string Name,
    string KeyPrefix,
    string Plaintext,
    DateTimeOffset CreatedAt);

[RequirePermission(Permission.ManageSettings)]
public sealed record CreateApiKeyCommand(string Name) : IRequest<Result<CreatedApiKeyDto>>;

public sealed class CreateApiKeyCommandHandler : IRequestHandler<CreateApiKeyCommand, Result<CreatedApiKeyDto>>
{
    private readonly IApiKeyRepository _apiKeys;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public CreateApiKeyCommandHandler(
        IApiKeyRepository apiKeys,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _apiKeys = apiKeys;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result<CreatedApiKeyDto>> Handle(CreateApiKeyCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<CreatedApiKeyDto>(ApplicationErrors.Common.TenantRequired);

        var created = ApiKeyEntity.Create(_tenantContext.TenantId, request.Name);
        if (created.IsFailure)
            return Result.Failure<CreatedApiKeyDto>(created.Error);

        await _apiKeys.AddAsync(created.Value.Key, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);

        var key = created.Value.Key;
        return Result.Success(new CreatedApiKeyDto(
            key.Id.Value,
            key.Name,
            key.KeyPrefix,
            created.Value.Plaintext,
            key.CreatedAt));
    }
}

[RequirePermission(Permission.ManageSettings)]
public sealed record RevokeApiKeyCommand(Guid Id) : IRequest<Result>;

public sealed class RevokeApiKeyCommandHandler : IRequestHandler<RevokeApiKeyCommand, Result>
{
    private readonly IApiKeyRepository _apiKeys;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;

    public RevokeApiKeyCommandHandler(
        IApiKeyRepository apiKeys,
        ITenantContext tenantContext,
        IUnitOfWork uow)
    {
        _apiKeys = apiKeys;
        _tenantContext = tenantContext;
        _uow = uow;
    }

    public async Task<Result> Handle(RevokeApiKeyCommand request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure(ApplicationErrors.Common.TenantRequired);

        var key = await _apiKeys.GetByIdAsync(
            ApiKeyId.From(request.Id),
            _tenantContext.TenantId,
            cancellationToken);

        if (key is null)
            return ApplicationErrors.ApiKey.NotFound;

        var revoked = key.Revoke();
        if (revoked.IsFailure)
            return revoked;

        await _apiKeys.UpdateAsync(key, cancellationToken);
        await _uow.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

[RequirePermission(Permission.ManageSettings)]
public sealed record ListApiKeysQuery : IRequest<Result<IReadOnlyList<ApiKeyDto>>>;

public sealed class ListApiKeysQueryHandler : IRequestHandler<ListApiKeysQuery, Result<IReadOnlyList<ApiKeyDto>>>
{
    private readonly IApiKeyRepository _apiKeys;
    private readonly ITenantContext _tenantContext;

    public ListApiKeysQueryHandler(IApiKeyRepository apiKeys, ITenantContext tenantContext)
    {
        _apiKeys = apiKeys;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<ApiKeyDto>>> Handle(
        ListApiKeysQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<ApiKeyDto>>(ApplicationErrors.Common.TenantRequired);

        var keys = await _apiKeys.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var dtos = keys
            .OrderByDescending(k => k.CreatedAt)
            .Select(k => new ApiKeyDto(
                k.Id.Value,
                k.Name,
                k.KeyPrefix,
                k.CreatedAt,
                k.RevokedAt,
                k.LastUsedAt,
                k.IsRevoked))
            .ToList();

        return Result.Success<IReadOnlyList<ApiKeyDto>>(dtos);
    }
}
