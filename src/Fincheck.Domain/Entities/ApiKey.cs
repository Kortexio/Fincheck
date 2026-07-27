using System.Security.Cryptography;
using System.Text;
using Fincheck.Domain.Common;
using Fincheck.Domain.Errors;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;

namespace Fincheck.Domain.Entities;

public sealed class ApiKey : Entity
{
    public const int PrefixLength = 8;

    private ApiKey(
        ApiKeyId id,
        TenantId tenantId,
        string name,
        string keyHash,
        string keyPrefix,
        DateTimeOffset createdAt,
        DateTimeOffset? revokedAt,
        DateTimeOffset? lastUsedAt)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        KeyHash = keyHash;
        KeyPrefix = keyPrefix;
        CreatedAt = createdAt;
        RevokedAt = revokedAt;
        LastUsedAt = lastUsedAt;
    }

    public ApiKeyId Id { get; }
    public TenantId TenantId { get; }
    public string Name { get; private set; }
    public string KeyHash { get; }
    public string KeyPrefix { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public DateTimeOffset? LastUsedAt { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public static Result<CreateResult> Create(TenantId tenantId, string name, DateTimeOffset? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return DomainErrors.ApiKey.NameRequired;

        var plaintext = GeneratePlaintext();
        var hash = HashKey(plaintext);
        var prefix = plaintext.Length >= PrefixLength
            ? plaintext[..PrefixLength]
            : plaintext;

        var entity = new ApiKey(
            ApiKeyId.New(),
            tenantId,
            name.Trim(),
            hash,
            prefix,
            createdAt ?? DateTimeOffset.UtcNow,
            revokedAt: null,
            lastUsedAt: null);

        return new CreateResult(entity, plaintext);
    }

    public Result Revoke(DateTimeOffset? revokedAt = null)
    {
        if (IsRevoked)
            return DomainErrors.ApiKey.AlreadyRevoked;

        RevokedAt = revokedAt ?? DateTimeOffset.UtcNow;
        return Result.Success();
    }

    public void MarkUsed(DateTimeOffset? usedAt = null) =>
        LastUsedAt = usedAt ?? DateTimeOffset.UtcNow;

    public static string HashKey(string plaintext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexString(bytes);
    }

    internal static ApiKey Rehydrate(
        ApiKeyId id,
        TenantId tenantId,
        string name,
        string keyHash,
        string keyPrefix,
        DateTimeOffset createdAt,
        DateTimeOffset? revokedAt,
        DateTimeOffset? lastUsedAt) =>
        new(id, tenantId, name, keyHash, keyPrefix, createdAt, revokedAt, lastUsedAt);

    private static string GeneratePlaintext()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return "fchk_" + Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public sealed record CreateResult(ApiKey Key, string Plaintext);
}
