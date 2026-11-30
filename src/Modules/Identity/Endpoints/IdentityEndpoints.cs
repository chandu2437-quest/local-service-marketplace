using Marketplace.Modules.Identity.BusinessObjects;
using Marketplace.Modules.Identity.Configuration;
using Marketplace.Modules.Identity.Contracts;
using Marketplace.Modules.Identity.Managers;
using Marketplace.SharedKernel.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Identity.Endpoints;

internal static class IdentityEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/me", async Task<Ok<MeResponse>> (IIdentityManager manager, CancellationToken ct) =>
            {
                var profile = await manager.GetCurrentProfileAsync(ct);
                return TypedResults.Ok(new MeResponse(profile.User.Id, profile.User.Email, profile.User.DisplayName,
                    profile.EffectivePlatformRole, profile.HasMfa,
                    [.. profile.Memberships.Select(m => new MembershipResponse(m.Key, m.Value))]));
            })
            .WithName("GetMe").WithTags("Identity").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        var admin = endpoints.MapGroup("/admin/users").WithTags("Admin");

        admin.MapGet("", async Task<Ok<IReadOnlyList<UserResponse>>> (
                string? search, int? limit, IUserAdminManager manager, CancellationToken ct) =>
            TypedResults.Ok<IReadOnlyList<UserResponse>>([.. (await manager.ListAsync(search, limit, ct)).Select(ToResponse)]))
            .WithName("AdminListUsers").RequireAuthorization(Policies.PlatformStaff);

        admin.MapPut("/{userId:guid}/platform-role", async Task<Ok<UserResponse>> (
                Guid userId, SetPlatformRoleRequest request, IUserAdminManager manager, CancellationToken ct) =>
            TypedResults.Ok(ToResponse(await manager.SetPlatformRoleAsync(userId, request.Role, request.Reason, ct))))
            .WithName("AdminSetPlatformRole").RequireAuthorization(Policies.PlatformAdmin)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // Registration and sign-in exist only while the platform is its own identity provider.
        var settings = endpoints.ServiceProvider.GetRequiredService<IOptions<AuthOptions>>().Value;
        if (!settings.LocalIdentityEnabled) return;

        var auth = endpoints.MapGroup("/auth").WithTags("Authentication").RequireRateLimiting(RateLimitPolicies.Auth);

        auth.MapPost("/register", async Task<Ok<RegistrationResponse>> (RegisterRequest request, IAccountManager manager, CancellationToken ct) =>
            {
                var outcome = await manager.RegisterAsync(new Registration(request.Email, request.Password, request.DisplayName), ct);
                return TypedResults.Ok(new RegistrationResponse(outcome.Email, outcome.EmailConfirmationRequired));
            })
            .WithName("Register").ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        auth.MapPost("/email/confirm", async Task<NoContent> (ConfirmEmailRequest request, IAccountManager manager, CancellationToken ct) =>
            {
                await manager.ConfirmEmailAsync(request.Email, request.Code, ct);
                return TypedResults.NoContent();
            })
            .WithName("ConfirmEmail").ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        auth.MapPost("/email/resend", async Task<NoContent> (ResendEmailConfirmationRequest request, IAccountManager manager, CancellationToken ct) =>
            {
                await manager.ResendEmailConfirmationAsync(request.Email, ct);
                return TypedResults.NoContent();
            })
            .WithName("ResendEmailConfirmation");

        auth.MapPost("/sign-in", async Task<Ok<TokenResponse>> (SignInRequest request, IAccountManager manager, CancellationToken ct) =>
                ToResponse(await manager.SignInAsync(new Credentials(request.Email, request.Password, request.TwoFactorCode), ct)))
            .WithName("SignIn").ProducesProblem(StatusCodes.Status401Unauthorized);

        // ---- Two-step sign-in (signed-in users) -----------------------------------------
        var mfa = auth.MapGroup("/mfa").RequireAuthorization();

        mfa.MapGet("", async Task<Ok<MfaStatusResponse>> (IAccountManager manager, CancellationToken ct) =>
            {
                var status = await manager.GetMfaStatusAsync(ct);
                return TypedResults.Ok(new MfaStatusResponse(status.Enabled, status.Method, status.RecoveryCodesLeft));
            })
            .WithName("GetMfaStatus");

        mfa.MapPost("/enrollment", async Task<Ok<MfaEnrollmentResponse>> (IAccountManager manager, CancellationToken ct) =>
            {
                var enrollment = await manager.BeginAuthenticatorEnrollmentAsync(ct);
                return TypedResults.Ok(new MfaEnrollmentResponse(enrollment.SharedKey, enrollment.AuthenticatorUri));
            })
            .WithName("BeginMfaEnrollment").ProducesProblem(StatusCodes.Status409Conflict);

        mfa.MapPost("/enrollment/complete", async Task<Ok<RecoveryCodesResponse>> (
                CompleteMfaEnrollmentRequest request, IAccountManager manager, CancellationToken ct) =>
            TypedResults.Ok(new RecoveryCodesResponse((await manager.CompleteEnrollmentAsync(TwoFactorMethods.Authenticator, request.Code, ct)).Codes)))
            .WithName("CompleteMfaEnrollment")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        mfa.MapPost("/email", async Task<NoContent> (IAccountManager manager, CancellationToken ct) =>
            {
                await manager.BeginEmailEnrollmentAsync(ct);
                return TypedResults.NoContent();
            })
            .WithName("BeginEmailMfaEnrollment").ProducesProblem(StatusCodes.Status409Conflict);

        mfa.MapPost("/email/complete", async Task<Ok<RecoveryCodesResponse>> (
                CompleteMfaEnrollmentRequest request, IAccountManager manager, CancellationToken ct) =>
            TypedResults.Ok(new RecoveryCodesResponse((await manager.CompleteEnrollmentAsync(TwoFactorMethods.Email, request.Code, ct)).Codes)))
            .WithName("CompleteEmailMfaEnrollment")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        mfa.MapPost("/email/code", async Task<NoContent> (IAccountManager manager, CancellationToken ct) =>
            {
                await manager.SendEmailSecondStepCodeAsync(ct);
                return TypedResults.NoContent();
            })
            .WithName("SendEmailMfaCode").ProducesProblem(StatusCodes.Status409Conflict);

        mfa.MapPost("/disable", async Task<NoContent> (DisableMfaRequest request, IAccountManager manager, CancellationToken ct) =>
            {
                await manager.DisableMfaAsync(request.Password, request.Code, ct);
                return TypedResults.NoContent();
            })
            .WithName("DisableMfa")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // Fictional sample accounts, for local development only.
        if (!settings.DemoAccountsEnabled) return;
        auth.MapGet("/demo-accounts", async Task<Ok<DemoAccountsResponse>> (IAccountManager manager, CancellationToken ct) =>
            {
                var demo = await manager.ListDemoAccountsAsync(ct);
                return TypedResults.Ok(new DemoAccountsResponse(demo.Password,
                    [.. demo.Accounts.Select(a => new DemoAccountResponse(a.Email, a.DisplayName, a.PlatformRole))]));
            })
            .WithName("ListDemoAccounts");
    }

    private static Ok<TokenResponse> ToResponse(IssuedToken token) =>
        TypedResults.Ok(new TokenResponse(token.AccessToken, token.ExpiresAtUtc));

    private static UserResponse ToResponse(UserAccount user) =>
        new(user.Id, user.Email, user.DisplayName, user.PlatformRole, user.CreatedAtUtc);
}
