using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Modules.Accounts.Infrastructure.Services;

public sealed class CustomerRiskProfileProvider(AccountsDbContext db, TimeProvider clock)
    : ICustomerRiskProfileProvider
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
            return new CustomerRiskProfile(IsVerified: false, IsBlocked: true);

        var blockedByFlag = user.IsBlocked;
        var blockedUntilActive = user.BlockedUntilUtc.HasValue
            && user.BlockedUntilUtc.Value > clock.GetUtcNow().UtcDateTime;

        return new CustomerRiskProfile(
            IsVerified: customer.VerificationLevel == VerificationLevel.Verified,
            IsBlocked: blockedByFlag || blockedUntilActive);
    }
}
