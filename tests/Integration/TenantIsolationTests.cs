using System.Net;
using Marketplace.IntegrationTests.Support;
using Marketplace.Modules.Providers.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.IntegrationTests;

/// <summary>
/// Sprint 1 acceptance: one provider (tenant) can never read or change another provider's
/// private data, through the API or directly through the database context.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TenantIsolationTests(MarketplaceApi api)
{
    private static readonly Guid Sparkle = DemoIds.Providers.SparkleCleaning;
    private static readonly Guid LoneStar = DemoIds.Providers.LoneStarDetailing;
    private static readonly Guid Maria = DemoIds.Providers.MariaCleaning;

    private static string Workspace(Guid providerId) => $"/v1/provider/organizations/{providerId}";

    // ---- Through the API -----------------------------------------------------------------

    [Fact]
    public async Task Owner_reads_own_workspace_including_verification()
    {
        var owner = await api.SignInAsync("sparkle-owner");
        var workspace = await owner.GetJsonAsync(Workspace(Sparkle));
        Assert.Equal("Owner", workspace.GetProperty("myRole").GetString());
        Assert.Equal("Approved", workspace.GetProperty("verification").GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("lonestar-owner")] // owner of a different provider
    [InlineData("consumer")]       // no provider at all
    public async Task Outsider_cannot_read_another_providers_workspace_or_members(string persona)
    {
        var outsider = await api.SignInAsync(persona);
        await (await outsider.GetAsync(Workspace(Sparkle))).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.GetAsync(Workspace(Sparkle) + "/members")).ShouldBeProblemAsync(403, "auth.forbidden");
    }

    [Fact]
    public async Task Outsider_cannot_change_another_providers_profile_or_members()
    {
        var owner = await api.SignInAsync("sparkle-owner");
        var before = await owner.GetJsonAsync(Workspace(Sparkle));

        var outsider = await api.SignInAsync("lonestar-owner");
        var update = await outsider.PutJsonAsync(Workspace(Sparkle), new
        {
            displayName = "Hijacked", timeZoneId = "America/Chicago", rowVersion = before.GetProperty("rowVersion").GetString(),
        });
        await update.ShouldBeProblemAsync(403, "auth.forbidden");

        var add = await outsider.PostJsonAsync(Workspace(Sparkle) + "/members", new { email = "lonestar-owner@sandbox.example", role = "Owner" });
        await add.ShouldBeProblemAsync(403, "auth.forbidden");

        var remove = await outsider.DeleteAsync($"{Workspace(Sparkle)}/members/{DemoIds.Users.SparkleStaff}");
        await remove.ShouldBeProblemAsync(403, "auth.forbidden");

        var after = await owner.GetJsonAsync(Workspace(Sparkle));
        Assert.Equal(before.GetProperty("displayName").GetString(), after.GetProperty("displayName").GetString());
        Assert.Equal(before.GetProperty("rowVersion").GetString(), after.GetProperty("rowVersion").GetString());
        Assert.Equal(2, (await owner.GetJsonAsync(Workspace(Sparkle) + "/members")).GetArrayLength());
    }

    [Fact]
    public async Task Staff_sees_workspace_without_private_data_and_cannot_manage_it()
    {
        var staff = await api.SignInAsync("sparkle-staff");
        var workspace = await staff.GetJsonAsync(Workspace(Sparkle));
        Assert.Equal("Staff", workspace.GetProperty("myRole").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, workspace.GetProperty("verification").ValueKind);

        await (await staff.GetAsync(Workspace(Sparkle) + "/members")).ShouldBeProblemAsync(403, "auth.forbidden");
        var update = await staff.PutJsonAsync(Workspace(Sparkle), new
        {
            displayName = "Staff rename", timeZoneId = "America/Chicago", rowVersion = workspace.GetProperty("rowVersion").GetString(),
        });
        await update.ShouldBeProblemAsync(403, "auth.forbidden");
    }

    [Fact]
    public async Task My_providers_lists_only_the_callers_memberships()
    {
        var owner = await api.SignInAsync("lonestar-owner");
        var mine = await owner.GetJsonAsync("/v1/provider/organizations");
        Assert.Equal(LoneStar, Assert.Single(mine.EnumerateArray()).GetProperty("id").GetGuid());

        var consumer = await api.SignInAsync("consumer");
        Assert.Equal(0, (await consumer.GetJsonAsync("/v1/provider/organizations")).GetArrayLength());
    }

    [Fact]
    public async Task Support_reads_any_workspace_but_cannot_change_it()
    {
        var support = await api.SignInAsync("support");
        var workspace = await support.GetJsonAsync(Workspace(Maria));
        Assert.Equal("Approved", workspace.GetProperty("verification").GetProperty("status").GetString());

        var update = await support.PutJsonAsync(Workspace(Maria), new
        {
            displayName = "Support rename", timeZoneId = "America/Chicago", rowVersion = workspace.GetProperty("rowVersion").GetString(),
        });
        await update.ShouldBeProblemAsync(403, "auth.forbidden");
    }

    [Fact]
    public async Task Public_profile_never_exposes_private_verification_data()
    {
        var body = await (await api.Anonymous().GetAsync("/v1/providers/sparkle-and-shine-cleaning")).Content.ReadAsStringAsync();
        Assert.Contains("\"isVerified\":true", body);
        Assert.DoesNotContain("legalName", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("license", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("(fictional)", body); // the seeded legal name
    }

    [Fact]
    public async Task Guest_is_rejected_from_the_provider_portal()
    {
        var response = await api.Anonymous().GetAsync(Workspace(Sparkle));
        await response.ShouldBeProblemAsync(401, "auth.unauthenticated");
    }

    // ---- Directly through the database context (defence in depth) ------------------------

    private static Action<ActorContext> Member(Guid providerId, ProviderRole role = ProviderRole.Owner) =>
        actor => actor.SignIn(Guid.NewGuid(), PlatformRole.None, hasMfa: false, new Dictionary<Guid, ProviderRole> { [providerId] = role });

    private static Action<ActorContext> Staff(PlatformRole role) =>
        actor => actor.SignIn(Guid.NewGuid(), role, hasMfa: true, new Dictionary<Guid, ProviderRole>());

    [Fact]
    public async Task Query_filter_hides_other_tenants_private_rows()
    {
        var (verifications, memberships) = await api.AsActorAsync(Member(Sparkle), async db => (
            await db.Set<ProviderVerification>().Select(v => v.ProviderId).ToListAsync(),
            await db.Set<Membership>().Select(m => m.ProviderId).Distinct().ToListAsync()));

        Assert.Equal([Sparkle], verifications);
        Assert.Equal([Sparkle], memberships);
    }

    [Fact]
    public async Task Query_filter_cannot_be_bypassed_by_asking_for_another_tenant()
    {
        var found = await api.AsActorAsync(Member(Sparkle),
            db => db.Set<ProviderVerification>().FirstOrDefaultAsync(v => v.ProviderId == LoneStar));
        Assert.Null(found);
    }

    [Fact]
    public async Task Guest_sees_no_private_rows_and_staff_roles_see_all()
    {
        var guest = await api.AsActorAsync(_ => { }, db => db.Set<ProviderVerification>().CountAsync());
        var support = await api.AsActorAsync(Staff(PlatformRole.Support), db => db.Set<ProviderVerification>().CountAsync());
        var admin = await api.AsActorAsync(Staff(PlatformRole.Admin), db => db.Set<ProviderVerification>().CountAsync());

        Assert.Equal(0, guest);
        Assert.True(support >= 3);
        Assert.Equal(support, admin);
    }

    [Fact]
    public async Task Writing_another_tenants_row_is_rejected()
    {
        // Insert a private row for another tenant.
        await Assert.ThrowsAsync<TenantIsolationException>(() => api.AsActorAsync(Member(Sparkle), async db =>
        {
            db.Set<Membership>().Add(new Membership { Id = Guid.NewGuid(), ProviderId = LoneStar, UserId = DemoIds.Users.SparkleOwner, Role = ProviderRole.Owner });
            return await db.SaveChangesAsync();
        }));

        // Change a publicly readable row (service area) of another tenant.
        await Assert.ThrowsAsync<TenantIsolationException>(() => api.AsActorAsync(Member(Sparkle), async db =>
        {
            var location = await db.Set<ProviderLocation>().FirstAsync(l => l.ProviderId == LoneStar);
            location.ServiceRadiusMeters = 1;
            return await db.SaveChangesAsync();
        }));

        // Change the tenant itself.
        await Assert.ThrowsAsync<TenantIsolationException>(() => api.AsActorAsync(Member(Sparkle), async db =>
        {
            var provider = await db.Set<Provider>().FirstAsync(p => p.Id == LoneStar);
            provider.DisplayName = "Hijacked";
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task Moving_a_row_into_or_out_of_another_tenant_is_rejected()
    {
        await Assert.ThrowsAsync<TenantIsolationException>(() => api.AsActorAsync(Member(Sparkle), async db =>
        {
            var location = await db.Set<ProviderLocation>().FirstAsync(l => l.ProviderId == Sparkle);
            location.ProviderId = LoneStar; // give my row to another tenant
            return await db.SaveChangesAsync();
        }));

        await Assert.ThrowsAsync<TenantIsolationException>(() => api.AsActorAsync(Member(Sparkle), async db =>
        {
            var location = await db.Set<ProviderLocation>().FirstAsync(l => l.ProviderId == LoneStar);
            location.ProviderId = Sparkle; // take another tenant's row
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task Support_cannot_write_tenant_rows_even_directly()
    {
        await Assert.ThrowsAsync<TenantIsolationException>(() => api.AsActorAsync(Staff(PlatformRole.Support), async db =>
        {
            var location = await db.Set<ProviderLocation>().FirstAsync(l => l.ProviderId == Maria);
            location.ServiceRadiusMeters += 1;
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task Member_can_write_own_tenant_rows()
    {
        var radius = await api.AsActorAsync(Member(Maria), async db =>
        {
            var location = await db.Set<ProviderLocation>().FirstAsync(l => l.ProviderId == Maria);
            location.ServiceRadiusMeters += 1;
            await db.SaveChangesAsync();
            return location.ServiceRadiusMeters;
        });
        Assert.True(radius > 0);
    }
}
