namespace Marketplace.SharedKernel.Messaging;

public sealed record EmailMessage(string To, string Subject, string TextBody);

/// <summary>
/// Sends transactional email. Modules depend on this only; the adapter (sandbox today, a
/// real provider before launch) is chosen in configuration.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
