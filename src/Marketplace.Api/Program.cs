using Marketplace.Api.Commands;
using Marketplace.Api.Configuration;
using Marketplace.Infrastructure;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;

var builder = WebApplication.CreateBuilder(args);

// ---- Composition root: everything is wired through dependency injection ----------------
builder.Services.AddValidatedOptions<AuthOptions>(AuthOptions.Section);
builder.Services.AddValidatedOptions<WebClientOptions>(WebClientOptions.Section);
builder.Services.AddValidatedOptions<FeatureFlagsOptions>(FeatureFlagsOptions.Section);

builder.Services.AddInfrastructure();
foreach (var module in Modules.All)
{
    builder.Services.AddSingleton<IModule>(module);
    module.AddServices(builder.Services);
}

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

// Build-time check: every environment must provide every required setting.
if (args.Length > 0 && args[0] == VerifyConfigCommand.Name)
    return VerifyConfigCommand.Run(args, builder.Services);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.MapHealthChecks("/health/live");

var v1 = app.MapGroup("/v1");
foreach (var module in Modules.All) module.MapEndpoints(v1);

app.Run();
return 0;

/// <summary>Entry point marker for integration tests.</summary>
public partial class Program;
