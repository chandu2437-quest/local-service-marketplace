using Marketplace.SharedKernel.Configuration;

namespace Marketplace.Api.Commands;

/// <summary>
/// <c>verify-config --content-root DIR --environments "A;B;C"</c>. Invoked by the build.
/// Prints issues in MSBuild's canonical format so they surface as build errors.
/// </summary>
public static class VerifyConfigCommand
{
    public const string Name = "verify-config";

    public static int Run(string[] args, IServiceCollection services)
    {
        var contentRoot = Value(args, "--content-root") ?? Directory.GetCurrentDirectory();
        var environments = (Value(args, "--environments") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (environments.Length == 0)
        {
            Console.Error.WriteLine("verify-config : error CFG000: No environments given (--environments \"Development;Production\").");
            return 2;
        }

        var registrations = services.GetOptionsRegistrations();
        var issues = ConfigurationVerifier.Verify(contentRoot, environments, registrations);
        foreach (var issue in issues)
        {
            var key = issue.Key.Length > 0 ? $"'{issue.Key}': " : "";
            Console.Error.WriteLine($"{Path.Combine(contentRoot, issue.File)} : error CFG001: {key}{issue.Message}");
        }

        if (issues.Count == 0)
            Console.WriteLine($"Configuration verified: {registrations.Count} option sets x {environments.Length} environments ({string.Join(", ", environments)}).");
        return issues.Count == 0 ? 0 : 1;
    }

    private static string? Value(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
