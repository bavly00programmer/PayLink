using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.Accounts.Application.Wallet;
using PayLink.Modules.Accounts.Domain.Entities;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Accounts.Infrastructure.Persistence;

namespace PayLink.Modules.Accounts.Infrastructure.Services;

public sealed class WalletService(AccountsDbContext db, TimeProvider clock, IAuditLogger? audit = null) : IWalletService
{
    private readonly IAuditLogger _audit = audit ?? new NoOpAuditLogger();
    public async Task<WalletBalanceDto?> GetBalanceAsync(
        string ownerUserId,
        CancellationToken cancellationToken = default)
    {
        var wallet = await db.Wallets.AsNoTracking()
            .SingleOrDefaultAsync(x => x.OwnerUserId == ownerUserId, cancellationToken);
        if (wallet is null) return null;

        var ledgerEntries = db.LedgerEntries.AsNoTracking().Where(x => x.WalletId == wallet.Id);
        decimal available;
        decimal held;

        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var entries = await ledgerEntries
                .Select(x => new { x.BalanceBucket, x.Amount })
                .ToListAsync(cancellationToken);
            available = entries.Where(x => x.BalanceBucket == BalanceBucket.Available).Sum(x => x.Amount);
            held = entries.Where(x => x.BalanceBucket == BalanceBucket.Held).Sum(x => x.Amount);
        }
        else
        {
            var totals = await ledgerEntries
                .GroupBy(x => x.BalanceBucket)
                .Select(group => new { Bucket = group.Key, Amount = group.Sum(x => x.Amount) })
                .ToListAsync(cancellationToken);

            available = totals.Where(x => x.Bucket == BalanceBucket.Available).Select(x => x.Amount).FirstOrDefault();
            held = totals.Where(x => x.Bucket == BalanceBucket.Held).Select(x => x.Amount).FirstOrDefault();
        }
        return new WalletBalanceDto(wallet.OwnerUserId, wallet.Currency, available, held);
    }

    public async Task<IReadOnlyList<LedgerEntryDto>> GetLedgerAsync(
        string ownerUserId,
        CancellationToken cancellationToken = default)
    {
        var walletId = await db.Wallets.AsNoTracking()
            .Where(x => x.OwnerUserId == ownerUserId)
            .Select(x => (int?)x.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (walletId is null) return [];

        return await db.LedgerEntries.AsNoTracking()
            .Where(x => x.WalletId == walletId.Value)
            .OrderByDescending(x => x.Id)
            .Select(x => new LedgerEntryDto(
                x.Id, x.Amount, x.EntryType, x.BalanceBucket,
                x.ReferenceType, x.ReferenceId, x.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<WalletTopUpResult> TopUpAsync(
        string ownerUserId,
        decimal amount,
        TopUpMethod method,
        string? agentUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount), "Top-up amount must be positive.");
        if (!Enum.IsDefined(method)) throw new ArgumentOutOfRangeException(nameof(method));
        if (method == TopUpMethod.AgentCash && string.IsNullOrWhiteSpace(agentUserId))
            throw new ArgumentException("Agent id is required for agent cash top-ups.", nameof(agentUserId));
        if (method == TopUpMethod.SimulatedCard && agentUserId is not null)
            throw new ArgumentException("Agent id must not be supplied for simulated card top-ups.", nameof(agentUserId));

        var normalizedAmount = decimal.Round(amount, 2, MidpointRounding.ToEven);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var locked = await db.Wallets
            .Where(x => x.OwnerUserId == ownerUserId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.LockVersion, x => x.LockVersion + 1),
                cancellationToken);

        if (locked == 0)
            throw new KeyNotFoundException($"Wallet for user '{ownerUserId}' was not found.");

        var wallet = await db.Wallets.AsNoTracking()
            .SingleAsync(x => x.OwnerUserId == ownerUserId, cancellationToken);
        var availableBefore = await db.LedgerEntries.Where(x => x.WalletId == wallet.Id && x.BalanceBucket == BalanceBucket.Available)
            .Select(x => x.Amount).ToListAsync(cancellationToken);
        var balanceBefore = availableBefore.Sum();

        if (method == TopUpMethod.AgentCash)
        {
            var agentExists = await db.AgentProfiles.AnyAsync(x => x.UserId == agentUserId, cancellationToken);
            if (!agentExists) throw new InvalidOperationException("The supplied agent does not exist.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var reference = $"TOP-{Guid.NewGuid():N}";
        var topUp = WalletTopUp.Complete(wallet.Id, normalizedAmount, method, reference, agentUserId, now);

        db.WalletTopUps.Add(topUp);
        db.LedgerEntries.Add(LedgerEntry.Create(
            wallet.Id, normalizedAmount, LedgerEntryType.TopUp, BalanceBucket.Available,
            "WalletTopUp", reference, now));

        await db.SaveChangesAsync(cancellationToken);
        await _audit.LogInTransactionAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(),
            new AuditEntry(agentUserId ?? ownerUserId, "WalletToppedUp", "Wallet", wallet.Id.ToString(),
                clock.GetUtcNow(), JsonSerializer.Serialize(new
                {
                    Reference = reference,
                    Amount = normalizedAmount,
                    Method = method.ToString(),
                    AvailableBalanceBefore = balanceBefore,
                    AvailableBalanceAfter = balanceBefore + normalizedAmount
                })), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new WalletTopUpResult(reference, normalizedAmount, topUp.Status.ToString(), now);
    }
}
