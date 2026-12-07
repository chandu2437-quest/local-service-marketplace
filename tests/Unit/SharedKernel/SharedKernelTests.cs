using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Auth;

namespace Marketplace.UnitTests.SharedKernel;

public sealed class SlugTests
{
    [Theory]
    [InlineData("Sparkle & Shine Cleaning Co.", "sparkle-shine-cleaning-co")]
    [InlineData("  Maria's   Home Cleaning ", "maria-s-home-cleaning")]
    [InlineData("Café Détail", "cafe-detail")]
    [InlineData("---", "")]
    [InlineData(null, "")]
    public void From_normalizes_text(string? input, string expected) => Assert.Equal(expected, Slug.From(input));

    [Fact]
    public void From_caps_length() => Assert.True(Slug.From(new string('a', 500)).Length <= Slug.MaxLength);

    [Theory]
    [InlineData("lone-star", true)]
    [InlineData("Lone-Star", false)]
    [InlineData("lone--star", false)]
    [InlineData("", false)]
    public void IsValid_accepts_only_canonical_slugs(string slug, bool expected) => Assert.Equal(expected, Slug.IsValid(slug));
}

public sealed class ActorContextTests
{
    private static readonly Guid ProviderA = Guid.NewGuid();
    private static readonly Guid ProviderB = Guid.NewGuid();

    private static ICurrentActor Actor(PlatformRole role, params (Guid Provider, ProviderRole Role)[] memberships)
    {
        var actor = new ActorContext();
        actor.SignIn(Guid.NewGuid(), role, hasMfa: true, memberships.ToDictionary(m => m.Provider, m => m.Role));
        return actor;
    }

    [Fact]
    public void Guest_has_no_access()
    {
        ICurrentActor guest = new ActorContext();
        Assert.False(guest.IsAuthenticated);
        Assert.False(guest.CanReadAllTenants);
        Assert.False(guest.CanWriteAllTenants);
        Assert.False(guest.HasProviderRole(ProviderA, ProviderRole.Staff));
    }

    [Fact]
    public void Owner_outranks_staff_within_own_provider_only()
    {
        var owner = Actor(PlatformRole.None, (ProviderA, ProviderRole.Owner));
        Assert.True(owner.HasProviderRole(ProviderA, ProviderRole.Staff));
        Assert.True(owner.HasProviderRole(ProviderA, ProviderRole.Owner));
        Assert.False(owner.HasProviderRole(ProviderB, ProviderRole.Staff));

        var staff = Actor(PlatformRole.None, (ProviderA, ProviderRole.Staff));
        Assert.True(staff.HasProviderRole(ProviderA, ProviderRole.Staff));
        Assert.False(staff.HasProviderRole(ProviderA, ProviderRole.Owner));
    }

    [Fact]
    public void Support_reads_all_tenants_but_cannot_write()
    {
        var support = Actor(PlatformRole.Support);
        Assert.True(support.CanReadAllTenants);
        Assert.False(support.CanWriteAllTenants);
    }

    [Fact]
    public void Admin_and_system_can_write_all_tenants()
    {
        Assert.True(Actor(PlatformRole.Admin).CanWriteAllTenants);
        var system = new ActorContext();
        system.BecomeSystem();
        Assert.True(((ICurrentActor)system).CanWriteAllTenants);
        Assert.False(system.IsAuthenticated);
    }
}

public sealed class ProviderTypeTests
{
    [Fact]
    public void Individual_allows_a_single_member()
    {
        var individual = new ProviderType("individual", "Individual", "", MaxMembers: 1);
        Assert.True(individual.AllowsAnotherMember(0));
        Assert.False(individual.AllowsAnotherMember(1));
    }

    [Fact]
    public void Unlimited_type_always_allows_members() =>
        Assert.True(new ProviderType("organization", "Organization", "", MaxMembers: null).AllowsAnotherMember(500));
}

public sealed class OutboxEventTests
{
    [Fact]
    public void Missing_empty_and_wrongly_typed_values_read_as_nothing_instead_of_failing()
    {
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(new
        {
            id = Guid.Parse("00000000-0000-0000-0000-000000000001"), empty = (Guid?)null, number = 42, text = "hello",
            time = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero), ids = new object?[] { Guid.Parse("00000000-0000-0000-0000-000000000002"), null, 7, "not-an-id" },
        });
        var e = new Marketplace.SharedKernel.Messaging.OutboxEvent(Guid.NewGuid(), "test", payload, DateTimeOffset.UtcNow);

        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000001"), e.Guid("id"));
        Assert.Null(e.Guid("empty"));
        Assert.Null(e.Guid("number"));
        Assert.Null(e.Guid("missing"));
        Assert.Equal(42, e.Number("number"));
        Assert.Null(e.Number("text"));
        Assert.Null(e.Number("empty"));
        Assert.Equal("hello", e.Text("text"));
        Assert.Null(e.Text("number"));
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero), e.Time("time"));
        Assert.Null(e.Time("number"));
        Assert.Null(e.Time("empty"));
        Assert.Equal([Guid.Parse("00000000-0000-0000-0000-000000000002")], e.Guids("ids"));
        Assert.Empty(e.Guids("text"));
    }
}
