using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Marketplace.Infrastructure.Configuration;

public sealed class DatabaseOptions
{
    public const string Section = "Database";

    [Required, SuppliedAtDeploy]
    public string ConnectionString { get; set; } = "";

    [Range(1, 600)]
    public int CommandTimeoutSeconds { get; set; }

    /// <summary>Apply pending migrations and reference data when the API starts. Local development only.</summary>
    public bool MigrateOnStartup { get; set; }

    /// <summary>Also load the fictional sandbox data on startup. Must be false in production.</summary>
    public bool SeedDemoData { get; set; }
}

internal sealed class DatabaseOptionsValidator(IHostEnvironment environment) : IValidateOptions<DatabaseOptions>
{
    public ValidateOptionsResult Validate(string? name, DatabaseOptions options) =>
        options.SeedDemoData && environment.IsProduction()
            ? ValidateOptionsResult.Fail("Database:SeedDemoData must be false in Production; demo data is fictional.")
            : ValidateOptionsResult.Success;
}
