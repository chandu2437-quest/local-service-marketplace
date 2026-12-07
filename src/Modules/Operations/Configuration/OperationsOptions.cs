using System.ComponentModel.DataAnnotations;

namespace Marketplace.Modules.Operations.Configuration;

public sealed class OperationsOptions
{
    public const string Section = "Operations";

    /// <summary>How long staff have to answer a new support case before it shows as overdue.</summary>
    [Range(1, 30 * 24)]
    public int CaseResponseHours { get; set; }
}
