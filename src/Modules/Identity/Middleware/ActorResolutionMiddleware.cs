using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.Managers;
using Marketplace.SharedKernel.Errors;
using Microsoft.AspNetCore.Http;

namespace Marketplace.Modules.Identity.Middleware;

/// <summary>
/// Runs after authentication and before authorization. Maps the verified token to the
/// current actor so policies and the database context see database-backed roles.
/// </summary>
public sealed class ActorResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IIdentityManager identity)
    {
        var principal = context.User;
        if (principal.Identity?.IsAuthenticated == true)
        {
            var subject = principal.FindFirst("sub")?.Value;
            var email = principal.FindFirst("email")?.Value;
            if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email))
                throw Errors.Unauthenticated("The access token must contain the sub and email claims.");

            var name = principal.FindFirst("name")?.Value ?? email;
            var hasMfa = principal.FindAll("amr").Any(claim => claim.Value == "mfa");
            await identity.SignInAsync(new ExternalIdentity(subject, email, name, hasMfa), context.RequestAborted);
        }
        await next(context);
    }
}
