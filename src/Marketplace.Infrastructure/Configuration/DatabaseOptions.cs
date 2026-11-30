using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;

namespace Marketplace.Infrastructure.Configuration;

public sealed class DatabaseOptions
{
    public const string Section = "Database";

    [Required, SuppliedAtDeploy]
    public string ConnectionString { get; set; } = "";

    [Range(1, 600)]
    public int CommandTimeoutSeconds { get; set; }

    /// <summary>Apply pending EF Core migrations when the API starts. Off outside local development.</summary>
    public bool MigrateOnStartup { get; set; }
}
