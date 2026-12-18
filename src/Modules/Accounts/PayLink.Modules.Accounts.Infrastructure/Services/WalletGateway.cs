using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.Accounts.Domain.Entities;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Modules.Accounts.Infrastructure.Services;

/// <summary>
/// Payment Processing adapter. Every operation is serialized by updating the wallet's
/// LockVersion row inside a serializable transaction. Financial balances are always read
/// from append-only ledger entries, never from a mutable balance column.
/// </summary>
public sealed class WalletGateway(AccountsDbContext db, TimeProvider clock, IAuditLogger? audit = null) : IWalletGateway
{
    private readonly IAuditLogger _audit = audit ?? new NoOpAuditLogger();
    public async Task<bool> TryHoldAsync(
        string customerId,
        string paymentReference,
        decimal amount,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(customerId)) throw new ArgumentException("Customer id is required.", nameof(customerId));
        if (string.IsNullOrWhiteSpace(paymentReference)) throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount));

        var normalizedAmount = decimal.Round(amount, 2, MidpointRounding.ToEven);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var walletLocked = await db.Wallets
            .Where(x => x.OwnerUserId == customerId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.LockVersion, x => x.LockVersion + 1),
                cancellationToken);

        if (walletLocked == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var wallet = await db.Wallets.AsNoTracking()
            .SingleAsync(x => x.OwnerUserId == customerId, cancellationToken);

        var existingHold = await db.WalletHolds.AsNoTracking()
            .SingleOrDefaultAsync(x => x.PaymentReference == paymentReference, cancellationToken);

        if (existingHold is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return existingHold.WalletId == wallet.Id
                && existingHold.Amount == normalizedAmount
                && existingHold.Status == WalletHoldStatus.Active;
        }

        var available = await GetBalanceAsync(wallet.Id, BalanceBucket.Available, cancellationToken);
        var heldBefore = await GetBalanceAsync(wallet.Id, BalanceBucket.Held, cancellationToken);
        if (available < normalizedAmount)
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        db.WalletHolds.Add(WalletHold.Create(wallet.Id, paymentReference, normalizedAmount, now));
        db.LedgerEntries.Add(LedgerEntry.Create(
            wallet.Id, -normalizedAmount, LedgerEntryType.Hold, BalanceBucket.Available,
            "Payment", paymentReference, now));
        db.LedgerEntries.Add(LedgerEntry.Create(
            wallet.Id, normalizedAmount, LedgerEntryType.Hold, BalanceBucket.Held,
            "Payment", paymentReference, now));

        await db.SaveChangesAsync(cancellationToken);
        await _audit.LogInTransactionAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(),
            new AuditEntry(customerId, "WalletFundsHeld", "Wallet", wallet.Id.ToString(),
            clock.GetUtcNow(), JsonSerializer.Serialize(new
            {
                PaymentReference = paymentReference,
                Amount = normalizedAmount,
                AvailableBalanceBefore = available,
                AvailableBalanceAfter = available - normalizedAmount,
                HeldBalanceBefore = heldBefore,
                HeldBalanceAfter = heldBefore + normalizedAmount
            })), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task CreditAgentCommissionAsync(
        string agentId,
        string paymentReference,
        decimal amount,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(agentId)) throw new ArgumentException("Agent id is required.", nameof(agentId));
        if (string.IsNullOrWhiteSpace(paymentReference)) throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount));

        var normalizedAmount = decimal.Round(amount, 2, MidpointRounding.ToEven);
        if (!await db.AgentProfiles.AsNoTracking().AnyAsync(x => x.UserId == agentId, cancellationToken))
            throw new InvalidOperationException($"Agent '{agentId}' does not exist.");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var walletLocked = await db.Wallets
            .Where(x => x.OwnerUserId == agentId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.LockVersion, x => x.LockVersion + 1),
                cancellationToken);

        if (walletLocked == 0)
            throw new InvalidOperationException($"Agent '{agentId}' does not have a wallet.");

        var walletId = await db.Wallets.AsNoTracking()
            .Where(x => x.OwnerUserId == agentId)
            .Select(x => x.Id)
            .SingleAsync(cancellationToken);
        var balanceBefore = await GetBalanceAsync(walletId, BalanceBucket.Available, cancellationToken);
        var existing = await db.LedgerEntries.SingleOrDefaultAsync(x =>
            x.WalletId == walletId
            && x.EntryType == LedgerEntryType.Commission
            && x.ReferenceType == "AgentCommission"
            && x.ReferenceId == paymentReference, cancellationToken);

        if (existing is not null)
        {
            if (existing.Amount != normalizedAmount)
                throw new InvalidOperationException("The payment reference already has a different commission amount.");

            await transaction.CommitAsync(cancellationToken);
            return;
        }

        db.LedgerEntries.Add(LedgerEntry.Create(
            walletId,
            normalizedAmount,
            LedgerEntryType.Commission,
            BalanceBucket.Available,
            "AgentCommission",
            paymentReference,
            clock.GetUtcNow().UtcDateTime));

        await db.SaveChangesAsync(cancellationToken);
        await _audit.LogInTransactionAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(),
            new AuditEntry(agentId, "AgentCommissionCredited", "Wallet", walletId.ToString(),
            clock.GetUtcNow(), JsonSerializer.Serialize(new
            {
                PaymentReference = paymentReference,
                Amount = normalizedAmount,
                AvailableBalanceBefore = balanceBefore,
                AvailableBalanceAfter = balanceBefore + normalizedAmount
            })), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task CreditRefundAsync(string customerId, string refundRequestId, decimal amount, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(customerId)) throw new ArgumentException("Customer id is required.", nameof(customerId));
        if (string.IsNullOrWhiteSpace(refundRequestId)) throw new ArgumentException("Refund request id is required.", nameof(refundRequestId));
        if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount));
        var normalizedAmount = decimal.Round(amount, 2, MidpointRounding.ToEven);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var locked = await db.Wallets.Where(x => x.OwnerUserId == customerId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LockVersion, x => x.LockVersion + 1), cancellationToken);
        if (locked == 0) throw new InvalidOperationException("Customer wallet was not found.");
        var wallet = await db.Wallets.AsNoTracking().SingleAsync(x => x.OwnerUserId == customerId, cancellationToken);
        var balanceBefore = await GetBalanceAsync(wallet.Id, BalanceBucket.Available, cancellationToken);
        var existing = await db.LedgerEntries.SingleOrDefaultAsync(x => x.WalletId == wallet.Id
            && x.EntryType == LedgerEntryType.Refund && x.ReferenceType == "RefundRequest"
            && x.ReferenceId == refundRequestId, cancellationToken);
        if (existing is not null)
        {
            if (existing.Amount != normalizedAmount) throw new InvalidOperationException("Refund request already credited with a different amount.");
            await transaction.CommitAsync(cancellationToken);
            return;
        }
        db.LedgerEntries.Add(LedgerEntry.Create(wallet.Id, normalizedAmount, LedgerEntryType.Refund,
            BalanceBucket.Available, "RefundRequest", refundRequestId, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync(cancellationToken);
        await _audit.LogInTransactionAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(),
            new AuditEntry(customerId, "RefundCredited", "Wallet", wallet.Id.ToString(),
            clock.GetUtcNow(), JsonSerializer.Serialize(new
            {
                RefundRequestId = refundRequestId,
                Amount = normalizedAmount,
                AvailableBalanceBefore = balanceBefore,
                AvailableBalanceAfter = balanceBefore + normalizedAmount
            })), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
    public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
        => CompleteHoldAsync(paymentReference, capture: false, cancellationToken);

    public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
        => CompleteHoldAsync(paymentReference, capture: true, cancellationToken);

    private async Task CompleteHoldAsync(string paymentReference, bool capture, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(paymentReference))
            throw new ArgumentException("Payment reference is required.", nameof(paymentReference));

        // Read the wallet id before beginning the transaction. This read does not take a
        // long-lived lock; the wallet row is locked first inside the transaction below.
        var snapshot = await db.WalletHolds.AsNoTracking()
            .SingleOrDefaultAsync(x => x.PaymentReference == paymentReference, cancellationToken);

        if (snapshot is null) return;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var walletLocked = await db.Wallets
            .Where(x => x.Id == snapshot.WalletId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.LockVersion, x => x.LockVersion + 1),
                cancellationToken);

        if (walletLocked == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var hold = await db.WalletHolds
            .SingleOrDefaultAsync(x => x.PaymentReference == paymentReference, cancellationToken);

        if (hold is null || hold.Status != WalletHoldStatus.Active)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var availableBefore = await GetBalanceAsync(hold.WalletId, BalanceBucket.Available, cancellationToken);
        var heldBefore = await GetBalanceAsync(hold.WalletId, BalanceBucket.Held, cancellationToken);

        var now = clock.GetUtcNow().UtcDateTime;
        var changed = capture ? hold.Capture(now) : hold.Release(now);
        if (!changed)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        db.LedgerEntries.Add(LedgerEntry.Create(
            hold.WalletId,
            -hold.Amount,
            capture ? LedgerEntryType.Capture : LedgerEntryType.Release,
            BalanceBucket.Held,
            "Payment",
            paymentReference,
            now));

        if (!capture)
        {
            db.LedgerEntries.Add(LedgerEntry.Create(
                hold.WalletId,
                hold.Amount,
                LedgerEntryType.Release,
                BalanceBucket.Available,
                "Payment",
                paymentReference,
                now));
        }

        await db.SaveChangesAsync(cancellationToken);
        await _audit.LogInTransactionAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(),
            new AuditEntry("system", capture ? "PaymentFundsCaptured" : "PaymentFundsReleased",
            "Wallet", hold.WalletId.ToString(), clock.GetUtcNow(), JsonSerializer.Serialize(new
            {
                PaymentReference = paymentReference,
                Amount = hold.Amount,
                AvailableBalanceBefore = availableBefore,
                AvailableBalanceAfter = capture ? availableBefore : availableBefore + hold.Amount,
                HeldBalanceBefore = heldBefore,
                HeldBalanceAfter = heldBefore - hold.Amount
            })), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<decimal> GetBalanceAsync(int walletId, BalanceBucket bucket, CancellationToken cancellationToken)
    {
        var entries = db.LedgerEntries
            .Where(x => x.WalletId == walletId && x.BalanceBucket == bucket);

        // SQLite's provider cannot translate decimal SUM. Keep the production SQL Server
        // aggregation in the database and use decimal arithmetic client-side in SQLite tests.
        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var amounts = await entries.Select(x => x.Amount).ToListAsync(cancellationToken);
            return amounts.Sum();
        }

        return await entries.SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
    }
}
