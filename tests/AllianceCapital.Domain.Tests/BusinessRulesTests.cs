using AllianceCapital.Domain.Contracts;
using AllianceCapital.Domain.Payments;
using AllianceCapital.Domain.Reminders;
using AllianceCapital.Domain.Security;

namespace AllianceCapital.Domain.Tests;

public class BusinessRulesTests
{
    [Theory]
    [InlineData(1000000, 800000, 200000)]
    [InlineData(1000000, 0, 1000000)]
    public void BalanceUsesValidPayments(long price, long paid, long expected) =>
        Assert.Equal(expected, PaymentRules.RemainingBalance(price, paid));

    [Fact]
    public void PaymentMayEqualBalanceButNeverExceedIt()
    {
        PaymentRules.ValidateNewPayment(1000000, 800000, 200000);
        Assert.Throws<ArgumentOutOfRangeException>(() => PaymentRules.ValidateNewPayment(1000000, 800000, 200001));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaymentRules.ValidateNewPayment(1000000, 800000, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaymentRules.ValidateNewPayment(1000000, 1000000, 1));
    }

    [Fact]
    public void InvalidTotalsAreRejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PaymentRules.RemainingBalance(100, 101));

    [Theory]
    [InlineData(2027, 1, 31, 1, 2027, 2, 28)]
    [InlineData(2028, 1, 31, 1, 2028, 2, 29)]
    [InlineData(2027, 1, 10, 7, 2027, 8, 10)]
    public void DueDateUsesCalendarMonths(int y, int m, int d, int months, int ey, int em, int ed) =>
        Assert.Equal(new DateOnly(ey, em, ed), ContractRules.DueDate(new DateOnly(y, m, d), months));

    [Fact]
    public void CancellationRequiresAuthorizationNoPaymentAndVerifiedReturnIfDelivered()
    {
        Assert.True(ContractRules.CanCancel(false, false, false, false, true));
        Assert.True(ContractRules.CanCancel(false, false, true, true, true));
        Assert.False(ContractRules.CanCancel(false, true, false, false, true));
        Assert.False(ContractRules.CanCancel(false, false, true, false, true));
        Assert.False(ContractRules.CanCancel(false, false, false, false, false));
        Assert.False(ContractRules.CanCancel(true, false, false, false, true));
    }

    [Fact]
    public void EachReminderOccurrenceHasItsOwnDate()
    {
        var due = new DateOnly(2027, 8, 10);
        var occurrences = ReminderSchedule.Through(due, due.AddDays(15)).ToArray();
        Assert.Equal(new[] { -15, -7, -2, 0, 1, 8, 15 }, occurrences.Select(x => x.ScheduledDate.DayNumber - due.DayNumber));
    }

    [Fact]
    public void AdministratorHasDailyAndAdministrativePermissions()
    {
        Assert.True(RoleRules.CanPerformDailyOperations(Role.Administrator));
        Assert.True(RoleRules.CanPerformDailyOperations(Role.Standard));
        Assert.True(RoleRules.CanPerformAdministrativeOperations(Role.Administrator));
        Assert.False(RoleRules.CanPerformAdministrativeOperations(Role.Standard));
    }
}
