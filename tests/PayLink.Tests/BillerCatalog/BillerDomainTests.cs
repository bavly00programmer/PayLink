using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Tests.BillerCatalog;

public sealed class BillerDomainTests
{
    [Fact]
    public void Create_Biller_Normalizes_Code_And_Starts_Active_By_Default()
    {
        var biller = Biller.Create(" electroco ", " ElectroCo ");

        Assert.Equal("ELECTROCO", biller.Code);
        Assert.Equal("ElectroCo", biller.Name);
        Assert.True(biller.IsActive);
        Assert.Empty(biller.Services);
    }

    [Theory]
    [InlineData("", "ElectroCo")]
    [InlineData("   ", "ElectroCo")]
    [InlineData("ELECTROCO", "")]
    [InlineData("ELECTROCO", "   ")]
    public void Create_Biller_With_Blank_Code_Or_Name_Throws(string code, string name)
    {
        Assert.Throws<ArgumentException>(() => Biller.Create(code, name));
    }

    [Fact]
    public void AddService_Validates_Amount_Bounds_And_Stores_Required_Inputs()
    {
        var biller = Biller.Create("ELECTROCO", "ElectroCo");

        var service = biller.AddService(
            code: " electro_bill ",
            name: "Electricity Bill",
            feeCategory: ServiceFeeCategory.Electricity,
            integrationMode: BillerIntegrationMode.LiveSync,
            minAmount: 10m,
            maxAmount: 10000m,
            requiredInputFields:
            [
                RequiredInputField.Create("MeterNumber", "Meter Number", "string", isRequired: true)
            ]);

        Assert.Equal("ELECTRO_BILL", service.Code);
        Assert.Equal("Electricity Bill", service.Name);
        Assert.Equal(ServiceFeeCategory.Electricity, service.FeeCategory);
        Assert.Equal(BillerIntegrationMode.LiveSync, service.IntegrationMode);
        Assert.Equal(10m, service.MinAmount);
        Assert.Equal(10000m, service.MaxAmount);
        Assert.True(service.IsActive);
        Assert.Single(service.RequiredInputFields);
        Assert.Equal("MeterNumber", service.RequiredInputFields[0].FieldName);
    }

    [Fact]
    public void AddService_With_MinAmount_Greater_Than_MaxAmount_Throws()
    {
        var biller = Biller.Create("AQUACO", "AquaCo");

        Assert.Throws<ArgumentException>(() => biller.AddService(
            code: "WATER_BILL",
            name: "Water Bill",
            feeCategory: ServiceFeeCategory.Water,
            integrationMode: BillerIntegrationMode.LiveSync,
            minAmount: 500m,
            maxAmount: 100m,
            requiredInputFields: []));
    }

    [Fact]
    public void SetActive_Toggles_Biller_And_Service_Active_Status()
    {
        var biller = Biller.Create("NETCO", "NetCo");
        var service = biller.AddService(
            "NETCO_BATCH",
            "Internet Bill",
            ServiceFeeCategory.Internet,
            BillerIntegrationMode.Batch,
            10m,
            5000m,
            [RequiredInputField.Create("AccountNumber", "Account Number", "string", true)]);

        biller.SetActive(false);
        service.SetActive(false);

        Assert.False(biller.IsActive);
        Assert.False(service.IsActive);

        biller.SetActive(true);
        service.SetActive(true);

        Assert.True(biller.IsActive);
        Assert.True(service.IsActive);
    }
}
