using System.Text.Json.Serialization;
using Marketplace.Api.Commands;
using Marketplace.Api.Configuration;
using Marketplace.Api.Http;
using Marketplace.Infrastructure;
using Marketplace.Infrastructure.Configuration;
using Marketplace.Infrastructure.Persistence;
using Marketplace.Modules.Identity.Middleware;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Configuration;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// ---- Composition root: everything is wired through dependency injection ----------------
builder.Services.AddValidatedOptions<WebClientOptions>(WebClientOptions.Section);
builder.Services.AddValidatedOptions<RateLimitOptions>(RateLimitOptions.Section);
builder.Services.AddValidatedOptions<FeatureFlagsOptions>(FeatureFlagsOptions.Section);

builder.Services.AddInfrastructure();
foreach (var module in Modules.All)
{
    builder.Services.AddSingleton<IModule>(module);
    module.AddServices(builder.Services);
}

builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDefaults.Customize);
builder.Services.AddExceptionHandler<ProblemExceptionHandler>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddApiRateLimiting();
builder.Services.AddWebClientCors();
builder.Services.AddOpenApi();

// Build-time check: every environment must provide every required setting.
if (args.Length > 0 && args[0] == VerifyConfigCommand.Name)
    return VerifyConfigCommand.Run(args, builder.Services);

var app = builder.Build();

// Fail fast, reporting every missing or invalid setting at once, before anything uses them.
app.Services.GetRequiredService<IStartupValidator>().Validate();

if (DatabaseCommands.IsCommand(args))
    return await DatabaseCommands.RunAsync(args, app);

var database = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
if (database.MigrateOnStartup)
{
    var initializer = app.Services.GetRequiredService<DatabaseInitializer>();
    await initializer.MigrateAsync();
    await initializer.SeedAsync(database.SeedDemoData);
}

// ---- Request pipeline --------------------------------------------------------------------
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();
app.UseRateLimiter();
app.UseCors(HostExtensions.CorsPolicy);
app.UseAuthentication();
app.UseMiddleware<ActorResolutionMiddleware>(); // token -> database-backed actor, before authorization
app.UseAuthorization();

app.MapOpenApi();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).DisableRateLimiting();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains(DependencyInjection.ReadinessTag),
}).DisableRateLimiting();

app.MapDevMailbox();

var v1 = app.MapGroup("/v1");
foreach (var module in Modules.All) module.MapEndpoints(v1);

await app.RunAsync();
return 0;

/// <summary>Entry point marker for integration tests.</summary>
public partial class Program;
