using Marketplace.Modules.Operations.BusinessObjects;

namespace Marketplace.UnitTests.Operations;

public sealed class CaseRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_case_reference_is_short_and_derived_from_its_id() =>
        Assert.Equal("CS-89ABCDEF", CaseRules.Reference(Guid.Parse("01234567-0123-0123-0123-012389abcdef")));

    [Fact]
    public void A_case_is_overdue_only_while_nobody_has_answered_past_the_response_time()
    {
        Assert.False(CaseRules.Overdue(CaseStatus.Open, Now.AddMinutes(1), null, Now));
        Assert.True(CaseRules.Overdue(CaseStatus.Open, Now, null, Now));
        Assert.True(CaseRules.Overdue(CaseStatus.InProgress, Now.AddHours(-3), null, Now));
        // Answered (even late) or resolved: no longer waiting for a first answer.
        Assert.False(CaseRules.Overdue(CaseStatus.InProgress, Now.AddHours(-3), Now.AddHours(-1), Now));
        Assert.False(CaseRules.Overdue(CaseStatus.Resolved, Now.AddHours(-3), null, Now));
    }

    [Fact]
    public void Only_a_resolved_case_is_closed()
    {
        Assert.True(CaseRules.IsOpen(CaseStatus.Open));
        Assert.True(CaseRules.IsOpen(CaseStatus.InProgress));
        Assert.False(CaseRules.IsOpen(CaseStatus.Resolved));
    }
}
