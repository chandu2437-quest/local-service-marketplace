using Marketplace.Infrastructure.Configuration;
using Marketplace.Infrastructure.ExternalServices;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Http;

public sealed record SandboxEmailResponse(string To, string Subject, string TextBody, DateTimeOffset SentAtUtc);

internal static class DevMailboxEndpoints
{
    /// <summary>
    /// Lets developers and end-to-end tests read what the sandbox email adapter "sent".
    /// Mapped in Development only, and only while the sandbox adapter is in use.
    /// </summary>
    public static void MapDevMailbox(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment()) return;
        if (app.Services.GetRequiredService<IOptions<EmailOptions>>().Value.Provider != EmailOptions.SandboxProvider) return;

        app.MapGet("/v1/dev/mailbox", async Task<Ok<IReadOnlyList<SandboxEmailResponse>>> (
                string to, ISandboxMailbox mailbox, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<SandboxEmailResponse>>([.. (await mailbox.ListAsync(to, 20, ct))
                .Select(e => new SandboxEmailResponse(e.To, e.Subject, e.TextBody, e.SentAtUtc))]))
            .WithName("DevListSandboxEmails").WithTags("Development");
    }
}
