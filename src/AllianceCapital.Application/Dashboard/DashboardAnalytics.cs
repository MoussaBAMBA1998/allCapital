using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Security;
using AllianceCapital.Domain.Contracts;
using AllianceCapital.Domain.Reminders;

namespace AllianceCapital.Application.Dashboard;

public sealed record DashboardPayment(long ContractId, string Reference, DateOnly Date, long Amount, string Method);
public sealed record DashboardClient(long Id, DateOnly? Created, bool Archived,string Name,string Phone);
public sealed record DashboardBike(long Id, string Status, string Name);
public sealed record DashboardContract(ContractRecord Sale, string Phone, bool TemporaryPlate, bool FinalPlate, bool Receipt);
public sealed record DashboardData(List<DashboardContract> Contracts, List<DashboardPayment> Payments,
    List<DashboardClient> Clients, List<DashboardBike> Bikes, int PendingCorrections, int PendingReminders=0);
public interface IDashboardRepository { DashboardData Read(); }

public sealed record ReportingPeriod(int Year, int? Month)
{
    public DateOnly Start => new(Year,Month ?? 1,1);
    public DateOnly End => new(Year,Month ?? 12,DateTime.DaysInMonth(Year,Month ?? 12));
    public ReportingPeriod Previous => Month is null ? new(Year-1,null) :
        new(Start.AddMonths(-1).Year,Start.AddMonths(-1).Month);
    public bool Contains(DateOnly date) => date >= Start && date <= End;
    public int Bucket(DateOnly date) => Month is null ? date.Month-1 : date.Day-1;
    public int Length => Month is null ? 12 : End.Day;
}

public sealed record DueBalance(ContractRecord Sale, DateOnly Due, long Amount, long Unpaid)
{
    public int Age(DateOnly today) => today.DayNumber-Due.DayNumber;
    public int AgeGroup(DateOnly today) => Age(today) switch { <=7=>0, <=30=>1, <=60=>2, _=>3 };
}
public sealed record ContractPosition(DashboardContract Contract, long Remaining, IReadOnlyList<DueBalance> Late)
{
    public ContractRecord Sale => Contract.Sale;
    public long Overdue => Late.Sum(x=>x.Unpaid);
}
public sealed class DashboardAnalytics(IDashboardRepository repository, SessionService sessions)
{
    public void RequireAccess(string token) => sessions.RequireDaily(token);

    public DashboardReport Load(string token, ReportingPeriod period, DateOnly today)
    {
        RequireAccess(token);
        return new DashboardReport(repository.Read(),period,today);
    }
}

public sealed class DashboardReport
{
    public DashboardData Data { get; }
    public ReportingPeriod Period { get; }
    public DateOnly Today { get; }
    public DateOnly Cutoff { get; }
    public List<DashboardPayment> PeriodPayments { get; }
    public List<DashboardPayment> TodayPayments { get; }
    public List<ContractRecord> NewContracts { get; }
    public List<ContractPosition> Positions { get; } = [];
    public List<ContractPosition> Priority { get; }
    public IEnumerable<ContractPosition> Active => Positions.Where(p=>p.Remaining>0);
    public IEnumerable<ContractPosition> Settled => Positions.Where(p=>p.Remaining==0);
    public IEnumerable<ContractPosition> WithoutDelay => Active.Where(p=>p.Late.Count==0);
    public IEnumerable<ContractPosition> PendingPlates => Positions.Where(p=>!p.Contract.TemporaryPlate || !p.Contract.FinalPlate);
    public IEnumerable<ContractPosition> PendingReceipts => Positions.Where(p=>!p.Contract.Receipt);
    public IEnumerable<DashboardBike> Available => Data.Bikes.Where(b=>b.Status=="Available");
    public IEnumerable<DashboardBike> Assigned => Data.Bikes.Where(b=>AssignedBikes.Contains(b.Id));
    public string InventoryCategory(DashboardBike bike) => AssignedBikes.Contains(bike.Id) ? "Sous contrat actif" : bike.Status switch
    {
        "Available"=>"Disponibles","Reserved"=>"Réservées","Delivered"=>"Remises",
        "SoldAwaitingDelivery"=>"En attente de remise",_=>throw new InvalidOperationException("Statut de moto inconnu.")
    };
    public List<DueBalance> Upcoming { get; } = [];
    public List<DueBalance> PeriodDues { get; } = [];
    public decimal[] CashSeries { get; }
    public decimal[] ContractSeries { get; }
    public decimal[] Aging { get; } = new decimal[4];
    public decimal TodayCash => TodayPayments.Sum(x=>(decimal)x.Amount);
    public decimal Cash => CashSeries.Sum();
    public decimal ContractValue => NewContracts.Sum(x=>(decimal)x.Price);
    public decimal Remaining => Positions.Sum(x=>(decimal)x.Remaining);
    public decimal Overdue => Aging.Sum();
    public decimal? Rate { get; }
    public decimal? CashChange { get; }
    public decimal? ValueChange { get; }
    public List<DashboardClient> NewClients { get; }
    public HashSet<long> AssignedBikes { get; }
    public DashboardReport(DashboardData data, ReportingPeriod period, DateOnly today)
    {
        Data=data; Period=period; Today=today;
        Cutoff=today < period.End ? today : period.End;
        var previous=period.Previous;
        var previousCutoff=Cutoff==period.End ? previous.End :
            period.Month is null ? Cutoff.AddYears(-1) : Cutoff.AddMonths(-1);
        var receipts=data.Payments.Where(p=>p.Date<=today).ToList();
        TodayPayments=receipts.Where(p=>p.Date==today).ToList();
        PeriodPayments=receipts.Where(p=>period.Contains(p.Date)).ToList();
        CashSeries=new decimal[period.Length];
        foreach(var payment in PeriodPayments) CashSeries[period.Bucket(payment.Date)]+=payment.Amount;
        CashChange=Change(Cash,receipts.Where(p=>previous.Contains(p.Date)&&p.Date<=previousCutoff).Sum(p=>(decimal)p.Amount));
        NewClients=data.Clients.Where(c=>c.Created is {} d && period.Contains(d) && d<=today).ToList();
        var sales=data.Contracts.Where(c=>!c.Sale.Cancelled && c.Sale.ContractDate<=today).ToList();
        NewContracts=sales.Select(c=>c.Sale).Where(c=>period.Contains(c.ContractDate)).ToList();
        ContractSeries=new decimal[period.Length];
        foreach(var sale in NewContracts) ContractSeries[period.Bucket(sale.ContractDate)]++;
        ValueChange=Change(ContractValue,sales.Where(c=>previous.Contains(c.Sale.ContractDate)&&c.Sale.ContractDate<=previousCutoff).Sum(c=>(decimal)c.Sale.Price));
        var payments=receipts.ToLookup(p=>p.ContractId,p=>new ScheduledPayment(p.Date,p.Amount));
        foreach(var contract in sales)
        {
            var sale=contract.Sale;
            var effective=payments[sale.Id].ToList();
            var current=Schedule(sale,effective);
            var late=current.Where(i=>i.Unpaid>0 && i.Due<today).OrderBy(i=>i.Due).ToList();
            foreach(var item in late) Aging[item.AgeGroup(today)]+=item.Unpaid;
            Upcoming.AddRange(current.Where(i=>i.Unpaid>0 && i.Due>today && i.Due.DayNumber-today.DayNumber<=7));
            Positions.Add(new(contract,sale.Price-effective.Sum(p=>p.Amount),late));
            if(sale.ContractDate>Cutoff) continue;
            var atClose=Cutoff==today ? current : Schedule(sale,effective.Where(p=>p.Date<=Cutoff).ToList());
            PeriodDues.AddRange(atClose.Where(i=>period.Contains(i.Due)&&i.Due<=Cutoff&&i.Amount>0));
        }
        Priority=Positions.Where(p=>p.Late.Count>0).OrderBy(p=>p.Late[0].Due).ThenByDescending(p=>p.Overdue).ThenBy(p=>p.Sale.Id).ToList();
        AssignedBikes=Positions.Where(p=>p.Remaining>0).Select(p=>p.Sale.MotorcycleId).ToHashSet();
        decimal due=PeriodDues.Sum(i=>(decimal)i.Amount);
        Rate=due==0 ? null : 100*PeriodDues.Sum(i=>(decimal)(i.Amount-i.Unpaid))/due;
    }
    private static decimal? Change(decimal value,decimal previous) => previous==0 ? null : (value-previous)/previous*100;

    private static List<DueBalance> Schedule(ContractRecord c,List<ScheduledPayment> paid)
    {
        if(c.Kind==ContractKind.Historical)
            return c.DueDate is {} due ? [new(c,due,c.Price,c.Price-paid.Sum(p=>p.Amount))] : [];
        if(c.FixedSchedule)
            return FixedSchedule.Allocate(c.ContractDate,c.FirstPaymentDate,c.Months,c.Price,c.InitialAmount,paid)
                .Where(i=>i.Due.HasValue).Select(i=>new DueBalance(c,i.Due!.Value,i.Amount,i.Unpaid)).ToList();
        if(c.FirstPaymentDate is not {} anchor) return [];
        return MonthlySchedule.Calculate(anchor,c.Months,c.Price,c.InitialAmount,paid)
            .Select(i=>new DueBalance(c,i.Due,i.Amount,i.Unpaid)).ToList();
    }
}
