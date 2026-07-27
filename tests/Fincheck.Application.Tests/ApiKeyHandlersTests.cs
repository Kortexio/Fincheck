using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Features.ApiKeys;
using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Fincheck.Application.Tests;

public sealed class ApiKeyHandlersTests
{
    [Fact]
    public async Task CreateApiKey_returns_plaintext_once_and_persists_hash()
    {
        var tenantId = TenantId.New();
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(true);
        tenant.TenantId.Returns(tenantId);

        ApiKey? saved = null;
        var repo = Substitute.For<IApiKeyRepository>();
        repo.AddAsync(Arg.Any<ApiKey>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                saved = call.Arg<ApiKey>();
                return Task.CompletedTask;
            });

        var uow = Substitute.For<IUnitOfWork>();
        var handler = new CreateApiKeyCommandHandler(repo, tenant, uow);

        var result = await handler.Handle(new CreateApiKeyCommand("Primavera"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Primavera");
        result.Value.Plaintext.Should().StartWith("fchk_");
        result.Value.KeyPrefix.Should().Be(result.Value.Plaintext[..8]);
        saved.Should().NotBeNull();
        saved!.KeyHash.Should().Be(ApiKey.HashKey(result.Value.Plaintext));
        saved.KeyHash.Should().NotContain(result.Value.Plaintext);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetByHash_lookup_matches_created_key()
    {
        var tenantId = TenantId.New();
        var created = ApiKey.Create(tenantId, "ERP Sync");
        created.IsSuccess.Should().BeTrue();

        var plaintext = created.Value.Plaintext;
        var hash = ApiKey.HashKey(plaintext);

        var repo = Substitute.For<IApiKeyRepository>();
        repo.GetByHashAsync(hash, Arg.Any<CancellationToken>())
            .Returns(created.Value.Key);

        var found = await repo.GetByHashAsync(hash);
        found.Should().NotBeNull();
        found!.Id.Should().Be(created.Value.Key.Id);
        found.TenantId.Should().Be(tenantId);
        found.IsRevoked.Should().BeFalse();
        found.KeyPrefix.Should().Be(plaintext[..8]);
    }

    [Fact]
    public async Task RevokeApiKey_marks_key_revoked()
    {
        var tenantId = TenantId.New();
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(true);
        tenant.TenantId.Returns(tenantId);

        var created = ApiKey.Create(tenantId, "To revoke");
        var key = created.Value.Key;

        var repo = Substitute.For<IApiKeyRepository>();
        repo.GetByIdAsync(key.Id, tenantId, Arg.Any<CancellationToken>()).Returns(key);

        var uow = Substitute.For<IUnitOfWork>();
        var handler = new RevokeApiKeyCommandHandler(repo, tenant, uow);

        var result = await handler.Handle(new RevokeApiKeyCommand(key.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        key.IsRevoked.Should().BeTrue();
        key.RevokedAt.Should().NotBeNull();
        await repo.Received(1).UpdateAsync(key, Arg.Any<CancellationToken>());
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeApiKey_returns_not_found_when_missing()
    {
        var tenantId = TenantId.New();
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(true);
        tenant.TenantId.Returns(tenantId);

        var repo = Substitute.For<IApiKeyRepository>();
        repo.GetByIdAsync(Arg.Any<ApiKeyId>(), tenantId, Arg.Any<CancellationToken>())
            .Returns((ApiKey?)null);

        var handler = new RevokeApiKeyCommandHandler(repo, tenant, Substitute.For<IUnitOfWork>());
        var result = await handler.Handle(new RevokeApiKeyCommand(Guid.NewGuid()), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("ApiKey.NotFound");
    }
}
