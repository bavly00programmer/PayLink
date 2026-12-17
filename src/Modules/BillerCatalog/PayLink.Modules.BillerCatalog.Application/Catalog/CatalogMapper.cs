using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Modules.BillerCatalog.Application.Catalog;

public static class CatalogMapper
{
    public static BillerSummary ToBillerSummary(Biller biller) => new(
        biller.Id,
        biller.Code,
        biller.Name,
        biller.IsActive,
        biller.Services.Select(s => ToServiceDetails(biller, s)).ToList());

    public static BillerServiceDetails ToServiceDetails(Biller biller, BillerService service) => new(
        service.Id,
        biller.Id,
        biller.Code,
        biller.Name,
        biller.IsActive,
        service.Code,
        service.Name,
        service.FeeCategory,
        service.IntegrationMode,
        service.MinAmount,
        service.MaxAmount,
        service.IsActive,
        service.RequiredInputFields
            .Select(f => new RequiredInputFieldDto(f.FieldName, f.DisplayName, f.DataType, f.IsRequired))
            .ToList());
}
