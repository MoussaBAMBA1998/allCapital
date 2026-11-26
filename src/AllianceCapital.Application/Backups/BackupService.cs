using AllianceCapital.Application.Security;

namespace AllianceCapital.Application.Backups;

public sealed record BackupSummary(int SchemaVersion,long Customers,long Contracts,int Documents,long DocumentBytes);
public interface IBackupRepository
{
    BackupSummary Create(string destination,string passphrase,long actorId);
    BackupSummary Verify(string source,string passphrase);
}
/// <summary>Administrator-authorized backup creation and verification. Restore is not implemented.</summary>
public sealed class BackupService(IBackupRepository repository,SessionService sessions)
{
    public bool CanManage(string token){try{sessions.RequireAdministrator(token);return true;}catch(UnauthorizedAccessException){return false;}}
    public BackupSummary Create(string token,string destination,string passphrase)
    {
        var actor=sessions.RequireAdministrator(token);if(string.IsNullOrWhiteSpace(destination))throw new ArgumentException("Choisissez une destination.");
        return repository.Create(destination,passphrase,actor.Id);
    }
    public BackupSummary Verify(string token,string source,string passphrase)
    {
        sessions.RequireAdministrator(token);if(string.IsNullOrWhiteSpace(source))throw new ArgumentException("Choisissez une sauvegarde.");
        return repository.Verify(source,passphrase);
    }
}
