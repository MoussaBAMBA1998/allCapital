using AllianceCapital.Domain.Reminders;

namespace AllianceCapital.Domain.Tests;

public sealed class FixedScheduleTests
{
    [Fact]
    public void TwoMillionOverTwelveRoundsOnlyTheRegularInstallments()
    {
        var amounts = FixedSchedule.Amounts(2_000_000,12);
        Assert.Equal(168_500,amounts[0]);
        Assert.All(amounts.Skip(1),amount=>Assert.Equal(166_500,amount));
        Assert.Equal(2_000_000,amounts.Sum());
    }

    [Fact]
    public void SmallAndVeryLargeAmountsRemainExactAndPositive()
    {
        Assert.Equal(new long[] { 5,4,4 },FixedSchedule.Amounts(13,3));
        Assert.Equal(new long[] { 17 },FixedSchedule.Amounts(17,1));
        Assert.Throws<ArgumentException>(()=>FixedSchedule.Amounts(2,3));
        var amounts = FixedSchedule.Amounts(long.MaxValue,12);
        Assert.Equal(long.MaxValue,amounts.Sum());
        Assert.All(amounts,amount=>Assert.True(amount>0));
    }

    [Fact]
    public void PartialPaymentLeavesTheOriginalAmountAndDateUnchanged()
    {
        var anchor = new DateOnly(2026,9,1);
        var original = FixedSchedule.Allocate(anchor,anchor,12,2_000_000,0,[]);
        var schedule = FixedSchedule.Allocate(anchor,anchor,12,2_000_000,0,
            [new(anchor,168_500),new(anchor.AddDays(61),100_000)]);
        Assert.Equal(original.Select(e=>(e.Due,e.Amount)),schedule.Select(e=>(e.Due,e.Amount)));
        Assert.Equal((166_500L,100_000L,66_500L),(schedule[1].Amount,schedule[1].Paid,schedule[1].Unpaid));
        Assert.Equal(2_000_000-268_500,schedule.Sum(e=>e.Unpaid));
    }

    [Fact]
    public void TwoHundredThousandInNovemberSettlesNovemberAndPrepaysDecember()
    {
        var october = new DateOnly(2026,10,10);
        var november = october.AddDays(30);
        var anchor = october.AddDays(-30);
        var schedule = FixedSchedule.Allocate(anchor,anchor,3,300_000,0,[new(november,200_000),new(october,100_000)]);
        Assert.All(schedule,item=>Assert.Equal((100_000L,100_000L,0L),(item.Amount,item.Paid,item.Unpaid)));
        Assert.Equal(october,schedule[0].SettledOn);
        Assert.Equal(november,schedule[1].SettledOn);
        Assert.Equal(november,schedule[2].SettledOn);
        Assert.True(schedule[2].SettledOn < schedule[2].Due);
    }
}
