namespace Marketplace.SharedKernel.Data;

/// <summary>
/// Appends an audit entry to the current unit of work. The entry is committed atomically
/// with the change it describes when the caller saves. Never put PII or secrets in data.
/// </summary>
public interface IAuditLog
{
    void Record(string action, string entityType, string entityId, string? reason = null, object? data = null);
}
