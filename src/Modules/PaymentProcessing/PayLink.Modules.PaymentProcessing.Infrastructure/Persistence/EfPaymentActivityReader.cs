using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed class EfPaymentActivityReader : IPaymentActivityReader
{
    // Statuses where the customer's money is held or already paid (rejected / failed payments never cost anything).
    private static readonly PaymentStatus[] CountsTowardDailyTotal =
    [
        PaymentStatus.FundsHeld,
        PaymentStatus.SentToBiller,
        PaymentStatus.Completed,
        PaymentStatus.Unknown
    ];

    private readonly PaymentProcessingDbContext _db;
    private readonly TimeProvider _clock;

    public EfPaymentActivityReader(PaymentProcessingDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PaymentActivity> GetAsync(string customerId, CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow();
        var startOfDay = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero); // "today" is the UTC day
        var oneMinuteAgo = now.AddMinutes(-1);

        var todayAmounts = await _db.Payments
            .AsNoTracking()
            .Where(p => p.CustomerId == customerId
                        && p.CreatedAt >= startOfDay
                        && CountsTowardDailyTotal.Contains(p.Status))
            .Select(p => p.BillAmount)
            .ToListAsync(cancellationToken);

        var lastMinute = await _db.Payments
            .AsNoTracking()
            .CountAsync(p => p.CustomerId == customerId && p.CreatedAt >= oneMinuteAgo, cancellationToken);

        return new PaymentActivity(todayAmounts.Sum(), lastMinute);
    }
}