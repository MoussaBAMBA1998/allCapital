using AllianceCapital.Application.Backups;
using AllianceCapital.Infrastructure.Backup;
// Test-only tool. Arguments contain fictitious key material; never use for production secrets.
if (args.Length != 4) return 2;
string command=args[0], file=args[1];Guid profile=Guid.Parse(args[2]);byte[] key=Convert.FromHexString(args[3]);
try
{
    using var journal=command=="create"?EncryptedRecoveryJournal.Create(file,profile,key):EncryptedRecoveryJournal.OpenExisting(file,profile,key);
    if(command is "append" or "append-and-hold")
    {
        journal.Append(new(Guid.NewGuid(),Guid.NewGuid(),RecoveryEventKind.RestoreStarted,DateTimeOffset.UtcNow,null,null,null,null,null,null));
        Console.WriteLine("COMMITTED");Console.Out.Flush();
        if(command=="append-and-hold")Thread.Sleep(Timeout.Infinite);
    }
    else if(command=="verify")Console.WriteLine(journal.ReadVerified().Count);
    else if(command!="create")return 2;
    return 0;
}
finally{System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);}
