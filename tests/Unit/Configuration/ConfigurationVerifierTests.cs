using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;

namespace Marketplace.UnitTests.Configuration;

public sealed class ConfigurationVerifierTests : IDisposable
{
    private sealed class SampleOptions
    {
        [Range(1, 10)] public int Limit { get; set; }
        public bool Flag { get; set; }
        [Required, SuppliedAtDeploy] public string Secret { get; set; } = "";
        [OptionalSetting] public string? Note { get; set; }
    }

    private readonly string _root = Directory.CreateTempSubdirectory("cfg-verify").FullName;
    private static readonly OptionsRegistration[] Registrations = [new(typeof(SampleOptions), "Sample")];

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string file, string json) => File.WriteAllText(Path.Combine(_root, file), json);

    private IReadOnlyList<ConfigurationIssue> Verify(params string[] environments) =>
        ConfigurationVerifier.Verify(_root, environments, Registrations);

    [Fact]
    public void Complete_configuration_has_no_issues()
    {
        Write("appsettings.json", """{ "Sample": { "Limit": 5 } }""");
        Write("appsettings.Production.json", """{ "Sample": { "Flag": false } }""");
        Assert.Empty(Verify("Production"));
    }

    [Fact]
    public void Missing_setting_is_reported_per_environment()
    {
        Write("appsettings.json", """{ "Sample": { "Limit": 5 } }""");
        Write("appsettings.Staging.json", """{ "Sample": { "Flag": true } }""");
        Write("appsettings.Production.json", "{}");

        var issue = Assert.Single(Verify("Staging", "Production"));
        Assert.Equal("appsettings.Production.json", issue.File);
        Assert.Equal("Sample:Flag", issue.Key);
    }

    [Fact]
    public void Missing_environment_file_is_reported()
    {
        Write("appsettings.json", "{}");
        var issue = Assert.Single(Verify("Production"));
        Assert.Contains("does not exist", issue.Message);
    }

    [Fact]
    public void Invalid_value_is_reported()
    {
        Write("appsettings.json", """{ "Sample": { "Limit": 99, "Flag": true } }""");
        Write("appsettings.Production.json", "{}");
        Assert.Equal("Sample:Limit", Assert.Single(Verify("Production")).Key);
    }

    [Fact]
    public void Deploy_supplied_value_may_only_be_committed_for_development()
    {
        Write("appsettings.json", """{ "Sample": { "Limit": 5, "Flag": true } }""");
        Write("appsettings.Development.json", """{ "Sample": { "Secret": "local" } }""");
        Write("appsettings.Production.json", """{ "Sample": { "Secret": "leaked" } }""");

        var issue = Assert.Single(Verify("Development", "Production"));
        Assert.Equal("appsettings.Production.json", issue.File);
        Assert.Equal("Sample:Secret", issue.Key);
    }
}
