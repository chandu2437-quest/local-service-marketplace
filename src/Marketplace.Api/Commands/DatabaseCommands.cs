using Marketplace.Infrastructure.Configuration;
using Marketplace.Infrastructure.Persistence;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Commands;

/// <summary>
/// <c>migrate</c> applies migrations and reference data; <c>seed --demo</c> adds the
/// fictional sandbox data (as does <c>Database:SeedDemoData</c>). Run through scripts/seed or <c>dotnet run -- migrate</c>.
/// <c>grant-platform-role EMAIL ROLE</c> gives an existing user a platform role; it is how
/// the first admin of a deployment is appointed (later ones are appointed in the admin area).
/// </summary>
internal static class DatabaseCommands
{
    private const string GrantRole = "grant-platform-role";

    public static bool IsCommand(string[] args) => args.Length > 0 && args[0] is "migrate" or "seed" or GrantRole;

    public static async Task<int> RunAsync(string[] args, WebApplication app)
    {
        if (args[0] == GrantRole) return await GrantPlatformRoleAsync(args, app);

        var initializer = app.Services.GetRequiredService<DatabaseInitializer>();
        // Demo data is loaded when asked for on the command line or by Database:SeedDemoData.
        var demo = args.Contains("--demo") || app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.SeedDemoData;
        if (demo && app.Environment.IsProduction())
        {
            Console.Error.WriteLine("Demo data is fictional and cannot be seeded in Production.");
            return 1;
        }
        if (args[0] == "migrate") await initializer.MigrateAsync();
        await initializer.SeedAsync(includeDemoData: demo);
        return 0;
    }

    private static async Task<int> GrantPlatformRoleAsync(string[] args, WebApplication app)
    {
        if (args.Length != 3 || !Enum.TryParse<PlatformRole>(args[2], ignoreCase: true, out var role) || !Enum.IsDefined(role))
        {
            Console.Error.WriteLine($"Usage: {GrantRole} EMAIL {string.Join('|', Enum.GetNames<PlatformRole>())}");
            return 2;
        }

        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
        var db = scope.ServiceProvider.GetRequiredService<IMarketplaceDb>();
        var email = args[1].Trim().ToLowerInvariant();
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Email == email);
        if (user is null)
        {
            Console.Error.WriteLine("No user has that email address. They must sign up first.");
            return 1;
        }

        var previous = user.PlatformRole;
        user.PlatformRole = role;
        scope.ServiceProvider.GetRequiredService<IAuditLog>().Record(
            "user.platform_role_changed", "User", user.Id.ToString(), "Granted from the command line.",
            new { from = previous.ToString(), to = role.ToString() });
        await db.SaveChangesAsync();
        Console.WriteLine($"Platform role is now {role}.");
        return 0;
    }
}
