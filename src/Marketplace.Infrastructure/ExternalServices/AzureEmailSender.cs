using Azure;
using Azure.Communication.Email;
using Marketplace.Infrastructure.Configuration;
using Marketplace.SharedKernel.Messaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AzureEmailMessage = Azure.Communication.Email.EmailMessage;
using EmailMessage = Marketplace.SharedKernel.Messaging.EmailMessage;

namespace Marketplace.Infrastructure.ExternalServices;

/// <summary>
/// Delivers email through Azure Communication Services. Returns once Azure has accepted the
/// message; delivery itself is asynchronous on their side.
/// </summary>
internal sealed class AzureEmailSender(IOptions<EmailOptions> options, ILogger<AzureEmailSender> logger) : IEmailSender
{
    // Created on first use so hosts configured for another provider never need the connection string.
    private readonly Lazy<EmailClient> client = new(() => new EmailClient(options.Value.ConnectionString));

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        // The fictional sample accounts live on reserved domains that can never receive mail;
        // sending to them would only bounce and harm the sending domain's standing.
        if (IsUndeliverable(message.To))
        {
            logger.LogInformation("Email not sent to a reserved test domain: {Subject}", message.Subject);
            return;
        }
        var email = new AzureEmailMessage(
            options.Value.FromAddress, message.To.Trim(), new EmailContent(message.Subject) { PlainText = message.TextBody });
        try
        {
            await client.Value.SendAsync(WaitUntil.Started, email, cancellationToken);
        }
        catch (RequestFailedException failure)
        {
            // The address and body are deliberately not logged: logs must stay free of personal data and codes.
            logger.LogError("Email provider rejected a message: {Status} {ErrorCode}", failure.Status, failure.ErrorCode);
            throw;
        }
        logger.LogInformation("Email accepted for delivery: {Subject}", message.Subject);
    }

    /// <summary>True for addresses on domains reserved for documentation and testing (RFC 2606, RFC 6761).</summary>
    internal static bool IsUndeliverable(string address)
    {
        var domain = address.Trim()[(address.Trim().LastIndexOf('@') + 1)..].TrimEnd('.').ToLowerInvariant();
        return domain is "example.com" or "example.net" or "example.org" or "localhost"
            || domain.EndsWith(".example", StringComparison.Ordinal) || domain.EndsWith(".test", StringComparison.Ordinal)
            || domain.EndsWith(".invalid", StringComparison.Ordinal) || domain.EndsWith(".localhost", StringComparison.Ordinal);
    }
}
