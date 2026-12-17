namespace PayLink.Modules.BillerCatalog.Domain.Billers;

public enum BillerIntegrationMode
{
    LiveSync = 0,
    LiveAsync = 1,
    Batch = 2
}

public enum ServiceFeeCategory
{
    Electricity = 0,
    Water = 1,
    MobileTopUp = 2,
    Internet = 3
}
