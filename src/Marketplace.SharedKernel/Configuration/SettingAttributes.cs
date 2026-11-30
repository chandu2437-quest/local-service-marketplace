namespace Marketplace.SharedKernel.Configuration;

/// <summary>
/// The value is a secret or differs per deployment (connection string, signing key, tenant URL).
/// It must NOT be committed in appsettings files (Development excepted, for local sandbox
/// values) and is supplied through environment variables or a secret store. Its presence is
/// enforced when the application starts.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SuppliedAtDeployAttribute : Attribute;

/// <summary>
/// The setting may be omitted. Without this attribute every options property must be set
/// explicitly in every environment, so nothing runs on a silent default.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OptionalSettingAttribute : Attribute;
