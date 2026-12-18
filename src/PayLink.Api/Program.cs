using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using PayLink.Api.DependencyInjection;
using PayLink.Api.Endpoints;
using PayLink.Api.Errors;
using PayLink.Modules.Accounts.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddAuthentication(IdentityConstants.BearerScheme).AddBearerToken(IdentityConstants.BearerScheme);
builder.Services.AddAuthorization();
builder.Services.AddPayLinkModules(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<AccountsDbContext>("sqlserver");

var app = builder.Build();
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await app.Services.MigratePayLinkDatabasesAsync();
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapPayLinkHealth();
app.MapPayLinkAccounts();
app.MapPayLinkBillerCatalog();
app.MapPayLinkBillInquiries();
app.MapPayLinkPayments();
app.MapPayLinkFees();
app.MapPayLinkCallbacks();
app.MapPayLinkReconciliation();
app.MapPayLinkFinancialAnalytics();
app.MapPayLinkAudit();
app.Run();

public partial class Program { }
