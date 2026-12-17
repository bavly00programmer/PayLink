using PayLink.Modules.Accounts.Domain.Entities;
using PayLink.Modules.Accounts.Domain.Enums;

namespace PayLink.Tests.Accounts;

public sealed class AccountDomainTests
{
    [Fact]
    public void New_Customer_Profile_Starts_At_Basic_Verification()
    {
        var profile = CustomerProfile.Create("customer-1");

        Assert.Equal("customer-1", profile.UserId);
        Assert.Equal(VerificationLevel.Basic, profile.VerificationLevel);
    }

    [Fact]
    public void Customer_Profile_Can_Be_Upgraded_To_Verified()
    {
        var profile = CustomerProfile.Create("customer-2");

        profile.UpgradeToVerified();

        Assert.Equal(VerificationLevel.Verified, profile.VerificationLevel);
    }
}
