using System.Globalization;

namespace PayLink.Modules.Notifications.Application.Notifications;

public sealed record NotificationTemplate(string Subject, string Message);

/// <summary>
/// FR-22 confirmation and failure wording. Amounts always use invariant ":F2"
/// formatting so customers see "352.50 EGP" regardless of server culture.
/// </summary>
public static class NotificationTemplates
{
    public static NotificationTemplate RenderCompleted(
        string billerName,
        string paymentReference,
        decimal billAmount,
        decimal serviceFee,
        decimal totalAmount)
    {
        var name = NormalizeBillerName(billerName);

        return new NotificationTemplate(
            "Payment completed",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Payment completed: {billAmount:F2} EGP bill amount + {serviceFee:F2} EGP service fee = {totalAmount:F2} EGP total paid to {name}. Reference: {paymentReference}."));
    }

    public static NotificationTemplate RenderFailed(
        string billerName,
        string paymentReference,
        decimal billAmount,
        decimal serviceFee,
        decimal totalAmount,
        string failureReason)
    {
        var name = NormalizeBillerName(billerName);
        var reason = string.IsNullOrWhiteSpace(failureReason) ? "The biller refused the payment." : failureReason.Trim();

        return new NotificationTemplate(
            "Payment failed",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Payment failed: your {totalAmount:F2} EGP payment to {name} was refused (bill amount {billAmount:F2} EGP + service fee {serviceFee:F2} EGP). Reason: {reason} Your held amount has been released back to your wallet. Reference: {paymentReference}."));
    }

    public static NotificationTemplate RenderRefundCredited(string paymentReference, decimal amount)
        => new("Refund credited", string.Create(CultureInfo.InvariantCulture,
            $"Your refund of {amount:F2} EGP for payment {paymentReference} has been credited to your wallet."));

    private static string NormalizeBillerName(string billerName)
        => string.IsNullOrWhiteSpace(billerName) ? "the biller" : billerName.Trim();
}
