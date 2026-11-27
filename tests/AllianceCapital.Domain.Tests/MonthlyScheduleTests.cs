using AllianceCapital.Domain.Reminders;

namespace AllianceCapital.Domain.Tests;

public sealed class MonthlyScheduleTests
{
    [Fact]
    public void NovemberPaymentAnchorsFixedThirtyDayDatesAndExactIntegerAllocation()
    {
        var anchor = new DateOnly(2026,11,11);
        var entries = MonthlySchedule.Calculate(anchor,6,1000,0,[new(anchor,200)]);
        Assert.Equal(new DateOnly(2026,12,11),entries[0].Due);
        Assert.Equal(new DateOnly(2026,12,10),entries[0].Due.AddDays(-1));
        Assert.All(entries.Zip(entries.Skip(1)),pair=>Assert.Equal(30,pair.Second.Due.DayNumber-pair.First.Due.DayNumber));
        Assert.Equal(800,entries.Sum(e=>e.Unpaid));
        Assert.Equal(new long[] {134,134,133,133,133,133},entries.Select(e=>e.Amount));
    }

    [Fact]
    public void LatePartialPaymentsCoverOverdueBeforeReducingFutureAmounts()
    {
        var anchor = new DateOnly(2028,1,31);
        var due = new DateOnly(2028,3,1);
        var partial = MonthlySchedule.Calculate(anchor,6,700,0,[new(anchor,100),new(due.AddDays(2),40)]);
        Assert.Equal(due,partial[0].Due);
        Assert.Equal(60,partial[0].Unpaid);
        Assert.Equal(100,partial[1].Unpaid);
        var ahead = MonthlySchedule.Calculate(anchor,6,700,0,
            [new(anchor,100),new(due.AddDays(2),40),new(due.AddDays(8),160)]);
        Assert.Equal(due.AddDays(8),ahead[0].SettledOn);
        Assert.Equal(0,ahead[0].Unpaid);
        Assert.All(ahead.Skip(1),item=>Assert.Equal(80,item.Unpaid));
        Assert.Equal(partial.Select(item=>item.Due),ahead.Select(item=>item.Due));
    }

    [Fact]
    public void CreditDownPaymentIsNotSubtractedTwice()
    {
        var anchor = new DateOnly(2027,11,11);
        var entries = MonthlySchedule.Calculate(anchor,3,1000,400,[new(anchor,400)]);
        Assert.All(entries,item=>Assert.Equal(200,item.Unpaid));
        var settled = MonthlySchedule.Calculate(anchor,3,1000,400,[new(anchor,1000)]);
        Assert.All(settled,item=>Assert.Equal(0,item.Unpaid));
    }
}
