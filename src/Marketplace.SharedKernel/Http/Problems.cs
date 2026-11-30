using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Marketplace.SharedKernel.Http;

/// <summary>Stable, machine-readable error codes returned in ProblemDetails <c>code</c>.</summary>
public static class ErrorCodes
{
    public const string Unauthenticated = "auth.unauthenticated";
    public const string Forbidden = "auth.forbidden";
    public const string MfaRequired = "auth.mfa_required";
    public const string NotFound = "resource.not_found";
    public const string Conflict = "resource.conflict";
    public const string StaleVersion = "resource.stale_version";
    public const string Validation = "request.invalid";
    public const string RateLimited = "request.rate_limited";
    public const string Unexpected = "server.unexpected";
}

/// <summary>Builds RFC 9457 problem responses with a stable <c>code</c> extension.</summary>
public static class Problems
{
    public static ProblemHttpResult Create(int status, string code, string title, string? detail = null,
        IDictionary<string, string[]>? errors = null)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["code"] = code;
        if (errors is { Count: > 0 }) problem.Extensions["errors"] = errors;
        return TypedResults.Problem(problem);
    }

    public static ProblemHttpResult NotFound(string detail = "The resource was not found.") =>
        Create(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "Not found", detail);

    public static ProblemHttpResult Forbidden(string detail = "You do not have access to this resource.") =>
        Create(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "Forbidden", detail);

    public static ProblemHttpResult Conflict(string code, string detail) =>
        Create(StatusCodes.Status409Conflict, code, "Conflict", detail);

    /// <summary>422: the request was well-formed but its content is not acceptable.</summary>
    public static ProblemHttpResult Invalid(IDictionary<string, string[]> errors, string detail = "One or more fields are invalid.") =>
        Create(StatusCodes.Status422UnprocessableEntity, ErrorCodes.Validation, "Validation failed", detail, errors);

    public static ProblemHttpResult Invalid(string field, string message) =>
        Invalid(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>Collects field errors; keeps endpoint validation terse and consistent.</summary>
public sealed class ValidationErrors
{
    private readonly Dictionary<string, List<string>> _errors = [];
    public bool Any => _errors.Count > 0;

    public ValidationErrors Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
        list.Add(message);
        return this;
    }

    public ValidationErrors Required(string field, string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) Add(field, "Required.");
        else if (value.Trim().Length > maxLength) Add(field, $"Must be {maxLength} characters or fewer.");
        return this;
    }

    public ValidationErrors Optional(string field, string? value, int maxLength)
    {
        if (value is not null && value.Trim().Length > maxLength) Add(field, $"Must be {maxLength} characters or fewer.");
        return this;
    }

    public IDictionary<string, string[]> ToDictionary() =>
        _errors.ToDictionary(e => e.Key, e => e.Value.ToArray());

    public ProblemHttpResult ToProblem() => Problems.Invalid(ToDictionary());
}
