using System.Security.Claims;
using System.Text;
using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Marketplace.Modules.Identity.ExternalServices;

/// <summary>
/// Signs access tokens when the platform is its own identity provider. The tokens carry the
/// same claims an external OIDC provider would (sub, email, name, amr), so the API validates
/// both kinds identically.
/// </summary>
public interface ITokenIssuer
{
    IssuedToken Issue(ExternalIdentity identity);
}

internal sealed class LocalTokenIssuer(IOptions<AuthOptions> options, TimeProvider clock) : ITokenIssuer
{
    public const string Issuer = "marketplace";

    public static SymmetricSecurityKey SigningKey(AuthOptions options) =>
        new(Encoding.UTF8.GetBytes(options.SigningKey ?? ""));

    public IssuedToken Issue(ExternalIdentity identity)
    {
        var settings = options.Value;
        if (!settings.LocalIdentityEnabled) throw new InvalidOperationException("Local identity is disabled.");

        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(settings.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, identity.Subject),
            new(JwtRegisteredClaimNames.Email, identity.Email),
            new(JwtRegisteredClaimNames.Name, identity.DisplayName),
            new(JwtRegisteredClaimNames.Amr, "pwd"),
        };
        if (identity.HasMfa) claims.Add(new Claim(JwtRegisteredClaimNames.Amr, "mfa"));

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = settings.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(SigningKey(settings), SecurityAlgorithms.HmacSha256),
        });
        return new IssuedToken(token, expires);
    }
}
