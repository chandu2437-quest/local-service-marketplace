using Marketplace.Modules.Identity.Authorization;
using Marketplace.Modules.Identity.Configuration;
using Marketplace.Modules.Identity.DataAccess;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.Modules.Identity.Endpoints;
using Marketplace.Modules.Identity.ExternalServices;
using Marketplace.Modules.Identity.Managers;
using Marketplace.Modules.Identity.Seeding;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.ModuleContracts;
using Marketplace.SharedKernel.Seeding;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Marketplace.Modules.Identity;

/// <summary>Composition root of the Identity module. See docs/architecture/layering.md.</summary>
public sealed class IdentityModule : IModule
{
    public string Name => "Identity";

    public void AddServices(IServiceCollection services)
    {
        services.AddValidatedOptions<AuthOptions>(AuthOptions.Section);
        services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();

        services.AddScoped<IUserStore, DataAccess.UserStore>();
        services.AddScoped<IIdentityManager, IdentityManager>();
        services.AddScoped<IUserAdminManager, UserAdminManager>();
        services.AddScoped<IAccountManager, AccountManager>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddSingleton<ITokenIssuer, LocalTokenIssuer>();
        services.AddScoped<ILocalIdentityProvider, LocalIdentityProvider>();
        services.AddScoped<ISeedContributor, IdentitySeeder>();

        AddLocalIdentity(services);
        AddAuthentication(services);
        AddAuthorization(services);
    }

    /// <summary>ASP.NET Core Identity as the credential store: password hashing, lockout, authenticator MFA.</summary>
    private static void AddLocalIdentity(IServiceCollection services)
    {
        services.AddIdentityCore<Account>(identity =>
            {
                identity.User.RequireUniqueEmail = true;
                // Length over composition rules, following current NIST guidance.
                identity.Password.RequiredLength = 12;
                identity.Password.RequiredUniqueChars = 4;
                identity.Password.RequireDigit = false;
                identity.Password.RequireLowercase = false;
                identity.Password.RequireUppercase = false;
                identity.Password.RequireNonAlphanumeric = false;
                identity.Lockout.AllowedForNewUsers = true;
                identity.Lockout.MaxFailedAccessAttempts = 5;
                identity.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                identity.Tokens.AuthenticatorTokenProvider = TokenOptions.DefaultAuthenticatorProvider;
                // Emailed codes are short-lived 6-digit codes tied to the account's security stamp.
                identity.Tokens.EmailConfirmationTokenProvider = TokenOptions.DefaultEmailProvider;
            })
            .AddTokenProvider<AuthenticatorTokenProvider<Account>>(TokenOptions.DefaultAuthenticatorProvider)
            .AddTokenProvider<EmailTokenProvider<Account>>(TokenOptions.DefaultEmailProvider);

        // Identity's EF store runs on the shared unit of work. The module only knows the
        // IMarketplaceDb abstraction, which the one DbContext of the monolith implements.
        services.AddScoped<IUserStore<Account>>(provider =>
            new UserOnlyStore<Account, DbContext, Guid>((DbContext)provider.GetRequiredService<IMarketplaceDb>()));
    }

    private static void AddAuthentication(IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((jwt, auth) =>
            {
                var settings = auth.Value;
                jwt.MapInboundClaims = false; // keep sub, email, amr as issued
                jwt.TokenValidationParameters.ValidAudience = settings.Audience;
                jwt.TokenValidationParameters.NameClaimType = "name";

                if (settings.LocalIdentityEnabled)
                {
                    jwt.TokenValidationParameters.ValidIssuer = LocalTokenIssuer.Issuer;
                    jwt.TokenValidationParameters.IssuerSigningKey = LocalTokenIssuer.SigningKey(settings);
                }
                else
                {
                    jwt.Authority = settings.Authority; // signing keys come from OIDC discovery
                }
            });
    }

    private static void AddAuthorization(IServiceCollection services)
    {
        services.AddScoped<IAuthorizationHandler, PlatformRoleHandler>();
        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.PlatformStaff, policy => policy
                .RequireAuthenticatedUser().AddRequirements(new PlatformRoleRequirement(PlatformRole.Support)))
            .AddPolicy(Policies.PlatformAdmin, policy => policy
                .RequireAuthenticatedUser().AddRequirements(new PlatformRoleRequirement(PlatformRole.Admin)));
    }

    public void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityModule).Assembly);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => IdentityEndpoints.Map(endpoints);
}
