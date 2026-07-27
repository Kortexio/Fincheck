using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using Fincheck.Infrastructure.Security;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Fincheck.Infrastructure.Persistence;

/// <summary>
/// On Postgres, sets <c>search_path</c> to the tenant schema then <c>public</c>
/// so business tables resolve to the cloned schema while Identity/Tenants stay in public.
/// </summary>
public sealed class TenantSchemaInterceptor : DbCommandInterceptor
{
    private static readonly ConcurrentDictionary<int, string> AppliedPaths = new();

    private readonly TenantContext _tenantContext;
    private readonly ILogger<TenantSchemaInterceptor> _logger;

    public TenantSchemaInterceptor(TenantContext tenantContext, ILogger<TenantSchemaInterceptor> logger)
    {
        _tenantContext = tenantContext;
        _logger = logger;
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        EnsureSearchPath(command.Connection);
        return base.ReaderExecuting(command, eventData, result);
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        await EnsureSearchPathAsync(command.Connection, cancellationToken);
        return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result)
    {
        EnsureSearchPath(command.Connection);
        return base.NonQueryExecuting(command, eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        await EnsureSearchPathAsync(command.Connection, cancellationToken);
        return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result)
    {
        EnsureSearchPath(command.Connection);
        return base.ScalarExecuting(command, eventData, result);
    }

    public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        await EnsureSearchPathAsync(command.Connection, cancellationToken);
        return await base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    private void EnsureSearchPath(DbConnection? connection)
    {
        if (connection is null || !TryResolveSchema(connection, out var schema))
            return;

        var key = RuntimeHelpers.GetHashCode(connection);
        if (AppliedPaths.TryGetValue(key, out var current) && current == schema)
            return;

        using var cmd = connection.CreateCommand();
        cmd.CommandText = $"SET search_path TO \"{schema}\", public";
        cmd.ExecuteNonQuery();
        AppliedPaths[key] = schema;
        _logger.LogDebug("search_path set to {Schema}, public", schema);
    }

    private async Task EnsureSearchPathAsync(DbConnection? connection, CancellationToken ct)
    {
        if (connection is null || !TryResolveSchema(connection, out var schema))
            return;

        var key = RuntimeHelpers.GetHashCode(connection);
        if (AppliedPaths.TryGetValue(key, out var current) && current == schema)
            return;

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"SET search_path TO \"{schema}\", public";
        await cmd.ExecuteNonQueryAsync(ct);
        AppliedPaths[key] = schema;
        _logger.LogDebug("search_path set to {Schema}, public", schema);
    }

    private bool TryResolveSchema(DbConnection connection, out string schema)
    {
        schema = string.Empty;
        if (!_tenantContext.HasTenant || string.IsNullOrWhiteSpace(_tenantContext.SchemaName))
            return false;

        var typeName = connection.GetType().FullName ?? string.Empty;
        if (!typeName.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            return false;

        schema = TenantProvisioning.SanitizeSchema(_tenantContext.SchemaName);
        if (schema.Length == 0 || schema.Contains(';') || schema.Contains("--", StringComparison.Ordinal))
            return false;

        return connection.State == ConnectionState.Open;
    }
}
