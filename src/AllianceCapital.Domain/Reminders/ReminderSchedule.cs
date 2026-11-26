namespace AllianceCapital.Domain.Reminders;

public enum ReminderKind { FifteenDaysBefore, SevenDaysBefore, TwoDaysBefore, DueDate, Overdue }
public readonly record struct ScheduledReminder(ReminderKind Kind, DateOnly ScheduledDate);

public static class ReminderSchedule
{
    public static bool Matches(DateOnly dueDate, DateOnly scheduled, ReminderKind kind) => kind switch
    {
        ReminderKind.FifteenDaysBefore => scheduled == dueDate.AddDays(-15),
        ReminderKind.SevenDaysBefore => scheduled == dueDate.AddDays(-7),
        ReminderKind.TwoDaysBefore => scheduled == dueDate.AddDays(-2),
        ReminderKind.DueDate => scheduled == dueDate,
        ReminderKind.Overdue => scheduled.DayNumber > dueDate.DayNumber && (scheduled.DayNumber - dueDate.DayNumber - 1) % 7 == 0,
        _ => false
    };

    /// <summary>Enumerates occurrences through the supplied date; persistence and relevance are separate.</summary>
    public static IEnumerable<ScheduledReminder> Through(DateOnly dueDate, DateOnly through)
    {
        var fixedDates = new[]
        {
            new ScheduledReminder(ReminderKind.FifteenDaysBefore, dueDate.AddDays(-15)),
            new ScheduledReminder(ReminderKind.SevenDaysBefore, dueDate.AddDays(-7)),
            new ScheduledReminder(ReminderKind.TwoDaysBefore, dueDate.AddDays(-2)),
            new ScheduledReminder(ReminderKind.DueDate, dueDate),
        };
        foreach (var reminder in fixedDates)
            if (reminder.ScheduledDate <= through) yield return reminder;
        if (through <= dueDate) yield break;
        var day = dueDate.AddDays(1);
        while (day <= through)
        {
            yield return new ScheduledReminder(ReminderKind.Overdue, day);
            if (through.DayNumber - day.DayNumber < 7) yield break;
            day = day.AddDays(7);
        }
    }
}
