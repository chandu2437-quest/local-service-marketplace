using Marketplace.Infrastructure.Persistence;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Marketplace.Infrastructure.ExternalServices;

/// <summary>An email the sandbox "sent". Kept so developers and tests can read it.</summary>
public sealed class SandboxEmail
{
    public long Id { get; set; }
    public string To { get; set; } = "";
    public string Subject { get; set; } = "";
    public string TextBody { get; set; } = "";
    public DateTimeOffset SentAtUtc { get; set; }
}

internal sealed class SandboxEmailConfiguration : IEntityTypeConfiguration<SandboxEmail>
{
    public void Configure(EntityTypeBuilder<SandboxEmail> builder)
    {
        builder.ToTable("SandboxEmails", "platform");
        builder.Property(e => e.To).HasMaxLength(320);
        builder.Property(e => e.Subject).HasMaxLength(200);
        builder.HasIndex(e => new { e.To, e.Id });
    }
}

/// <summary>Reads the sandbox mailbox. Exposed over HTTP in Development only.</summary>
public interface ISandboxMailbox
{
    Task<IReadOnlyList<SandboxEmail>> ListAsync(string to, int limit, CancellationToken cancellationToken);
}

/// <summary>
/// Stand-in for a real email provider: nothing leaves the machine. Messages are stored in
/// their own unit of work so a failed business transaction cannot roll a sent email back.
/// </summary>
internal sealed class SandboxEmailSender(IServiceScopeFactory scopes, TimeProvider clock, ILogger<SandboxEmailSender> logger)
    : IEmailSender, ISandboxMailbox
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        await using var scope = SystemScope();
        var db = scope.ServiceProvider.GetRequiredService<MarketplaceDbContext>();
        db.Set<SandboxEmail>().Add(new SandboxEmail
        {
            To = message.To.Trim().ToLowerInvariant(), Subject = message.Subject, TextBody = message.TextBody, SentAtUtc = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
        // The address and body are deliberately not logged: logs must stay free of personal data and codes.
        logger.LogInformation("Sandbox email stored: {Subject}", message.Subject);
    }

    public async Task<IReadOnlyList<SandboxEmail>> ListAsync(string to, int limit, CancellationToken cancellationToken)
    {
        await using var scope = SystemScope();
        var db = scope.ServiceProvider.GetRequiredService<MarketplaceDbContext>();
        var address = to.Trim().ToLowerInvariant();
        return await db.Set<SandboxEmail>().AsNoTracking().Where(e => e.To == address)
            .OrderByDescending(e => e.Id).Take(Math.Clamp(limit, 1, 50)).ToListAsync(cancellationToken);
    }

    private AsyncServiceScope SystemScope()
    {
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
        return scope;
    }
}
