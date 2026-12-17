using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

public static class BillerCatalogSeeder
{
    public static async Task SeedAsync(BillerCatalogDbContext db, CancellationToken cancellationToken = default)
    {
        var existingCodes = await db.Billers
            .Select(b => b.Code)
            .ToListAsync(cancellationToken);

        var existingSet = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);

        foreach (var biller in CreateSeedBillers())
        {
            if (!existingSet.Contains(biller.Code))
            {
                db.Billers.Add(biller);
            }
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static IReadOnlyList<Biller> CreateSeedBillers()
    {
        var electro = Biller.Create("ELECTROCO", "ElectroCo");
        electro.AddService(
            "ELECTRO_BILL",
            "Electricity Bill",
            ServiceFeeCategory.Electricity,
            BillerIntegrationMode.LiveSync,
            10.00m,
            10000.00m,
            [RequiredInputField.Create("MeterNumber", "Meter Number", "string", isRequired: true)]);

        var aqua = Biller.Create("AQUACO", "AquaCo");
        aqua.AddService(
            "AQUA_BILL",
            "Water Bill",
            ServiceFeeCategory.Water,
            BillerIntegrationMode.LiveSync,
            10.00m,
            10000.00m,
            [RequiredInputField.Create("AccountNumber", "Account Number", "string", isRequired: true)]);

        var topUp = Biller.Create("TOPUPNET", "TopUpNet");
        topUp.AddService(
            "TOPUP_MOBILE",
            "Mobile Top-Up",
            ServiceFeeCategory.MobileTopUp,
            BillerIntegrationMode.LiveAsync,
            5.00m,
            1000.00m,
            [RequiredInputField.Create("MobileNumber", "Mobile Number", "phone", isRequired: true)]);

        var netCo = Biller.Create("NETCO", "NetCo");
        netCo.AddService(
            "NETCO_BILL",
            "Internet Bill",
            ServiceFeeCategory.Internet,
            BillerIntegrationMode.Batch,
            20.00m,
            5000.00m,
            [RequiredInputField.Create("AccountNumber", "Account Number", "string", isRequired: true)]);

        return [electro, aqua, topUp, netCo];
    }
}
