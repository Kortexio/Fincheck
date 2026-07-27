using System.Net.Http.Json;
using System.Text.Json;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Banking;

public sealed class DemoBankAggregator : IBankAggregator
{
    private readonly Dictionary<string, (TenantId TenantId, BankConnectionId ConnectionId)> _pending = new();

    public Task<BankConnectionSession> StartConnectionAsync(TenantId tenantId, string provider, CancellationToken ct = default)
    {
        var connectionId = BankConnectionId.New();
        var state = Guid.NewGuid().ToString("N");
        _pending[state] = (tenantId, connectionId);
        return Task.FromResult(new BankConnectionSession(
            connectionId.Value.ToString("N"),
            $"/banking/demo/callback?state={state}",
            state));
    }

    public Task<BankSyncResult> CompleteConnectionAsync(TenantId tenantId, string code, string state, CancellationToken ct = default)
    {
        var connectionId = _pending.TryGetValue(state, out var pending)
            ? pending.ConnectionId
            : BankConnectionId.New();

        return Task.FromResult(BuildDemoSync(connectionId));
    }

    public Task<BankSyncResult> SyncAsync(BankConnectionId connectionId, CancellationToken ct = default) =>
        Task.FromResult(BuildDemoSync(connectionId));

    public Task<string> GetReconnectUrlAsync(BankConnectionId connectionId, CancellationToken ct = default) =>
        Task.FromResult($"/banking/demo/reconnect?connectionId={connectionId.Value}");

    private static BankSyncResult BuildDemoSync(BankConnectionId connectionId)
    {
        var accountId = BankAccountId.New();
        var accounts = new List<SyncedAccount>
        {
            new("demo-acc-1", "PT50000201231234567890154", "Demo Bank PT", Currency.EUR, 15234.56m)
        };

        var now = DateTimeOffset.UtcNow;
        var transactions = new List<SyncedTransaction>
        {
            new("demo-tx-1", accountId, -42.50m, Currency.EUR, "Continente Lisboa", now.AddDays(-1)),
            new("demo-tx-2", accountId, -120.00m, Currency.EUR, "EDP Comercial", now.AddDays(-2)),
            new("demo-tx-3", accountId, 2500.00m, Currency.EUR, "Client payment INV-1001", now.AddDays(-3)),
            new("demo-tx-4", accountId, -89.90m, Currency.EUR, "NOS Comunicações", now.AddDays(-4)),
            new("demo-tx-5", accountId, -15.00m, Currency.EUR, "Uber Trip", now.AddDays(-5))
        };

        return new BankSyncResult(connectionId, accounts, transactions);
    }
}

public sealed class EnableBankingAggregator : IBankAggregator
{
    private readonly HttpClient _http;
    private readonly EnableBankingOptions _options;
    private readonly ILogger<EnableBankingAggregator> _logger;

    public EnableBankingAggregator(
        HttpClient http,
        IOptions<EnableBankingOptions> options,
        ILogger<EnableBankingAggregator> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
    }

    public async Task<BankConnectionSession> StartConnectionAsync(TenantId tenantId, string provider, CancellationToken ct = default)
    {
        var state = Guid.NewGuid().ToString("N");
        var payload = new
        {
            application_id = _options.ApplicationId,
            redirect_url = _options.RedirectUri,
            state,
            language = "pt"
        };

        using var response = await _http.PostAsJsonAsync("auth", payload, ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Enable Banking auth start failed: {Status}", response.StatusCode);
            throw new InvalidOperationException($"Enable Banking auth failed with {response.StatusCode}.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var url = doc.RootElement.TryGetProperty("url", out var urlProp)
            ? urlProp.GetString() ?? _options.RedirectUri
            : _options.RedirectUri;
        var sessionId = doc.RootElement.TryGetProperty("session_id", out var sid)
            ? sid.GetString() ?? state
            : state;

        return new BankConnectionSession(sessionId, url, state);
    }

    public async Task<BankSyncResult> CompleteConnectionAsync(TenantId tenantId, string code, string state, CancellationToken ct = default)
    {
        var payload = new { code, state, application_id = _options.ApplicationId };
        using var response = await _http.PostAsJsonAsync("sessions", payload, ct);
        response.EnsureSuccessStatusCode();
        var connectionId = BankConnectionId.New();
        return await SyncAsync(connectionId, ct);
    }

    public async Task<BankSyncResult> SyncAsync(BankConnectionId connectionId, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync($"accounts?connection_id={connectionId.Value}", ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Enable Banking sync failed for {ConnectionId}: {Status}", connectionId.Value, response.StatusCode);
            return new BankSyncResult(connectionId, [], []);
        }

        // Real parsing depends on Enable Banking contract; return empty until credentials configured.
        return new BankSyncResult(connectionId, [], []);
    }

    public Task<string> GetReconnectUrlAsync(BankConnectionId connectionId, CancellationToken ct = default) =>
        Task.FromResult($"{_options.BaseUrl.TrimEnd('/')}/auth/reconnect?connection_id={connectionId.Value}");
}
