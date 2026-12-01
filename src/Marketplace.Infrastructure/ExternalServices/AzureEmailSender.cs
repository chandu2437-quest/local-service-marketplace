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
}
