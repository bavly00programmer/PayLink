using PayLink.Api.Integrations;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Api.Endpoints;

public sealed record BillInquiryEndpointRequest(
    int BillerServiceId,
    IReadOnlyDictionary<string, string>? CustomerInput = null);

public sealed record BillInquiryResponse(
    int BillerServiceId,
    string BillerCode,
    string ServiceCode,
    decimal BillAmount,
    decimal FeeAmount,
    decimal TotalAmount,
    string? ExternalReference);

public static class BillInquiryEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkBillInquiries(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/bill-inquiries", async (
            BillInquiryEndpointRequest request,
            IBillerCatalogReader catalogReader,
            IFeeCalculator feeCalculator,
            IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            var resolution = await LiveBillerServiceResolver.ResolveAsync(
                catalogReader,
                services.GetService<IBillerAdapterFactory>(),
                request.BillerServiceId,
                request.CustomerInput,
                cancellationToken);

            if (!resolution.IsSuccess)
            {
                var statusCode = resolution.FailureKind == LiveBillerFailureKind.NotFound
                    ? StatusCodes.Status404NotFound
                    : StatusCodes.Status422UnprocessableEntity;
                return Results.Problem(resolution.ErrorMessage, statusCode: statusCode);
            }

            var service = resolution.Service!;
            var inquiry = await resolution.Adapter!.InquireAsync(
                new BillInquiryRequest(service.BillerCode, service.Code, resolution.Input),
                cancellationToken);

            if (inquiry.Outcome == BillerOutcome.Timeout)
            {
                return Results.Problem(
                    inquiry.Reason ?? "Biller inquiry timed out.",
                    statusCode: StatusCodes.Status504GatewayTimeout);
            }

            if (inquiry.Outcome != BillerOutcome.Success || inquiry.BillAmount is null)
            {
                return Results.Problem(
                    inquiry.Reason ?? inquiry.ErrorCode ?? "Biller inquiry was refused.",
                    statusCode: StatusCodes.Status422UnprocessableEntity);
            }

            var billAmount = inquiry.BillAmount.Value;
            var feeAmount = await feeCalculator.CalculateFeeAsync(service.ServiceId, billAmount, cancellationToken);

            return Results.Ok(new BillInquiryResponse(
                service.ServiceId,
                service.BillerCode,
                service.Code,
                billAmount,
                feeAmount,
                billAmount + feeAmount,
                inquiry.ExternalReference));
        })
        .WithName("InquireBill")
        .AllowAnonymous();

        return endpoints;
    }
}
