using System.Net;
using Marketplace.IntegrationTests.Support;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class AuthAndRolesTests(MarketplaceApi api)
{
    [Fact]
    public async Task Guest_can_browse_public_endpoints_without_signing_in()
    {
        var guest = api.Anonymous();
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync("/v1/categories")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync("/v1/providers/marias-home-cleaning")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync("/v1/provider-types")).StatusCode);
    }

    [Fact]
    public async Task Protected_endpoint_requires_a_valid_token()
    {
        await (await api.Anonymous().GetAsync("/v1/me")).ShouldBeProblemAsync(401, "auth.unauthenticated");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.WithToken("not-a-token").GetAsync("/v1/me")).StatusCode);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var owner = await api.SignInAsync("sparkle-owner");
        var token = owner.DefaultRequestHeaders.Authorization!.Parameter!;
        var tampered = token[..^4] + (token.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.WithToken(tampered).GetAsync("/v1/me")).StatusCode);
    }

    [Fact]
    public async Task First_sign_in_creates_a_consumer_with_no_special_access()
    {
        var user = api.NewUser(out var email);
        var me = await user.GetJsonAsync("/v1/me");
        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.Equal("None", me.GetProperty("platformRole").GetString());
        Assert.Equal(0, me.GetProperty("memberships").GetArrayLength());

        // Signing in again maps to the same user.
        Assert.Equal(me.GetProperty("id").GetGuid(), (await user.GetJsonAsync("/v1/me")).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Roles_claimed_in_a_token_are_ignored()
    {
        // Platform roles come from the database only; a brand-new identity with MFA is still a regular user.
        var id = Guid.NewGuid().ToString("N");
        var user = api.ForIdentity($"test|{id}", $"{id}@test.example", hasMfa: true);
        await (await user.GetAsync("/v1/admin/users")).ShouldBeProblemAsync(403, "auth.forbidden");
    }

    [Fact]
    public async Task Email_already_linked_to_another_identity_is_a_conflict()
    {
        var first = api.NewUser(out var email);
        await first.GetJsonAsync("/v1/me");
        var impostor = api.ForIdentity($"test|{Guid.NewGuid():N}", email);
        await (await impostor.GetAsync("/v1/me")).ShouldBeProblemAsync(409, "auth.identity_conflict");
    }

    [Fact]
    public async Task A_user_can_be_both_consumer_and_provider()
    {
        var user = api.NewUser(out _);
        var created = await user.PostJsonAsync("/v1/provider/organizations",
            new { typeKey = "organization", displayName = "Both Roles Co", timeZoneId = "America/Chicago" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var workspace = await created.ReadJsonAsync();
        Assert.Equal("Draft", workspace.GetProperty("status").GetString());
        Assert.Equal("Owner", workspace.GetProperty("myRole").GetString());
        Assert.Equal("NotSubmitted", workspace.GetProperty("verification").GetProperty("status").GetString());

        var me = await user.GetJsonAsync("/v1/me");
        Assert.Equal("Owner", Assert.Single(me.GetProperty("memberships").EnumerateArray()).GetProperty("role").GetString());

        // A draft provider is not publicly visible.
        var slug = workspace.GetProperty("slug").GetString();
        await (await api.Anonymous().GetAsync($"/v1/providers/{slug}")).ShouldBeProblemAsync(404, "resource.not_found");
    }

    [Fact]
    public async Task Admin_and_support_reach_admin_endpoints_but_only_admin_can_change_roles()
    {
        var admin = await api.SignInAsync("admin");
        var support = await api.SignInAsync("support");
        Assert.True((await admin.GetJsonAsync("/v1/admin/users")).GetArrayLength() >= 7);
        Assert.True((await support.GetJsonAsync("/v1/admin/providers")).GetArrayLength() >= 3);

        var target = api.NewUser(out _);
        var targetId = (await target.GetJsonAsync("/v1/me")).GetProperty("id").GetGuid();
        var body = new { role = "Support", reason = "Joining the support team." };

        await (await support.PutJsonAsync($"/v1/admin/users/{targetId}/platform-role", body)).ShouldBeProblemAsync(403, "auth.forbidden");
        var changed = await admin.PutJsonAsync($"/v1/admin/users/{targetId}/platform-role", body);
        Assert.Equal("Support", (await changed.ReadJsonAsync()).GetProperty("platformRole").GetString());

        var audit = await api.AsActorAsync(a => a.BecomeSystem(), db => db.Set<AuditEntry>()
            .SingleAsync(e => e.Action == "user.platform_role_changed" && e.EntityId == targetId.ToString()));
        Assert.Equal(DemoIds.Users.Admin, audit.ActorUserId);
        Assert.Equal("admin", audit.ActorKind);
        Assert.Equal("Joining the support team.", audit.Reason);
    }

    [Fact]
    public async Task Role_change_requires_a_reason_and_cannot_target_yourself()
    {
        var admin = await api.SignInAsync("admin");
        var missingReason = await admin.PutJsonAsync($"/v1/admin/users/{DemoIds.Users.Consumer}/platform-role", new { role = "Support" });
        var problem = await missingReason.ShouldBeProblemAsync(422, "request.invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("reason", out _));

        var self = await admin.PutJsonAsync($"/v1/admin/users/{DemoIds.Users.Admin}/platform-role", new { role = "None", reason = "Stepping down." });
        await self.ShouldBeProblemAsync(409, "resource.conflict");
    }

    [Fact]
    public async Task Staff_role_without_mfa_has_no_staff_powers()
    {
        // Same admin user, but the identity provider did not assert MFA.
        var admin = api.ForIdentity(DemoIds.Users.Admin.ToString(), "admin@sandbox.example", "Avery Admin", hasMfa: false);
        Assert.Equal("None", (await admin.GetJsonAsync("/v1/me")).GetProperty("platformRole").GetString());
        await (await admin.GetAsync("/v1/admin/users")).ShouldBeProblemAsync(403, "auth.forbidden");

        var withMfa = api.ForIdentity(DemoIds.Users.Admin.ToString(), "admin@sandbox.example", "Avery Admin", hasMfa: true);
        Assert.Equal("Admin", (await withMfa.GetJsonAsync("/v1/me")).GetProperty("platformRole").GetString());
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await api.Anonymous().GetAsync("/v1/categories");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public void Actor_defaults_to_guest()
    {
        ICurrentActor actor = new ActorContext();
        Assert.False(actor.IsAuthenticated);
    }
}
