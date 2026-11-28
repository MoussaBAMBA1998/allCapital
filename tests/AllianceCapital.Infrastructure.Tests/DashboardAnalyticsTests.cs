using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Dashboard;
using AllianceCapital.Domain.Contracts;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class DashboardAnalyticsTests
{
    private static readonly DateOnly Start=new(2024,1,1);
    private static DashboardContract Contract(long id=1,long price=300_000) => new(
        new ContractRecord(id,"full",1,"Client fictif",id,"Moto",price,0,Start,6,null,null,false,null,
            ContractKind.Installment,0,Start,true),"000",false,false,false);
    private static DashboardPayment Pay(int day,long amount,long contract=1)=>new(contract,"test",Start.AddDays(day),amount,"Espèces");

    [Fact]
    public void LeapMonthUsesEffectiveDatesAndComparesWithPreviousMonth()
    {
        DashboardData data=new([Contract()],[Pay(0,10_000),Pay(30,40_000),Pay(59,100_000),Pay(60,10_000)],[],[],0);
        var report=new DashboardReport(data,new(2024,2),Start.AddDays(90));
        Assert.Equal(29,report.CashSeries.Length);
        Assert.Equal(100_000,report.CashSeries[28]);
        Assert.Equal(100,report.CashChange);
        Assert.Empty(report.PeriodDues);
        Assert.Null(report.Rate);
        Assert.Equal(140_000,report.Remaining);
        Assert.Equal(0,report.Overdue);
        var annual=new DashboardReport(data,new(2024,null),Start.AddDays(90));
        Assert.Equal(12,annual.CashSeries.Length);
        Assert.Equal(new decimal[]{50_000,100_000,10_000},annual.CashSeries[..3]);
        Assert.Equal(1,annual.ContractSeries[0]);
        Assert.Equal(300_000,annual.ContractValue);
        Assert.Equal(100,annual.Rate);
    }

    [Fact]
    public void HistoricalRateExcludesLaterCashAndCountsOnlyDueAllocations()
    {
        DashboardData data=new([Contract()],[Pay(0,20_000),Pay(60,180_000)],[],[],0);
        var jan=new DashboardReport(data,new(2024,1),Start.AddDays(70));
        Assert.Equal(40,jan.Rate);
        Assert.Equal(20_000,jan.Cash);
        Assert.Equal(100_000,jan.Remaining);
        Assert.Equal(0,jan.Overdue);
        var march=new DashboardReport(data,new(2024,3),Start.AddDays(70));
        Assert.Equal(100,march.Rate);
        Assert.Single(march.PeriodDues);
        Assert.Equal(180_000,march.Cash);
    }

    [Fact]
    public void AgingUsesIndividualInstallmentsButPriorityContainsEachContractOnce()
    {
        var earlier=Contract(2); var later=Contract(3);
        later=later with {Sale=later.Sale with{FirstPaymentDate=Start.AddDays(2)}};
        DashboardData data=new([later,earlier],[Pay(0,20_000,2)],[],[],0);
        var report=new DashboardReport(data,new(2023,12),Start.AddDays(124));
        Assert.Equal(new long[]{2,3},report.Priority.Select(p=>p.Sale.Id));
        Assert.Equal(new decimal[]{100_000,0,100_000,180_000},report.Aging);
        Assert.Equal(380_000,report.Overdue);
        Assert.Equal(580_000,report.Remaining);
        Assert.Equal(4,report.Priority[0].Late.Count);
        Assert.Equal(94,report.Priority[0].Late[0].Age(report.Today));
        Assert.Empty(report.NewContracts);
        Assert.Empty(report.PeriodPayments);
        Assert.Null(report.CashChange);
    }

    [Fact]
    public void UnanchoredCreditCountsOnlyInitialAmountAndAuditedCreations()
    {
        var credit=Contract();
        credit=credit with {Sale=credit.Sale with {Kind=ContractKind.Credit,InitialAmount=50_000,FirstPaymentDate=null}};
        DashboardData data=new([credit],[],[new(1,Start,false,"A","0"),new(2,null,false,"B","0"),
            new(3,Start.AddDays(-1),true,"C","0")],[],0);
        var report=new DashboardReport(data,new(2024,1),Start.AddDays(10));
        Assert.Equal(50_000,report.Overdue);
        Assert.Equal(300_000,report.Remaining);
        Assert.Equal(0,report.Rate);
        Assert.Equal(50_000,report.Aging[1]);
        Assert.Equal(1,Assert.Single(report.NewClients).Id);
        Assert.Empty(report.Upcoming);
    }

    [Theory]
    [InlineData(1,0)][InlineData(7,0)][InlineData(8,1)][InlineData(30,1)]
    [InlineData(31,2)][InlineData(60,2)][InlineData(61,3)]
    public void AgingBoundaries(int days,int expected)
    {
        Assert.Equal(expected,new DueBalance(Contract().Sale,Start,100,100).AgeGroup(Start.AddDays(days)));
    }

    [Fact]
    public void StatusInventoryDocumentsAndUpcomingFiltersAreDisjoint()
    {
        var settled=Contract(2) with{TemporaryPlate=true,FinalPlate=true,Receipt=true};
        var cancelled=Contract(3);cancelled=cancelled with{Sale=cancelled.Sale with{Cancelled=true}};
        DashboardData data=new([Contract(),settled,cancelled],[Pay(0,300_000,2)],[],
            [new(1,"Delivered","A"),new(2,"SoldAwaitingDelivery","B"),new(3,"Available","C")],0);
        var report=new DashboardReport(data,new(2024,null),Start.AddDays(23));
        Assert.Single(report.WithoutDelay);
        Assert.Single(report.Settled);
        Assert.Empty(report.Priority);
        Assert.Equal(1,Assert.Single(report.Upcoming).Sale.Id);
        Assert.Equal(1,Assert.Single(report.PendingReceipts).Sale.Id);
        Assert.Equal(1,Assert.Single(report.PendingPlates).Sale.Id);
        Assert.Equal(3,Assert.Single(report.Available).Id);
        Assert.Equal(1,Assert.Single(report.Assigned).Id);
        Assert.Equal(new[]{"Sous contrat actif","En attente de remise","Disponibles"},data.Bikes.Select(report.InventoryCategory));
    }

    [Fact]
    public void PartialYearComparisonUsesEquivalentElapsedPeriodAcrossYears()
    {
        var before=new DateOnly(2023,1,1);
        var c=Contract(); c=c with{Sale=c.Sale with{ContractDate=before,FirstPaymentDate=before}};
        DashboardData data=new([c],[new(1,"a",before,10,"A"),new(1,"b",before.AddMonths(11),100,"A"),Pay(0,20)],[],[],0);
        var report=new DashboardReport(data,new(2024,null),Start);
        Assert.Equal(100,report.CashChange);
        Assert.Equal(20,report.TodayCash);
        Assert.Equal(0,report.ContractValue);
    }

    [Fact]
    public void TotalsAllowMultipleLargeContractsAndZeroDenominators()
    {
        var data=new DashboardData([Contract(1,long.MaxValue),Contract(2,long.MaxValue)],[],[],[],0);
        var report=new DashboardReport(data,new(2024,1),Start);
        Assert.Equal((decimal)long.MaxValue*2,report.Remaining);
        Assert.Null(report.Rate);
        Assert.Null(report.ValueChange);
    }
}
