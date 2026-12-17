using System.Globalization;
using PayLink.Modules.Notifications.Application.Notifications;

namespace PayLink.Tests.Notifications;

public sealed class NotificationTemplateTests
{
    [Fact]
    public void Completed_Template_Shows_Biller_Reference_And_Invariant_Amounts()
    {
        var previousCulture = Thread.CurrentThread.CurrentCulture;
        try
        {
            // Prove amounts are formatted invariantly, not with the caller's culture.
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            var template = NotificationTemplates.RenderCompleted(
                billerName: "ElectroCo",
                paymentReference: "PAY-1001",
                billAmount: 350m,
                serviceFee: 2.50m,
                totalAmount: 352.50m);

            Assert.Equal("Payment completed", template.Subject);
            Assert.Contains("ElectroCo", template.Message);
            Assert.Contains("PAY-1001", template.Message);
            Assert.Contains("350.00", template.Message);
            Assert.Contains("2.50", template.Message);
            Assert.Contains("352.50", template.Message);
            Assert.DoesNotContain("352,50", template.Message);
            Assert.DoesNotContain("released", template.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previousCulture;
        }
    }

    [Fact]
    public void Failed_Template_Shows_Reason_And_Explicit_Release_Wording()
    {
        var template = NotificationTemplates.RenderFailed(
            billerName: "AquaCo",
            paymentReference: "PAY-2002",
            billAmount: 120m,
            serviceFee: 2.50m,
            totalAmount: 122.50m,
            failureReason: "AquaCo refused the payment: amount exceeds bill amount.");

        Assert.Equal("Payment failed", template.Subject);
        Assert.Contains("AquaCo", template.Message);
        Assert.Contains("PAY-2002", template.Message);
        Assert.Contains("120.00", template.Message);
        Assert.Contains("2.50", template.Message);
        Assert.Contains("122.50", template.Message);
        Assert.Contains("AquaCo refused the payment: amount exceeds bill amount.", template.Message);
        Assert.Contains("released", template.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("failed", template.Message, StringComparison.OrdinalIgnoreCase);
    }
}
