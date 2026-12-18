using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public static class PaymentProcessingSeeder
{
    public static async Task SeedAsync(
        PaymentProcessingDbContext db,
        IReadOnlyDictionary<string, string> userIdsByEmail,
        IReadOnlyList<int> billerServiceIds,
        CancellationToken cancellationToken = default)
    {
        if (billerServiceIds.Count == 0)
        {
            return;
        }

        string[] seedKeys = ["seed-pay-001", "seed-pay-002", "seed-pay-003", "seed-pay-004", "seed-pay-005"];
        var existingKeys = await db.Payments
            .Where(p => seedKeys.Contains(p.IdempotencyKey))
            .Select(p => p.IdempotencyKey)
            .ToHashSetAsync(cancellationToken);

        if (existingKeys.Count == seedKeys.Length)
        {
            return;
        }

        userIdsByEmail.TryGetValue("customer1@paylink.local", out var customer1Id);
        userIdsByEmail.TryGetValue("customer2@paylink.local", out var customer2Id);
        userIdsByEmail.TryGetValue("agent1@paylink.local", out var agent1Id);
        userIdsByEmail.TryGetValue("agent2@paylink.local", out var agent2Id);

        if (string.IsNullOrWhiteSpace(customer1Id) || string.IsNullOrWhiteSpace(customer2Id))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var s1 = billerServiceIds[0];
        var s2 = billerServiceIds.Count > 1 ? billerServiceIds[1] : s1;
        var s3 = billerServiceIds.Count > 2 ? billerServiceIds[2] : s1;
        var s4 = billerServiceIds.Count > 3 ? billerServiceIds[3] : s1;

        var p1 = Payment.Create(customer1Id, "seed-pay-001", s1, 250.00m, 5.00m, agentId: null, promotionApplied: false, createdAt: now.AddDays(-5));
        p1.HoldFunds();
        p1.SendToBiller();
        p1.Complete();

        var p2 = Payment.Create(customer1Id, "seed-pay-002", s2, 120.00m, 2.50m, agentId: agent1Id, promotionApplied: true, createdAt: now.AddDays(-3));
        p2.HoldFunds();
        p2.SendToBiller();
        p2.Complete();

        var p3 = Payment.Create(customer2Id, "seed-pay-003", s3, 50.00m, 1.50m, agentId: null, promotionApplied: false, createdAt: now.AddDays(-2));
        p3.HoldFunds();
        p3.SendToBiller();
        p3.Fail();
        p3.SetFailureReason("Biller timeout during confirmation");

        var p4 = Payment.Create(customer2Id, "seed-pay-004", s4, 450.00m, 9.00m, agentId: agent2Id, promotionApplied: false, createdAt: now.AddDays(-1));
        p4.HoldFunds();
        p4.SendToBiller();
        p4.Complete();

        var p5 = Payment.Create(customer1Id, "seed-pay-005", s1, 310.00m, 6.20m, agentId: agent1Id, promotionApplied: false, createdAt: now.AddHours(-6));
        p5.HoldFunds();
        p5.SendToBiller();

        var records = new[] { p1, p2, p3, p4, p5 }
            .Where(p => !existingKeys.Contains(p.IdempotencyKey))
            .Select(p => new PaymentRecord
            {
                Reference = p.Reference,
                CustomerId = p.CustomerId,
                IdempotencyKey = p.IdempotencyKey,
                BillerServiceId = p.BillerServiceId,
                AgentId = p.AgentId,
                PromotionApplied = p.PromotionApplied,
                FailureReason = p.FailureReason,
                BillAmount = p.BillAmount,
                FeeAmount = p.FeeAmount,
                Status = p.Status,
                CreatedAt = p.History[0].OccurredAt,
                History = p.History.Select(h => new PaymentHistoryRecord
                {
                    Status = h.Status,
                    OccurredAt = h.OccurredAt
                }).ToList()
            });

        db.Payments.AddRange(records);
        await db.SaveChangesAsync(cancellationToken);
    }
}
