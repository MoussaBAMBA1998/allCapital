namespace AllianceCapital.Domain.Reminders;

public readonly record struct FixedInstallment(int Number, DateOnly? Due, long Amount, long Paid, DateOnly? SettledOn)
{
    public long Unpaid => Amount - Paid;
}

public static class FixedSchedule
{
    public static long[] Amounts(long amount, int count)
    {
        if (count <= 0 || amount < count)
            throw new ArgumentException("Le montant à échelonner doit permettre au moins 1 FCFA par échéance.");
        long quotient = amount / count;
        long regular = quotient / 500 * 500;
        if (regular == 0)
        {
            long remainder = amount % count;
            return Enumerable.Range(0,count).Select(i=>quotient + (i < remainder ? 1 : 0)).ToArray();
        }

        var result = Enumerable.Repeat(regular,count).ToArray();
        result[0] = amount - (count - 1) * regular;
        return result;
    }

    public static IReadOnlyList<FixedInstallment> Allocate(DateOnly contractDate, DateOnly? anchor,
        int months, long price, long initialAmount, IEnumerable<ScheduledPayment> payments)
    {
        var schedule = new List<FixedInstallment>();
        if (initialAmount > 0) schedule.Add(new(0,contractDate,initialAmount,0,null));
        long financed = price - initialAmount;
        if (financed > 0)
        {
            var amounts = Amounts(financed,months);
            for (int i=0; i<amounts.Length; i++)
                schedule.Add(new(i+1,anchor?.AddDays(checked(30*(i+1))),amounts[i],0,null));
        }

        int next = 0;
        foreach (var payment in payments.OrderBy(p=>p.Date))
        {
            long available = payment.Amount;
            while (available > 0 && next < schedule.Count)
            {
                var item = schedule[next];
                long applied = Math.Min(available,item.Unpaid);
                available -= applied;
                item = item with { Paid=item.Paid+applied };
                schedule[next] = item.Unpaid == 0 ? item with { SettledOn=payment.Date } : item;
                if (item.Unpaid == 0)
                {
                    next++;
                }
            }
        }
        return schedule;
    }
}
