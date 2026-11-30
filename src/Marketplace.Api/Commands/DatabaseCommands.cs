using Marketplace.Infrastructure.Persistence;

namespace Marketplace.Api.Commands;

/// <summary>
/// <c>migrate</c> applies migrations and reference data; <c>seed --demo</c> adds the
/// fictional sandbox data. Run through scripts/seed or <c>dotnet run -- migrate</c>.
/// </summary>
internal static class DatabaseCommands
{
    public static bool IsCommand(string[] args) => args.Length > 0 && args[0] is "migrate" or "seed";

    public static async Task<int> RunAsync(string[] args, WebApplication app)
    {
        var initializer = app.Services.GetRequiredService<DatabaseInitializer>();
        var demo = args.Contains("--demo");
        if (demo && app.Environment.IsProduction())
        {
            Console.Error.WriteLine("Demo data is fictional and cannot be seeded in Production.");
            return 1;
        }
        if (args[0] == "migrate") await initializer.MigrateAsync();
        await initializer.SeedAsync(includeDemoData: demo);
        return 0;
    }
}
