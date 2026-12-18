using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Notifications.Domain.Notifications;

namespace PayLink.Modules.Notifications.Infrastructure.Persistence;

public static class NotificationsSeeder
{
    public static async Task SeedAsync(
        NotificationsDbContext db,
        IReadOnlyDictionary<string, string> userIdsByEmail,
        IReadOnlyList<int> billerServiceIds,
        CancellationToken cancellationToken = default)
    {
        if (billerServiceIds.Count == 0 || await db.Notifications.AnyAsync(cancellationToken))
        {
            return;
        }

        userIdsByEmail.TryGetValue("customer1@paylink.local", out var customer1Id);
        userIdsByEmail.TryGetValue("customer2@paylink.local", out var customer2Id);

        if (string.IsNullOrWhiteSpace(customer1Id) || string.IsNullOrWhiteSpace(customer2Id))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var s1 = billerServiceIds[0];
        var s2 = billerServiceIds.Count > 1 ? billerServiceIds[1] : s1;

        var n1 = Notification.CreatePending(
            "SEED-PAY-001",
            customer1Id,
            s1,
            NotificationChannel.Email,
            "customer1@paylink.local",
            "Payment Completed",
            "Your electricity bill payment of 250.00 EGP was completed.",
            now.AddDays(-5));
        n1.MarkSent(now.AddDays(-5).AddSeconds(5));

        var n2 = Notification.CreatePending(
            "SEED-PAY-002",
            customer1Id,
            s2,
            NotificationChannel.SMS,
            "+201011111111",
            "Water Bill Receipt",
            "Your water bill payment of 120.00 EGP succeeded.",
            now.AddDays(-3));
        n2.MarkSent(now.AddDays(-3).AddSeconds(3));

        var n3 = Notification.CreatePending(
            "SEED-PAY-003",
            customer2Id,
            s1,
            NotificationChannel.Email,
            "customer2@paylink.local",
            "Payment Failed",
            "Your mobile top-up of 50.00 EGP failed due to biller timeout.",
            now.AddDays(-2));

        db.Notifications.AddRange(n1, n2, n3);
        await db.SaveChangesAsync(cancellationToken);
    }
}
