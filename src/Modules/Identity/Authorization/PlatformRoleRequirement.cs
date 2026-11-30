using Marketplace.SharedKernel.Auth;
using Microsoft.AspNetCore.Authorization;

namespace Marketplace.Modules.Identity.Authorization;

public sealed record PlatformRoleRequirement(PlatformRole Minimum) : IAuthorizationRequirement;

/// <summary>Checks the database-backed platform role of the current actor, not a token claim.</summary>
internal sealed class PlatformRoleHandler(ICurrentActor actor) : AuthorizationHandler<PlatformRoleRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PlatformRoleRequirement requirement)
    {
        if (actor.IsAuthenticated && actor.PlatformRole >= requirement.Minimum) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
