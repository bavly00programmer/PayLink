using PayLink.Modules.BillerCatalog.Domain.Entities;

namespace PayLink.Tests.BillerCatalog;

public sealed class BillerDomainTests
{
    [Fact]
    public void New_Biller_Is_Active_And_Normalizes_Code()
    {
        var biller = Biller.Create("Electricity Company", "electroco");

        Assert.True(biller.IsActive);
        Assert.Equal("ELECTROCO", biller.Code);
    }

    [Fact]
    public void Biller_Service_Validates_Amount_Range()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BillerService.Create(1, "Electricity", "ELEC", 10m, 5m));
    }

    [Fact]
    public void Service_Can_Declare_Required_Input_Fields()
    {
        var service = BillerService.Create(1, "Electricity", "ELEC", 5m, 10_000m);

        var field = service.AddRequiredInputField("meterNumber", "Meter Number", "string", true);

        Assert.Equal("meterNumber", field.FieldName);
        Assert.True(field.IsRequired);
    }
}
