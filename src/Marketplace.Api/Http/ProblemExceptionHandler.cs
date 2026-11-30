using Marketplace.Infrastructure.Persistence;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Http;

/// <summary>Turns exceptions into ProblemDetails with a stable <c>code</c>. Details never leak internals.</summary>
internal sealed class ProblemExceptionHandler(IProblemDetailsService problems, ILogger<ProblemExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, detail, errors) = exception switch
        {
            MarketplaceException e => (e.Status, e.Code, e.Message, e.FieldErrors),
            TenantIsolationException => (403, ErrorCodes.Forbidden, "You do not have access to this resource.", null),
            DbUpdateConcurrencyException => (409, ErrorCodes.StaleVersion, "The resource was changed by someone else. Reload and try again.", null),
            DbUpdateException e when SqlErrors.IsUniqueViolation(e) => (409, ErrorCodes.Conflict, "The resource already exists.", null),
            BadHttpRequestException e => (e.StatusCode, ErrorCodes.Validation, "The request could not be read.", null),
            _ => (500, ErrorCodes.Unexpected, "Something went wrong on our side. Please try again.",
                (IReadOnlyDictionary<string, string[]>?)null),
        };

        if (status >= 500) logger.LogError(exception, "Unhandled exception");
        else if (exception is TenantIsolationException tenant)
            logger.LogWarning("Tenant isolation blocked a write to {Entity} of provider {ProviderId}", tenant.Entity, tenant.ProviderId);

        context.Response.StatusCode = status;
        var problem = new ProblemDetails { Status = status, Detail = detail };
        problem.Extensions["code"] = code;
        if (errors is { Count: > 0 }) problem.Extensions["errors"] = errors;
        if (exception is MarketplaceException { Extensions: { } extensions })
            foreach (var (key, value) in extensions) problem.Extensions[key] = value;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
    }
}

internal static class ProblemDefaults
{
    /// <summary>Gives framework-generated problems (401, 403, 404, 429) the same stable codes.</summary>
    public static void Customize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        if (!problem.Extensions.ContainsKey("code"))
            problem.Extensions["code"] = problem.Status switch
            {
                401 => ErrorCodes.Unauthenticated,
                403 => ErrorCodes.Forbidden,
                404 => ErrorCodes.NotFound,
                409 => ErrorCodes.Conflict,
                429 => ErrorCodes.RateLimited,
                >= 500 => ErrorCodes.Unexpected,
                _ => ErrorCodes.Validation,
            };
        // Framework responses (for example a failed role policy) carry no explanation of their own.
        problem.Detail ??= problem.Status switch
        {
            401 => "Sign in to continue.",
            403 => "You do not have permission to do this.",
            _ => null,
        };
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    }
}
