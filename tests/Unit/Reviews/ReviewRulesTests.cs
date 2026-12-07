using Marketplace.Modules.Reviews.BusinessObjects;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.UnitTests.Reviews;

public sealed class ReviewRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Only_a_completed_job_can_be_reviewed_and_only_for_a_while()
    {
        Assert.Null(ReviewRules.WhyNotReviewable(BookingPhase.Completed, Now.AddDays(-60), Now, 60));
        Assert.Equal("Reviews can be written up to 60 days after the job.", ReviewRules.WhyNotReviewable(BookingPhase.Completed, Now.AddDays(-61), Now, 60));
        Assert.Equal("Only completed jobs can be reviewed.", ReviewRules.WhyNotReviewable(BookingPhase.Cancelled, Now, Now, 60));
        Assert.Equal("Only completed jobs can be reviewed.", ReviewRules.WhyNotReviewable(BookingPhase.Expired, Now, Now, 60));
        foreach (var phase in new[] { BookingPhase.AwaitingPayment, BookingPhase.Confirmed, BookingPhase.InProgress })
            Assert.Equal("You can review this job once it is completed.", ReviewRules.WhyNotReviewable(phase, Now, Now, 60));
    }

    [Theory]
    [InlineData("Erin Example", "Erin E.")]
    [InlineData("  maria  de la cruz ", "maria C.")]
    [InlineData("Cher", "Cher")]
    [InlineData("someone@example.com", "A customer")]
    [InlineData("", "A customer")]
    [InlineData(null, "A customer")]
    public void Authors_are_shown_by_first_name_and_initial(string? name, string shown) =>
        Assert.Equal(shown, ReviewRules.PublicName(name));

    [Fact]
    public void The_average_has_one_decimal_and_is_absent_without_reviews()
    {
        Assert.Equal(new RatingSummary(null, 0), ReviewRules.Summarize(0, 0));
        Assert.Equal(new RatingSummary(5.0m, 1), ReviewRules.Summarize(5, 1));
        Assert.Equal(new RatingSummary(3.5m, 2), ReviewRules.Summarize(7, 2));
        Assert.Equal(new RatingSummary(4.7m, 3), ReviewRules.Summarize(14, 3));
        // 4.25 rounds up, as people expect.
        Assert.Equal(new RatingSummary(4.3m, 4), ReviewRules.Summarize(17, 4));
    }
}
