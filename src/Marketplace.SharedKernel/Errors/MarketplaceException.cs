namespace Marketplace.SharedKernel.Errors;

/// <summary>Stable, machine-readable error codes returned in ProblemDetails <c>code</c>.</summary>
public static class ErrorCodes
{
    public const string Unauthenticated = "auth.unauthenticated";
    public const string Forbidden = "auth.forbidden";
    public const string IdentityConflict = "auth.identity_conflict";
    public const string NotFound = "resource.not_found";
    public const string Conflict = "resource.conflict";
    public const string StaleVersion = "resource.stale_version";
    public const string Validation = "request.invalid";
    public const string RateLimited = "request.rate_limited";
    public const string Unexpected = "server.unexpected";
}

/// <summary>
/// An expected failure a manager reports to the caller. The API host turns it into a
/// ProblemDetails response with the given status and stable code.
/// </summary>
public sealed class MarketplaceException(int status, string code, string message,
    IReadOnlyDictionary<string, string[]>? fieldErrors = null) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public IReadOnlyDictionary<string, string[]>? FieldErrors { get; } = fieldErrors;
    /// <summary>Extra machine-readable members added to the problem response.</summary>
    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}

public static class Errors
{
    public static MarketplaceException Unauthenticated(string message = "Sign in to continue.") =>
        new(401, ErrorCodes.Unauthenticated, message);

    public static MarketplaceException Forbidden(string message = "You do not have access to this resource.") =>
        new(403, ErrorCodes.Forbidden, message);

    public static MarketplaceException NotFound(string message = "The resource was not found.") =>
        new(404, ErrorCodes.NotFound, message);

    public static MarketplaceException Conflict(string message, string code = ErrorCodes.Conflict) =>
        new(409, code, message);

    public static MarketplaceException Stale() =>
        new(409, ErrorCodes.StaleVersion, "The resource was changed by someone else. Reload and try again.");

    /// <summary>422: well-formed request whose content is not acceptable.</summary>
    public static MarketplaceException Invalid(IReadOnlyDictionary<string, string[]> fieldErrors) =>
        new(422, ErrorCodes.Validation, "One or more fields are invalid.", fieldErrors);

    public static MarketplaceException Invalid(string field, string message) =>
        Invalid(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>Collects field errors so validation stays terse and consistent.</summary>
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

    public IReadOnlyDictionary<string, string[]> ToDictionary() =>
        _errors.ToDictionary(e => e.Key, e => e.Value.ToArray());

    public void ThrowIfAny()
    {
        if (Any) throw Errors.Invalid(ToDictionary());
    }
}
