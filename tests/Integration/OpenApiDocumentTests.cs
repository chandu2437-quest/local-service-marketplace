using System.Text.Json;
using System.Text.Json.Nodes;
using Marketplace.IntegrationTests.Support;

namespace Marketplace.IntegrationTests;

/// <summary>
/// docs/api/openapi.json is the committed API contract the web client is generated from.
/// This fails when the API changes without the document being regenerated:
/// run <c>scripts/update-openapi.sh</c> and commit the result.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OpenApiDocumentTests(MarketplaceApi api)
{
    public const string UpdateVariable = "UPDATE_OPENAPI";

    [Fact]
    public async Task Committed_document_matches_the_running_api()
    {
        var json = await api.Anonymous().GetStringAsync("/openapi/v1.json");
        var document = JsonNode.Parse(json)!.AsObject();
        document.Remove("servers"); // host-specific
        var current = document.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";

        var path = Path.Combine(RepositoryRoot(), "docs", "api", "openapi.json");
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            await File.WriteAllTextAsync(path, current);
            return;
        }

        Assert.True(File.Exists(path), "docs/api/openapi.json is missing. Run scripts/update-openapi.sh.");
        var committed = (await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n");
        Assert.True(committed == current.ReplaceLineEndings("\n"),
            "The API contract changed. Run scripts/update-openapi.sh and commit docs/api/openapi.json and the regenerated web client.");
    }

    [Fact]
    public async Task Document_describes_the_sprint_one_endpoints()
    {
        var document = await api.Anonymous().GetJsonAsync("/openapi/v1.json");
        var paths = document.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToHashSet();
        Assert.Superset(new HashSet<string>
        {
            "/v1/me", "/v1/categories", "/v1/categories/{slug}", "/v1/providers/{slug}",
            "/v1/provider/organizations", "/v1/provider/organizations/{providerId}", "/v1/admin/users",
        }, paths);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Marketplace.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    /// <summary>
    /// The contract names every shape by its type name alone, so two modules using the same
    /// name for different shapes would silently become one. Every contract type name is unique.
    /// </summary>
    [Fact]
    public void Contract_types_have_unique_names_across_modules()
    {
        var contracts = AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => assembly.GetName().Name?.StartsWith("Marketplace.Modules.", StringComparison.Ordinal) == true)
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsPublic && type.Namespace?.EndsWith(".Contracts", StringComparison.Ordinal) == true);
        var clashes = contracts.GroupBy(type => type.Name).Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(type => type.Namespace))}");
        Assert.Empty(clashes);
    }
}
