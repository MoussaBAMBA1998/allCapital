namespace AllianceCapital.Domain.Reminders;

public readonly record struct ScheduledPayment(DateOnly Date, long Amount);
public readonly record struct Installment(DateOnly Due, long Amount, long Unpaid, DateOnly? SettledOn);

public static class MonthlySchedule
{
    public static IReadOnlyList<Installment> Calculate(DateOnly anchor, int months, long price,
        long initialAmount, IEnumerable<ScheduledPayment> payments)
    {
        var dates = Enumerable.Range(1, months).Select(i => anchor.AddDays(30 * i)).ToArray();
        var amounts = new long[months];
        var unpaid = new long[months];
        var settled = new DateOnly?[months];
        long futureBalance = price - initialAmount;
        long initialUnpaid = initialAmount;
        int fixedCount = 0;

        void Redistribute()
        {
            int count = months - fixedCount;
            if (count == 0) return;
            long quotient = futureBalance / count;
            long remainder = futureBalance % count;
            for (int i = fixedCount; i < months; ++i)
                amounts[i] = unpaid[i] = quotient + (i - fixedCount < remainder ? 1 : 0);
        }

        Redistribute();
        foreach (var payment in payments.OrderBy(p => p.Date))
        {
            while (fixedCount < months && dates[fixedCount].AddDays(-1) <= payment.Date)
                futureBalance -= unpaid[fixedCount++];

            long available = payment.Amount;
            long initial = Math.Min(initialUnpaid, available);
            initialUnpaid -= initial;
            available -= initial;
            for (int i = 0; i < fixedCount && available > 0; ++i)
            {
                long applied = Math.Min(available, unpaid[i]);
                unpaid[i] -= applied;
                available -= applied;
                if (applied > 0 && unpaid[i] == 0) settled[i] = payment.Date;
            }
            futureBalance -= Math.Min(available, futureBalance);
            Redistribute();
        }

        return dates.Select((date, i) => new Installment(date, amounts[i], unpaid[i], settled[i])).ToArray();
    }
}
