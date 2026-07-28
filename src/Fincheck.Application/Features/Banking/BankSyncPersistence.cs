using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Domain.Entities;
using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Features.Banking;

internal static class BankSyncPersistence
{
    public static async Task PersistAsync(
        TenantId tenantId,
        BankSyncResult sync,
        IBankAccountRepository accounts,
        IBankTransactionRepository transactions,
        IClock clock,
        CancellationToken ct,
        bool createAccountsIfMissing = true)
    {
        var existingAccounts = (await accounts.ListByTenantAsync(tenantId, ct)).ToList();
        var workingAccounts = existingAccounts
            .Where(a => a.BankConnectionId == sync.ConnectionId)
            .ToList();

        var accountByExternal = new Dictionary<string, BankAccount>(StringComparer.OrdinalIgnoreCase);

        foreach (var syncedAccount in sync.Accounts)
        {
            var match = FindAccount(workingAccounts, existingAccounts, syncedAccount);

            if (match is not null)
            {
                match.UpdateBalance(Money.FromSigned(syncedAccount.Balance, syncedAccount.Currency), clock.UtcNow);
                match.SetExternalAccountId(syncedAccount.ExternalAccountId);
                if (!workingAccounts.Contains(match))
                    workingAccounts.Add(match);
                accountByExternal[syncedAccount.ExternalAccountId] = match;
                continue;
            }

            if (!createAccountsIfMissing)
                continue;

            var ibanResult = Iban.Create(syncedAccount.Iban);
            if (ibanResult.IsFailure)
                continue;

            var balance = Money.FromSigned(syncedAccount.Balance, syncedAccount.Currency);
            var entity = BankAccount.Create(
                tenantId,
                sync.ConnectionId,
                ibanResult.Value,
                syncedAccount.BankName,
                syncedAccount.Currency,
                balance,
                externalAccountId: syncedAccount.ExternalAccountId);
            entity.UpdateBalance(balance, clock.UtcNow);
            await accounts.AddAsync(entity, ct);
            workingAccounts.Add(entity);
            accountByExternal[syncedAccount.ExternalAccountId] = entity;
        }

        // Map ephemeral sync BankAccountIds (from aggregator) → persisted accounts by index / external id.
        var syncAccountIds = sync.Transactions.Select(t => t.BankAccountId).Distinct().ToList();
        var remap = new Dictionary<BankAccountId, BankAccountId>();

        // Prefer mapping via account order in sync.Accounts
        for (var i = 0; i < sync.Accounts.Count; i++)
        {
            var synced = sync.Accounts[i];
            if (!accountByExternal.TryGetValue(synced.ExternalAccountId, out var persisted))
                continue;

            // Transactions use a fresh BankAccountId per account in ParseSessionAccountsAsync
            // Match by reconstructing: txs for account i used localAccountId from that loop.
            // Fallback: remap by position among distinct tx account ids.
        }

        if (workingAccounts.Count == 1)
        {
            foreach (var id in syncAccountIds)
                remap[id] = workingAccounts[0].Id;
        }
        else
        {
            for (var i = 0; i < Math.Min(syncAccountIds.Count, workingAccounts.Count); i++)
                remap[syncAccountIds[i]] = workingAccounts[i].Id;
        }

        foreach (var tx in sync.Transactions)
        {
            if (!remap.TryGetValue(tx.BankAccountId, out var accountId))
            {
                if (workingAccounts.Count == 0)
                    continue;
                accountId = workingAccounts[0].Id;
            }

            await transactions.AddAsync(
                BankTransaction.Create(
                    tenantId,
                    accountId,
                    Money.FromSigned(tx.Amount, tx.Currency),
                    tx.Description,
                    tx.BookedAt),
                ct);
        }
    }

    private static BankAccount? FindAccount(
        IReadOnlyList<BankAccount> working,
        IReadOnlyList<BankAccount> all,
        SyncedAccount synced)
    {
        if (!string.IsNullOrWhiteSpace(synced.ExternalAccountId))
        {
            var byExt = working.FirstOrDefault(a =>
                            string.Equals(a.ExternalAccountId, synced.ExternalAccountId, StringComparison.OrdinalIgnoreCase))
                        ?? all.FirstOrDefault(a =>
                            string.Equals(a.ExternalAccountId, synced.ExternalAccountId, StringComparison.OrdinalIgnoreCase));
            if (byExt is not null)
                return byExt;
        }

        return working.FirstOrDefault(a =>
                   string.Equals(a.Iban.Value, synced.Iban, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(a =>
                   string.Equals(a.Iban.Value, synced.Iban, StringComparison.OrdinalIgnoreCase));
    }
}
