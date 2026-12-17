var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var mode = (app.Configuration["BILLER_MODE"] ?? "all").Trim().ToLowerInvariant();

app.MapGet("/health", () => Results.Ok(new { status = "ok", biller = mode }));

if (mode is "electroco" or "all")
{
    MapElectroCoV1Routes(app);
}

app.Run();

static void MapElectroCoV1Routes(IEndpointRouteBuilder app)
{
    app.MapPost("/api/v1/bills/inquiry", async (ElectroCoInquiryRequest request, CancellationToken ct) =>
    {
        var outcome = await EvaluateElectroCoOutcomeAsync(request.MeterNumber, amount: null, ct);
        if (outcome is not null) return outcome;

        return Results.Ok(new
        {
            status = "Success",
            billAmount = 350.00m,
            meterNumber = request.MeterNumber
        });
    });

    app.MapPost("/api/v1/payments", async (ElectroCoPaymentRequest request, CancellationToken ct) =>
    {
        var outcome = await EvaluateElectroCoOutcomeAsync(request.MeterNumber, request.Amount, ct);
        if (outcome is not null) return outcome;

        return Results.Ok(new
        {
            status = "Success",
            transactionId = $"ELC-{Guid.NewGuid():N}"[..16]
        });
    });
}

static async Task<IResult?> EvaluateElectroCoOutcomeAsync(string? meterNumber, decimal? amount, CancellationToken ct)
{
    if (ContainsAny(meterNumber, "SLOW", "TIMEOUT") || amount == 99m)
    {
        await Task.Delay(TimeSpan.FromSeconds(12), ct);
    }

    if (string.IsNullOrWhiteSpace(meterNumber) ||
        ContainsAny(meterNumber, "INVALID", "BAD", "REFUSE") ||
        amount == 13m)
    {
        return Results.UnprocessableEntity(new
        {
            status = "Refused",
            errorCode = "BILLER_REFUSED",
            reason = "ElectroCo refused the request."
        });
    }

    return null;
}

static bool ContainsAny(string? value, params string[] tokens) =>
    !string.IsNullOrWhiteSpace(value) &&
    tokens.Any(t => value.Contains(t, StringComparison.OrdinalIgnoreCase));

internal sealed record ElectroCoInquiryRequest(string? MeterNumber);
internal sealed record ElectroCoPaymentRequest(string? PaymentReference, string? MeterNumber, decimal Amount);
