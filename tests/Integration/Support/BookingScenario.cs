using System.Net.Http.Json;
using System.Text.Json;

namespace Marketplace.IntegrationTests.Support;

/// <summary>
/// Builds what tests about paid bookings start from: an approved business with one bookable
/// service, and customers with bookings. Every call makes its own provider or customer, so
/// tests do not share calendars.
/// </summary>
public sealed class BookingScenario(MarketplaceApi api)
{
    public const string Organizations = "/v1/provider/organizations";
    public const string Irving = "75038";
    /// <summary>What the standard job costs: base 50.00 plus two bedrooms and two bathrooms.</summary>
    public const long Total = 5000 + 2000 + 3000;
    private static readonly object Scope = new { bedrooms = 2, bathrooms = 2, cleaningType = "standard", frequency = "once" };
    private static readonly object Address = new { line1 = "12 Example Street", line2 = "Apt 4", city = "Irving", region = "TX", postalCode = Irving };

    public sealed record Provider(HttpClient Owner, Guid Id, Guid ServiceId);

    public sealed record Booked(HttpClient Consumer, string ConsumerEmail, Guid BookingId, string Reference, DateTimeOffset StartUtc);

    /// <summary>An approved business with one cleaning service (90 minutes), open around the clock.</summary>
    /// <param name="payouts">False leaves payout onboarding to the test (for hosts that use another processor).</param>
    public async Task<Provider> NewProviderAsync(bool payouts = true)
    {
        var owner = api.NewUser(out _);
        var provider = await (await owner.PostJsonAsync(Organizations,
            new { typeKey = "organization", displayName = $"Ops Test {Guid.NewGuid():N}"[..26], timeZoneId = "America/Chicago" })).ReadJsonAsync();
        var id = provider.GetProperty("id").GetGuid();
        (await owner.PutJsonAsync($"{Organizations}/{id}", new
        {
            displayName = provider.GetProperty("displayName").GetString(), about = "A fictional cleaner for operations tests.",
            timeZoneId = "America/Chicago", rowVersion = provider.GetProperty("rowVersion").GetString(),
        })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{id}/service-area", new { postalCode = Irving, serviceRadiusKm = 10 })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{id}/verification", new { legalName = "Ops Test LLC (fictional)" })).EnsureSuccessStatusCode();
        var categoryId = (await api.Anonymous().GetJsonAsync("/v1/categories/residential-cleaning")).GetProperty("category").GetProperty("id").GetGuid();
        var service = await (await owner.PostJsonAsync($"{Organizations}/{id}/services", new
        {
            categoryId, name = "Tidy up", description = "A fictional service.", durationMinutes = 90,
            priceRules = new
            {
                currency = "USD", baseAmount = 5000,
                adjustments = new object[] { new { field = "bedrooms", kind = "perUnit", amount = 1000 }, new { field = "bathrooms", kind = "perUnit", amount = 1500 } },
            },
        })).ReadJsonAsync();
        var serviceId = service.GetProperty("summary").GetProperty("id").GetGuid();
        (await owner.PostAsync($"/v1/provider/services/{serviceId}/publish", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"{Organizations}/{id}/submit", null)).EnsureSuccessStatusCode();
        (await (await api.SignInAsync("admin")).PostJsonAsync($"/v1/admin/providers/{id}/review",
            new { decision = "Approve", reason = "Checked for a test." })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{id}/calendar", new
        {
            travelBufferMinutes = 30,
            windows = Enum.GetNames<DayOfWeek>().Select(day => new { day, startMinute = 0, endMinute = 24 * 60 }).ToArray(),
        })).EnsureSuccessStatusCode();
        if (payouts) (await owner.PostAsync($"{Organizations}/{id}/payouts/onboarding", null)).EnsureSuccessStatusCode();
        return new Provider(owner, id, serviceId);
    }

    /// <summary>A new customer with a booking awaiting payment. <paramref name="on"/> is another host on the same database.</summary>
    public async Task<Booked> PendingBookingAsync(Provider provider, Func<HttpClient, HttpClient>? on = null, int slot = 0)
    {
        var consumer = api.NewUser(out var email);
        if (on is not null) consumer = on(consumer);
        var availability = await consumer.GetJsonAsync($"/v1/services/{provider.ServiceId}/slots?days=14");
        Assert.True(availability.GetProperty("bookable").GetBoolean());
        var start = availability.GetProperty("days").EnumerateArray().Skip(3)
            .SelectMany(d => d.GetProperty("slots").EnumerateArray()).Select(s => s.GetProperty("startUtc").GetDateTimeOffset()).ElementAt(slot);

        var quoteId = (await (await consumer.PostJsonAsync("/v1/quotes", new { serviceId = provider.ServiceId, location = Irving, inputs = Scope })).ReadJsonAsync())
            .GetProperty("id").GetGuid();
        var hold = await (await consumer.PostJsonAsync("/v1/holds", new { quoteId, startUtc = start })).ReadJsonAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/bookings")
        {
            Content = JsonContent.Create(new { holdId = hold.GetProperty("id").GetGuid(), address = Address, accessInstructions = "Gate code 0000 (fictional)" }, options: MarketplaceApi.Json),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await consumer.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var booking = await response.ReadJsonAsync();
        return new Booked(consumer, email, booking.GetProperty("id").GetGuid(), booking.GetProperty("reference").GetString()!, start);
    }

    /// <summary>A new customer with a paid, confirmed booking (sandbox processor).</summary>
    public async Task<Booked> ConfirmedBookingAsync(Provider provider, int slot = 0)
    {
        var booked = await PendingBookingAsync(provider, slot: slot);
        (await booked.Consumer.PostJsonAsync($"/v1/payments/sandbox/bookings/{booked.BookingId}/simulate", new { outcome = "succeeded" })).EnsureSuccessStatusCode();
        return booked;
    }

    /// <summary>A second admin: a new person given the admin role, signed in with two-step sign-in as admins must be.</summary>
    public async Task<HttpClient> AnotherAdminAsync()
    {
        var id = Guid.NewGuid().ToString("N");
        var client = api.ForIdentity($"test|{id}", $"admin-{id}@test.example", "Second Admin", hasMfa: true);
        var userId = (await client.GetJsonAsync("/v1/me")).GetProperty("id").GetGuid();
        (await (await api.SignInAsync("admin")).PutJsonAsync($"/v1/admin/users/{userId}/platform-role", new { role = "Admin", reason = "Second admin for a test." })).EnsureSuccessStatusCode();
        return client;
    }
}
