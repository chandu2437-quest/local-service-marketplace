using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Microsoft.Extensions.Configuration;

namespace Marketplace.SharedKernel.Configuration;

public sealed record ConfigurationIssue(string File, string Key, string Message);

/// <summary>
/// Checks the committed appsettings files of every required environment against the
/// registered options types. Runs as part of the build (see Marketplace.Api.csproj).
/// </summary>
public static class ConfigurationVerifier
{
    public const string DevelopmentEnvironment = "Development";

    public static IReadOnlyList<ConfigurationIssue> Verify(
        string contentRoot, IEnumerable<string> environments, IEnumerable<OptionsRegistration> registrations)
    {
        var issues = new List<ConfigurationIssue>();
        var registrationList = registrations.ToList();

        foreach (var environment in environments)
        {
            var fileName = $"appsettings.{environment}.json";
            if (!File.Exists(Path.Combine(contentRoot, fileName)))
            {
                issues.Add(new(fileName, "", $"Environment '{environment}' is required but {fileName} does not exist."));
                continue;
            }

            var configuration = new ConfigurationBuilder()
                .SetBasePath(contentRoot)
                .AddJsonFile("appsettings.json", optional: false)
                .AddJsonFile(fileName, optional: false)
                .Build();

            foreach (var registration in registrationList)
                VerifyOptions(configuration, registration, environment, fileName, issues);
        }

        return issues;
    }

    private static void VerifyOptions(IConfiguration configuration, OptionsRegistration registration,
        string environment, string fileName, List<ConfigurationIssue> issues)
    {
        var section = configuration.GetSection(registration.Section);
        var instance = Activator.CreateInstance(registration.OptionsType)!;
        section.Bind(instance);

        foreach (var property in registration.OptionsType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanWrite) continue;
            var key = $"{registration.Section}:{property.Name}";
            var present = section.GetSection(property.Name).Exists();
            var suppliedAtDeploy = property.GetCustomAttribute<SuppliedAtDeployAttribute>() is not null;
            var optional = property.GetCustomAttribute<OptionalSettingAttribute>() is not null;

            if (suppliedAtDeploy)
            {
                if (present && environment != DevelopmentEnvironment)
                    issues.Add(new(fileName, key,
                        "Must not be committed. Supply it through an environment variable or secret store."));
                continue; // presence is enforced at startup, where the real value exists
            }

            if (!present)
            {
                if (!optional)
                    issues.Add(new(fileName, key,
                        $"Missing. Every setting must be set explicitly for '{environment}' (or mark the property [OptionalSetting])."));
                continue;
            }

            var results = new List<ValidationResult>();
            var context = new ValidationContext(instance) { MemberName = property.Name };
            if (!Validator.TryValidateProperty(property.GetValue(instance), context, results))
                issues.AddRange(results.Select(r => new ConfigurationIssue(fileName, key, r.ErrorMessage ?? "Invalid value.")));
        }
    }
}
