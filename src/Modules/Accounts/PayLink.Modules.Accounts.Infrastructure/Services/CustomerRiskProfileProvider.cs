using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Modules.Accounts.Infrastructure.Services;

public sealed class CustomerRiskProfileProvider(AccountsDbContext db, TimeProvider clock)
    : ICustomerRiskProfileProvider, ITemporaryAccountLock
{
    public async Task<CustomerRiskProfile> GetAsync(
        string customerId,
        CancellationToken cancellationToken = default)
    {
        var customer = await db.CustomerProfiles.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == customerId, cancellationToken);

        var user = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == customerId, cancellationToken);

        // Fail closed: an unknown/non-customer identity must not be allowed to pay.
        if (customer is null || user is null)
            return new CustomerRiskProfile(IsVerified: false, IsBlocked: true, BlockReason: "Account is blocked");

        var now = clock.GetUtcNow().UtcDateTime;
        var blockedByFlag = user.IsBlocked;
        var blockedUntilActive = user.BlockedUntilUtc.HasValue && user.BlockedUntilUtc.Value > now;
        var reason = blockedByFlag
            ? "Account is blocked"
            : blockedUntilActive
                ? $"Account is temporarily locked until {user.BlockedUntilUtc!.Value:O}"
                : null;

        return new CustomerRiskProfile(
            IsVerified: customer.VerificationLevel == VerificationLevel.Verified,
            IsBlocked: blockedByFlag || blockedUntilActive,
            BlockReason: reason);
    }

    public async Task LockAsync(
        string customerId,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(customerId) || duration <= TimeSpan.Zero)
            return;

        var user = await db.Users.SingleOrDefaultAsync(x => x.Id == customerId, cancellationToken);
        if (user is null) return;

        var until = clock.GetUtcNow().UtcDateTime.Add(duration);
        if (!user.BlockedUntilUtc.HasValue || user.BlockedUntilUtc.Value < until)
        {
            user.BlockedUntilUtc = until;
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
