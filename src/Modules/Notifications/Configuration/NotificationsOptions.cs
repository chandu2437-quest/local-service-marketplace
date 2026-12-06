using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;

namespace Marketplace.Modules.Notifications.Configuration;

public sealed class NotificationsOptions
{
    public const string Section = "Notifications";

    /// <summary>The web app's public address, used for links in emails. Without it emails carry no links.</summary>
    [Url, SuppliedAtDeploy, OptionalSetting]
    public string? SiteUrl { get; set; }
}
