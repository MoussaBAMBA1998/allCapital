using AllianceCapital.Application.Security;

namespace AllianceCapital.Application.Backups;

// Experimental only: this contract is not connected to backup, restore or application startup.
public enum RecoveryEventKind
{
    BackupStarted = 1, BackupSucceeded, BackupFailed, RestoreStarted, RestoreFailed,
    RestoreSucceeded, RecoveryStarted, RecoveryFailed, MaintenanceRequired
}
public sealed record RecoveryJournalEvent(Guid EventId, Guid OperationId, RecoveryEventKind Kind,
    DateTimeOffset OccurredUtc, Guid? OriginGeneration, Guid? TargetGeneration,
    long? AdministratorId, string? AdministratorName, string? SourceSha256, string? SafetySha256);
public interface IRecoveryJournal
{
    // Reusing an event ID with identical content is a no-op; different content is rejected.
    void Append(RecoveryJournalEvent entry);
    IReadOnlyList<RecoveryJournalEvent> ReadVerified();
}
public sealed class RecoveryJournalService(IRecoveryJournal journal, SessionService sessions)
{
    public IReadOnlyList<RecoveryJournalEvent> Read(string? token)
    {
        sessions.RequireAdministrator(token);
        return journal.ReadVerified();
    }
}
