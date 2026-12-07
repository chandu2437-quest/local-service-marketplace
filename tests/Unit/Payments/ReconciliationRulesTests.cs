using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.UnitTests.Payments;

public sealed class ReconciliationRulesTests
{
    private static readonly Guid Id = Guid.Parse("00000000-0000-0000-0000-000000000001");

    private static PaymentFacts Payment(PaymentStatus status, long refunded = 0, long? ledgerCharged = null, long? ledgerRefunded = null) =>
        new(Id, Id, status, 10000, refunded, "USD",
            ledgerCharged ?? (status is PaymentStatus.Pending or PaymentStatus.Failed ? 0 : 10000), ledgerRefunded ?? refunded);

    private static ReconciliationFindingKind[] Kinds(PaymentFacts payment, BookingPhase? booking, ProcessorChargeState? processor = null) =>
        [.. ReconciliationRules.Check(payment, booking, processor).Select(f => f.Kind)];

    [Theory]
    [InlineData(PaymentStatus.Pending, 0, BookingPhase.AwaitingPayment)]
    [InlineData(PaymentStatus.Pending, 0, BookingPhase.Expired)]
    [InlineData(PaymentStatus.Failed, 0, BookingPhase.Expired)]
    [InlineData(PaymentStatus.Paid, 0, BookingPhase.Confirmed)]
    [InlineData(PaymentStatus.Paid, 0, BookingPhase.Completed)]
    // A late cancellation keeps the money; a goodwill refund can follow a finished job.
    [InlineData(PaymentStatus.Paid, 0, BookingPhase.Cancelled)]
    [InlineData(PaymentStatus.PartiallyRefunded, 2500, BookingPhase.Completed)]
    [InlineData(PaymentStatus.Refunded, 10000, BookingPhase.Cancelled)]
    [InlineData(PaymentStatus.Refunded, 10000, BookingPhase.Completed)]
    // Paid too late and sent straight back.
    [InlineData(PaymentStatus.Refunded, 10000, BookingPhase.Expired)]
    public void Honest_books_have_no_findings(PaymentStatus status, long refunded, BookingPhase booking) =>
        Assert.Empty(Kinds(Payment(status, refunded), booking));

    [Fact]
    public void The_ledger_must_add_up_to_what_the_payment_says()
    {
        Assert.Equal([ReconciliationFindingKind.LedgerCharge], Kinds(Payment(PaymentStatus.Paid, ledgerCharged: 0), BookingPhase.Confirmed));
        Assert.Equal([ReconciliationFindingKind.LedgerCharge], Kinds(Payment(PaymentStatus.Paid, ledgerCharged: 20000), BookingPhase.Confirmed));
        Assert.Equal([ReconciliationFindingKind.LedgerCharge], Kinds(Payment(PaymentStatus.Pending, ledgerCharged: 10000), BookingPhase.AwaitingPayment));
        Assert.Equal([ReconciliationFindingKind.LedgerRefund], Kinds(Payment(PaymentStatus.PartiallyRefunded, 2500, ledgerRefunded: 2000), BookingPhase.Completed));
        Assert.Equal("The ledger shows 20.00 USD refunded; the payment says 25.00 USD.",
            ReconciliationRules.Check(Payment(PaymentStatus.PartiallyRefunded, 2500, ledgerRefunded: 2000), BookingPhase.Completed, null).Single().Detail);
    }

    [Theory]
    [InlineData(PaymentStatus.Paid, 2500)]
    [InlineData(PaymentStatus.PartiallyRefunded, 0)]
    [InlineData(PaymentStatus.PartiallyRefunded, 10000)]
    [InlineData(PaymentStatus.Refunded, 9999)]
    [InlineData(PaymentStatus.Refunded, 10001)]
    public void A_status_that_contradicts_the_amounts_is_reported(PaymentStatus status, long refunded) =>
        Assert.Contains(ReconciliationFindingKind.Status, Kinds(Payment(status, refunded), BookingPhase.Cancelled));

    [Fact]
    public void A_payment_and_its_booking_must_tell_the_same_story()
    {
        Assert.Equal([ReconciliationFindingKind.BookingMissing], Kinds(Payment(PaymentStatus.Paid), null));
        Assert.Equal([ReconciliationFindingKind.BookingWithoutPayment], Kinds(Payment(PaymentStatus.Pending), BookingPhase.Confirmed));
        Assert.Equal([ReconciliationFindingKind.BookingWithoutPayment], Kinds(Payment(PaymentStatus.Failed), BookingPhase.Completed));
        Assert.Equal([ReconciliationFindingKind.PaymentWithoutBooking], Kinds(Payment(PaymentStatus.Paid), BookingPhase.Expired));
        Assert.Equal([ReconciliationFindingKind.PaymentWithoutBooking], Kinds(Payment(PaymentStatus.PartiallyRefunded, 2500), BookingPhase.AwaitingPayment));
    }

    [Fact]
    public void The_processors_own_record_is_compared_when_there_is_one()
    {
        var paid = new ProcessorChargeState(true, 10000, 0, false);
        Assert.Empty(Kinds(Payment(PaymentStatus.Paid), BookingPhase.Confirmed, paid));
        Assert.Empty(Kinds(Payment(PaymentStatus.Pending), BookingPhase.AwaitingPayment, new ProcessorChargeState(false, 0, 0, false)));
        Assert.Empty(Kinds(Payment(PaymentStatus.Refunded, 10000), BookingPhase.Cancelled, paid with { AmountRefunded = 10000 }));

        Assert.Equal([ReconciliationFindingKind.MissedPayment], Kinds(Payment(PaymentStatus.Pending), BookingPhase.AwaitingPayment, paid));
        Assert.Equal([ReconciliationFindingKind.ProcessorUnpaid], Kinds(Payment(PaymentStatus.Paid), BookingPhase.Confirmed, new ProcessorChargeState(false, 0, 0, false)));
        Assert.Equal([ReconciliationFindingKind.ProcessorAmount], Kinds(Payment(PaymentStatus.Paid), BookingPhase.Confirmed, paid with { AmountPaid = 9000 }));
        Assert.Equal([ReconciliationFindingKind.ProcessorRefund], Kinds(Payment(PaymentStatus.Paid), BookingPhase.Confirmed, paid with { AmountRefunded = 1000 }));
        Assert.Equal([ReconciliationFindingKind.ProcessorDispute], Kinds(Payment(PaymentStatus.Paid), BookingPhase.Confirmed, paid with { Disputed = true }));
    }

    [Theory]
    [InlineData(PaymentStatus.Pending, 0, 0)]
    [InlineData(PaymentStatus.Failed, 0, 0)]
    [InlineData(PaymentStatus.Paid, 0, 10000)]
    [InlineData(PaymentStatus.PartiallyRefunded, 2500, 7500)]
    [InlineData(PaymentStatus.Refunded, 10000, 0)]
    public void Only_what_was_paid_and_not_yet_returned_can_be_refunded(PaymentStatus status, long refunded, long expected) =>
        Assert.Equal(expected, RefundRules.Remaining(status, 10000, refunded));

    [Fact]
    public void Refunds_at_or_above_the_threshold_need_a_second_admin()
    {
        Assert.False(RefundRules.NeedsSecondApproval(19999, 20000));
        Assert.True(RefundRules.NeedsSecondApproval(20000, 20000));
        Assert.True(RefundRules.NeedsSecondApproval(1, 0));
    }
}
