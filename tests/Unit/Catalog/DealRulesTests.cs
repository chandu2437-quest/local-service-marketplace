using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.UnitTests.Catalog;

public sealed class DealRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Service = Guid.Parse("00000000-0000-0000-0000-000000000001");

    private static string[] Invalid(NewDeal deal)
    {
        var errors = new ValidationErrors();
        DealRules.Validate(deal, Now, errors);
        return [.. errors.ToDictionary().Keys.Order()];
    }

    [Fact]
    public void A_deal_needs_a_service_a_title_a_sensible_discount_and_an_end()
    {
        Assert.Empty(Invalid(new NewDeal(Service, "Winter special", 20, null, Now.AddDays(14))));
        Assert.Empty(Invalid(new NewDeal(Service, "Winter special", 5, Now.AddDays(1), Now.AddDays(91))));
        Assert.Equal(["endsAtUtc", "percentOff", "serviceId", "title"], Invalid(new NewDeal(null, " ", 0, null, null)));
        Assert.Equal(["percentOff"], Invalid(new NewDeal(Service, "Too generous", 71, null, Now.AddDays(1))));
        Assert.Equal(["endsAtUtc"], Invalid(new NewDeal(Service, "Already over", 20, null, Now)));
        Assert.Equal(["endsAtUtc"], Invalid(new NewDeal(Service, "Ends before it starts", 20, Now.AddDays(5), Now.AddDays(4))));
        Assert.Equal(["endsAtUtc"], Invalid(new NewDeal(Service, "Too long", 20, null, Now.AddDays(91))));
    }

    [Fact]
    public void A_deal_is_scheduled_live_or_ended()
    {
        Assert.Equal(DealState.Scheduled, DealRules.StateOf(Now.AddDays(1), Now.AddDays(2), null, Now));
        Assert.Equal(DealState.Live, DealRules.StateOf(Now, Now.AddDays(2), null, Now));
        Assert.Equal(DealState.Ended, DealRules.StateOf(Now.AddDays(-2), Now, null, Now));
        Assert.Equal(DealState.Ended, DealRules.StateOf(Now.AddDays(-2), Now.AddDays(2), Now.AddDays(-1), Now));
        Assert.Equal("Deal: Winter special (20% off)", DealRules.LineLabel("Winter special", 20));
    }

    [Fact]
    public void A_discount_comes_after_everything_else_and_before_the_minimum()
    {
        var rules = new PriceRules("USD", 5000, MinimumAmount: 4500, AddOns: [new PriceAddOn("oven", "Inside oven", 2500)]);
        var inputs = new Dictionary<string, ScopeValue>();

        var discounted = PriceCalculator.Calculate(rules, inputs, ["oven"], key => key, new PriceDiscount("Deal: Half price (50% off)", 50));
        Assert.Equal([("base", 5000L), ("addOn:oven", 2500L), ("deal", -3750L)], discounted.Lines.Select(l => (l.Code, l.Amount)).ToArray());
        // Half of 75.00 is 37.50, which is under the provider's minimum of 45.00: the minimum still holds.
        Assert.Equal((3750L, true, 4500L), (discounted.Subtotal, discounted.MinimumApplied, discounted.Total));

        var plain = PriceCalculator.Calculate(rules, inputs, ["oven"], key => key);
        Assert.Equal((7500L, 7500L), (plain.Subtotal, plain.Total));
        Assert.DoesNotContain(plain.Lines, l => l.Code == "deal");

        // Cents are rounded half up: 15% of 0.50 is 7.5 cents.
        var cents = PriceCalculator.Calculate(new PriceRules("USD", 50), inputs, [], key => key, new PriceDiscount("Deal", 15));
        Assert.Equal(42, cents.Total);
    }

    [Fact]
    public void The_lowest_price_takes_the_discount_and_respects_the_minimum()
    {
        var rules = new PriceRules("USD", 5000, MinimumAmount: 4500);
        Assert.Equal(5000, PriceCalculator.StartingAmount(rules, []));
        Assert.Equal(4500, PriceCalculator.StartingAmount(rules, [], new PriceDiscount("Deal", 20)));
        Assert.Equal(4000, PriceCalculator.StartingAmount(rules with { MinimumAmount = null }, [], new PriceDiscount("Deal", 20)));
    }
}
