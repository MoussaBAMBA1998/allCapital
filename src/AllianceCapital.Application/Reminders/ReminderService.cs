using AllianceCapital.Application.Security;

namespace AllianceCapital.Application.Reminders;

public sealed record ReminderRecord(long Id,long ContractId,string ContractReference,string Client,string Telephone,string Motorcycle,long Remaining,DateOnly DueDate,string Kind,DateOnly ScheduledDate,string? HandledAt,string? HandledBy,bool IsRelevant);
public interface IReminderRepository
{
    IReadOnlyList<ReminderRecord> RefreshAndList(DateOnly today);
    void MarkHandled(long id,long actorId,DateOnly today);
}
public sealed class ReminderService(IReminderRepository repository,SessionService sessions,TimeProvider? clock=null)
{
    private readonly TimeProvider _clock=clock??TimeProvider.System;
    public IReadOnlyList<ReminderRecord> List(string token)
    {
        sessions.RequireDaily(token);return repository.RefreshAndList(DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
    }
    public void MarkHandled(string token,long id)
    {
        var actor=sessions.RequireDaily(token);if(id<=0)throw new ArgumentOutOfRangeException(nameof(id));repository.MarkHandled(id,actor.Id,DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
    }
}
