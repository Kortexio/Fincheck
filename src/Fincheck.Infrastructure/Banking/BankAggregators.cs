using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Infrastructure.Options;
using Fincheck.Infrastructure.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fincheck.Infrastructure.Banking;

public sealed class DemoBankAggregator : IBankAggregator
{
    private static readonly ConcurrentDictionary<string, (TenantId TenantId, BankConnectionId ConnectionId)> Pending = new();

    private readonly IBankConnectionRepository _connections;

    public DemoBankAggregator(IBankConnectionRepository connections) => _connections = connections;

    public Task<BankConnectionSession> StartConnectionAsync(
        TenantId tenantId,
        string provider,
        BankConnectionId connectionId,
        CancellationToken ct = default)
    {
        var state = Guid.NewGuid().ToString("N");
        Pending[state] = (tenantId, connectionId);
        return Task.FromResult(new BankConnectionSession(
            connectionId.Value.ToString("N"),
            $"/banking/demo/callback?state={state}",
            state));
    }

    public Task<BankSyncResult> CompleteConnectionAsync(
        TenantId tenantId,
        string code,
        string state,
        CancellationToken ct = default)
    {
        var connectionId = Pending.TryRemove(state, out var pending)
            ? pending.ConnectionId
            : BankConnectionId.New();

        return Task.FromResult(BuildDemoSync(connectionId, connectionId.Value.ToString("N")));
    }

    public Task<BankSyncResult> SyncAsync(BankConnectionId connectionId, CancellationToken ct = default) =>
        Task.FromResult(BuildDemoSync(connectionId));

    public Task<string> GetReconnectUrlAsync(BankConnectionId connectionId, CancellationToken ct = default) =>
        Task.FromResult($"/banking/demo/reconnect?connectionId={connectionId.Value}");

    public async Task<BankWebhookProcessResult> ProcessWebhookAsync(
        string provider,
        string payload,
        IDictionary<string, string> headers,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return SoftFail("Empty webhook payload.");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(payload);
        }
        catch (JsonException)
        {
            return SoftFail("Invalid JSON webhook payload.");
        }

        using (doc)
        {
            var root = doc.RootElement;
            var connectionRaw = TryGetString(root, "connectionId")
                                ?? TryGetString(root, "connection_id");
            if (string.IsNullOrWhiteSpace(connectionRaw) || !Guid.TryParse(connectionRaw, out var connectionGuid))
                return SoftFail("Missing or invalid connectionId in webhook payload.");

            var connectionId = BankConnectionId.From(connectionGuid);
            var connection = await _connections.FindByIdAsync(connectionId, ct);
            if (connection is null)
                return SoftFail($"Bank connection {connectionGuid} was not found.");

            var sync = await SyncAsync(connectionId, ct);
            return new BankWebhookProcessResult(
                connection.Id,
                connection.TenantId,
                sync.Transactions.Count,
                $"Processed demo webhook event '{TryGetString(root, "event") ?? "unknown"}'.",
                Success: true,
                Sync: sync);
        }
    }

    private static BankWebhookProcessResult SoftFail(string message) =>
        new(null, null, 0, message, Success: false);

    private static string? TryGetString(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object
        && el.TryGetProperty(name, out var prop)
        && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static BankSyncResult BuildDemoSync(BankConnectionId connectionId, string? externalSessionId = null)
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

        return new BankSyncResult(connectionId, accounts, transactions, externalSessionId);
    }
}

public sealed class EnableBankingAggregator : IBankAggregator
{
    private static readonly ConcurrentDictionary<string, BankConnectionId> PendingByState = new();
    private static readonly ConcurrentDictionary<Guid, string> SessionByConnection = new();

    private readonly HttpClient _http;
    private readonly EnableBankingOptions _options;
    private readonly DemoBankAggregator _demo;
    private readonly IBankConnectionRepository _connections;
    private readonly ITenantRepository _tenants;
    private readonly TenantContext _tenantContext;
    private readonly ILogger<EnableBankingAggregator> _logger;

    public EnableBankingAggregator(
        HttpClient http,
        IOptions<EnableBankingOptions> options,
        DemoBankAggregator demo,
        IBankConnectionRepository connections,
        ITenantRepository tenants,
        TenantContext tenantContext,
        ILogger<EnableBankingAggregator> logger)
    {
        _http = http;
        _options = options.Value;
        _demo = demo;
        _connections = connections;
        _tenants = tenants;
        _tenantContext = tenantContext;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
    }

    private bool HasCredentials =>
        !string.IsNullOrWhiteSpace(_options.ApplicationId)
        && !string.IsNullOrWhiteSpace(_options.PrivateKeyPath);

    public async Task<BankConnectionSession> StartConnectionAsync(
        TenantId tenantId,
        string provider,
        BankConnectionId connectionId,
        CancellationToken ct = default)
    {
        var state = Guid.NewGuid().ToString("N");
        PendingByState[state] = connectionId;

        if (!HasCredentials)
            return await DemoStartAsync(tenantId, provider, connectionId, state, ct);

        try
        {
            await ApplyAuthHeaderAsync(ct);
            var payload = new
            {
                access = new { valid_until = DateTime.UtcNow.AddDays(90).ToString("o") },
                aspsp = new { name = _options.AspspName, country = _options.AspspCountry },
                state,
                redirect_url = string.IsNullOrWhiteSpace(_options.RedirectUri)
                    ? "https://localhost/banking/callback"
                    : _options.RedirectUri,
                language = "pt",
                psu_type = "business"
            };

            using var response = await _http.PostAsJsonAsync("auth", payload, ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Enable Banking auth start failed: {Status}", response.StatusCode);
                return await DemoStartAsync(tenantId, provider, connectionId, state, ct);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var url = TryGetString(doc.RootElement, "url")
                      ?? _options.RedirectUri
                      ?? $"/banking/demo/callback?state={state}";
            var sessionId = TryGetString(doc.RootElement, "authorization_id")
                            ?? TryGetString(doc.RootElement, "session_id")
                            ?? state;

            return new BankConnectionSession(sessionId, url, state);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Enable Banking StartConnection failed; falling back to demo.");
            return await DemoStartAsync(tenantId, provider, connectionId, state, ct);
        }
    }

    public async Task<BankSyncResult> CompleteConnectionAsync(
        TenantId tenantId,
        string code,
        string state,
        CancellationToken ct = default)
    {
        var connectionId = PendingByState.TryRemove(state, out var pending)
            ? pending
            : BankConnectionId.New();

        if (!HasCredentials)
            return await _demo.CompleteConnectionAsync(tenantId, code, state, ct) with
            {
                ConnectionId = connectionId,
                ExternalSessionId = connectionId.Value.ToString("N")
            };

        try
        {
            await ApplyAuthHeaderAsync(ct);
            var payload = new { code };
            using var response = await _http.PostAsJsonAsync("sessions", payload, ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Enable Banking session authorize failed: {Status}", response.StatusCode);
                return await FallbackDemoAsync(connectionId, ct);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var sessionId = TryGetString(doc.RootElement, "session_id") ?? state;
            SessionByConnection[connectionId.Value] = sessionId;

            var (accounts, transactions) = await ParseSessionAccountsAsync(
                doc.RootElement,
                DateTime.UtcNow.AddDays(-90),
                ct);
            if (accounts.Count == 0)
                return await FallbackDemoAsync(connectionId, ct, sessionId);

            return new BankSyncResult(connectionId, accounts, transactions, sessionId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Enable Banking CompleteConnection failed; falling back to demo.");
            return await FallbackDemoAsync(connectionId, ct);
        }
    }

    public async Task<BankSyncResult> SyncAsync(BankConnectionId connectionId, CancellationToken ct = default)
    {
        if (!HasCredentials)
            return await _demo.SyncAsync(connectionId, ct);

        var connection = await ResolveConnectionAsync(connectionId, ct);
        var sessionId = connection?.ExternalConnectionId;
        if (string.IsNullOrWhiteSpace(sessionId)
            && SessionByConnection.TryGetValue(connectionId.Value, out var cached))
            sessionId = cached;

        if (string.IsNullOrWhiteSpace(sessionId))
            return await _demo.SyncAsync(connectionId, ct);

        try
        {
            await ApplyAuthHeaderAsync(ct);
            using var response = await _http.GetAsync($"sessions/{Uri.EscapeDataString(sessionId)}", ct);
            if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized
                or System.Net.HttpStatusCode.Forbidden)
            {
                _logger.LogWarning(
                    "Enable Banking sync requires reauth for {ConnectionId}: {Status}",
                    connectionId.Value,
                    response.StatusCode);
                if (connection is not null)
                    connection.MarkRequiresReauth();
                return new BankSyncResult(connectionId, [], [], sessionId, RequiresReauth: true);
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Enable Banking sync failed for {ConnectionId}: {Status}",
                    connectionId.Value,
                    response.StatusCode);
                return await _demo.SyncAsync(connectionId, ct);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var dateFrom = connection?.LastSyncedAt?.UtcDateTime.AddDays(-1)
                           ?? DateTime.UtcNow.AddDays(-90);
            var (accounts, transactions) = await ParseSessionAccountsAsync(doc.RootElement, dateFrom, ct);
            if (accounts.Count == 0)
                return await _demo.SyncAsync(connectionId, ct);

            SessionByConnection[connectionId.Value] = sessionId;
            return new BankSyncResult(connectionId, accounts, transactions, sessionId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Enable Banking Sync failed; falling back to demo.");
            return await _demo.SyncAsync(connectionId, ct);
        }
    }

    private async Task<BankConnection?> ResolveConnectionAsync(BankConnectionId connectionId, CancellationToken ct)
    {
        if (_tenantContext.HasTenant)
            return await _connections.GetByIdAsync(connectionId, _tenantContext.TenantId, ct);
        return await _connections.FindByIdAsync(connectionId, ct);
    }

    public Task<string> GetReconnectUrlAsync(BankConnectionId connectionId, CancellationToken ct = default)
    {
        if (!HasCredentials)
            return _demo.GetReconnectUrlAsync(connectionId, ct);

        var baseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl)
            ? "https://api.enablebanking.com"
            : _options.BaseUrl.TrimEnd('/');
        return Task.FromResult($"{baseUrl}/auth/reconnect?connection_id={connectionId.Value}");
    }

    public async Task<BankWebhookProcessResult> ProcessWebhookAsync(
        string provider,
        string payload,
        IDictionary<string, string> headers,
        CancellationToken ct = default)
    {
        if (!VerifyWebhookSecret(headers))
            return SoftFail("Invalid or missing webhook secret.");

        if (string.IsNullOrWhiteSpace(payload))
            return SoftFail("Empty webhook payload.");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(payload);
        }
        catch (JsonException)
        {
            return SoftFail("Invalid JSON webhook payload.");
        }

        using (doc)
        {
            var root = doc.RootElement;
            var connection = await ResolveConnectionFromPayloadAsync(root, ct);
            if (connection is null)
                return SoftFail("Incomplete webhook payload: could not resolve bank connection.");

            var tenant = await _tenants.GetByIdAsync(connection.TenantId, ct);
            _tenantContext.SetTenant(connection.TenantId, tenant?.SchemaName);

            var sync = await SyncAsync(connection.Id, ct);
            var eventName = TryGetString(root, "event")
                            ?? TryGetString(root, "type")
                            ?? "unknown";

            return new BankWebhookProcessResult(
                connection.Id,
                connection.TenantId,
                sync.Transactions.Count,
                $"Processed Enable Banking webhook event '{eventName}'.",
                Success: true,
                Sync: sync);
        }
    }

    private bool VerifyWebhookSecret(IDictionary<string, string> headers)
    {
        if (string.IsNullOrWhiteSpace(_options.WebhookSecret))
            return true;

        var provided = FindHeader(headers, "X-EnableBanking-Signature")
                       ?? FindHeader(headers, "X-Webhook-Secret");
        return string.Equals(provided, _options.WebhookSecret, StringComparison.Ordinal);
    }

    private static string? FindHeader(IDictionary<string, string> headers, string name)
    {
        foreach (var pair in headers)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
                return pair.Value;
        }

        return null;
    }

    private async Task<BankConnection?> ResolveConnectionFromPayloadAsync(JsonElement root, CancellationToken ct)
    {
        var connectionRaw = TryGetString(root, "connectionId")
                            ?? TryGetString(root, "connection_id")
                            ?? TryGetString(root, "session_id")
                            ?? TryGetString(root, "sessionId");

        if (string.IsNullOrWhiteSpace(connectionRaw))
            return null;

        if (Guid.TryParse(connectionRaw, out var connectionGuid))
        {
            var byId = await _connections.FindByIdAsync(BankConnectionId.From(connectionGuid), ct);
            if (byId is not null)
                return byId;
        }

        return await _connections.FindByExternalConnectionIdAsync(connectionRaw, ct);
    }

    private static BankWebhookProcessResult SoftFail(string message) =>
        new(null, null, 0, message, Success: false);

    private async Task<BankConnectionSession> DemoStartAsync(
        TenantId tenantId,
        string provider,
        BankConnectionId connectionId,
        string state,
        CancellationToken ct)
    {
        var demo = await _demo.StartConnectionAsync(tenantId, provider, connectionId, ct);
        // Keep EnableBanking pending map aligned with the demo state used in the URL.
        PendingByState[demo.State] = connectionId;
        PendingByState.TryRemove(state, out _);
        return demo;
    }

    private async Task<BankSyncResult> FallbackDemoAsync(
        BankConnectionId connectionId,
        CancellationToken ct,
        string? externalSessionId = null)
    {
        var demo = await _demo.SyncAsync(connectionId, ct);
        return demo with { ExternalSessionId = externalSessionId ?? connectionId.Value.ToString("N") };
    }

    private async Task<string?> ResolveSessionIdAsync(BankConnectionId connectionId, CancellationToken ct)
    {
        var connection = await ResolveConnectionAsync(connectionId, ct);
        if (!string.IsNullOrWhiteSpace(connection?.ExternalConnectionId))
            return connection.ExternalConnectionId;

        return SessionByConnection.TryGetValue(connectionId.Value, out var cached) ? cached : null;
    }

    private Task ApplyAuthHeaderAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var jwt = EnableBankingJwt.Create(_options);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return Task.CompletedTask;
    }

    private async Task<(List<SyncedAccount> Accounts, List<SyncedTransaction> Transactions)> ParseSessionAccountsAsync(
        JsonElement root,
        DateTime dateFrom,
        CancellationToken ct)
    {
        var accounts = new List<SyncedAccount>();
        var transactions = new List<SyncedTransaction>();

        if (!TryGetArray(root, "accounts", out var accountsEl))
            return (accounts, transactions);

        foreach (var accountEl in accountsEl.EnumerateArray())
        {
            var uid = TryGetString(accountEl, "uid")
                      ?? TryGetString(accountEl, "identification_hash")
                      ?? Guid.NewGuid().ToString("N");
            var iban = TryGetNestedString(accountEl, "account_id", "iban")
                       ?? TryGetString(accountEl, "iban")
                       ?? string.Empty;
            if (string.IsNullOrWhiteSpace(iban))
                continue;

            var currency = ParseCurrency(TryGetString(accountEl, "currency"));
            var bankName = TryGetNestedString(accountEl, "account_servicer", "name")
                           ?? TryGetString(accountEl, "name")
                           ?? TryGetString(accountEl, "details")
                           ?? "Enable Banking";
            var balance = await FetchBalanceAsync(uid, ct);
            var localAccountId = BankAccountId.New();
            accounts.Add(new SyncedAccount(uid, iban, bankName, currency, balance));

            foreach (var tx in await FetchTransactionsAsync(uid, localAccountId, currency, dateFrom, ct))
                transactions.Add(tx);
        }

        return (accounts, transactions);
    }

    private async Task<decimal> FetchBalanceAsync(string accountUid, CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync($"accounts/{Uri.EscapeDataString(accountUid)}/balances", ct);
            if (!response.IsSuccessStatusCode)
                return 0m;

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (!TryGetArray(doc.RootElement, "balances", out var balances))
                return 0m;

            foreach (var balance in balances.EnumerateArray())
            {
                var amountStr = TryGetNestedString(balance, "balance_amount", "amount")
                                ?? TryGetString(balance, "amount");
                if (decimal.TryParse(amountStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount))
                    return amount;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to fetch balances for {AccountUid}", accountUid);
        }

        return 0m;
    }

    private async Task<List<SyncedTransaction>> FetchTransactionsAsync(
        string accountUid,
        BankAccountId bankAccountId,
        Currency currency,
        DateTime dateFrom,
        CancellationToken ct)
    {
        var result = new List<SyncedTransaction>();
        try
        {
            var from = dateFrom.ToString("yyyy-MM-dd");
            using var response = await _http.GetAsync(
                $"accounts/{Uri.EscapeDataString(accountUid)}/transactions?date_from={from}",
                ct);
            if (!response.IsSuccessStatusCode)
                return result;

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (!TryGetArray(doc.RootElement, "transactions", out var txs))
                return result;

            foreach (var tx in txs.EnumerateArray())
            {
                var amountStr = TryGetNestedString(tx, "transaction_amount", "amount");
                var currencyStr = TryGetNestedString(tx, "transaction_amount", "currency");
                if (!decimal.TryParse(amountStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount))
                    continue;

                var indicator = TryGetString(tx, "credit_debit_indicator");
                if (string.Equals(indicator, "DBIT", StringComparison.OrdinalIgnoreCase))
                    amount = -Math.Abs(amount);
                else if (string.Equals(indicator, "CRDT", StringComparison.OrdinalIgnoreCase))
                    amount = Math.Abs(amount);

                var description = TryGetFirstArrayString(tx, "remittance_information")
                                  ?? TryGetNestedString(tx, "creditor", "name")
                                  ?? TryGetNestedString(tx, "debtor", "name")
                                  ?? TryGetString(tx, "entry_reference")
                                  ?? "Transaction";

                var bookedAt = ParseDate(
                    TryGetString(tx, "booking_date")
                    ?? TryGetString(tx, "value_date")
                    ?? TryGetString(tx, "transaction_date"));

                var externalId = TryGetString(tx, "entry_reference")
                                 ?? TryGetString(tx, "transaction_id")
                                 ?? Guid.NewGuid().ToString("N");

                var txCurrency = string.IsNullOrWhiteSpace(currencyStr) ? currency : ParseCurrency(currencyStr);
                result.Add(new SyncedTransaction(
                    externalId,
                    bankAccountId,
                    amount,
                    txCurrency,
                    description,
                    bookedAt));
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to fetch transactions for {AccountUid}", accountUid);
        }

        return result;
    }

    private static Currency ParseCurrency(string? value) =>
        Enum.TryParse<Currency>(value, ignoreCase: true, out var currency) ? currency : Currency.EUR;

    private static DateTimeOffset ParseDate(string? value)
    {
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
            return dto;
        if (DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return DateTimeOffset.UtcNow;
    }

    private static string? TryGetString(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object
        && el.TryGetProperty(name, out var prop)
        && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static string? TryGetNestedString(JsonElement el, string parent, string child) =>
        el.ValueKind == JsonValueKind.Object
        && el.TryGetProperty(parent, out var parentEl)
            ? TryGetString(parentEl, child)
            : null;

    private static bool TryGetArray(JsonElement el, string name, out JsonElement array)
    {
        array = default;
        if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty(name, out var prop))
            return false;
        if (prop.ValueKind != JsonValueKind.Array)
            return false;
        array = prop;
        return true;
    }

    private static string? TryGetFirstArrayString(JsonElement el, string name)
    {
        if (!TryGetArray(el, name, out var array))
            return null;
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
                return item.GetString();
        }

        return null;
    }
}
