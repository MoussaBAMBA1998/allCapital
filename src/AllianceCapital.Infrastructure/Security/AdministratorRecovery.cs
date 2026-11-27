using System.Security.Cryptography;
using System.Text;
using AllianceCapital.Application.Security;
using AllianceCapital.Domain.Security;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Security;

public sealed partial class AccountService
{
    public string? AdministratorUsername()
    {
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT username FROM accounts WHERE role='Administrator'";
        return cmd.ExecuteScalar() as string;
    }

    private sealed record RecoveryState(long Id, string Username, byte[] PasswordSalt, byte[] PasswordHash,
        int PasswordIterations, byte[]? PhraseSalt, byte[]? PhraseHash, int PhraseIterations,
        byte[]? CodeHash, int Failures, long RetryAfter);

    private static RecoveryState? ReadRecovery(SqliteConnection db,SqliteTransaction tx,string username)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
SELECT a.id,a.username,a.salt,a.password_hash,a.iterations,r.phrase_salt,r.phrase_hash,r.phrase_iterations,
       r.code_hash,r.failed_attempts,r.retry_after
FROM accounts a LEFT JOIN account_recovery r ON r.account_id=a.id
WHERE a.role='Administrator' AND a.username=$username
""";
        cmd.Parameters.AddWithValue("$username",username.Trim());
        using var row = cmd.ExecuteReader();
        if (!row.Read()) return null;
        return new(row.GetInt64(0),row.GetString(1),(byte[])row[2],(byte[])row[3],row.GetInt32(4),
            row.IsDBNull(5)?null:(byte[])row[5],row.IsDBNull(6)?null:(byte[])row[6],row.IsDBNull(7)?0:row.GetInt32(7),
            row.IsDBNull(8)?null:(byte[])row[8],row.IsDBNull(9)?0:row.GetInt32(9),row.IsDBNull(10)?0:row.GetInt64(10));
    }

    private static bool Matches(byte[] expected,byte[] actual)
    {
        try { return CryptographicOperations.FixedTimeEquals(expected,actual); }
        finally { CryptographicOperations.ZeroMemory(actual); }
    }

    private static byte[] CodeHash(string code) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant()));

    public void Renew(AccountIdentity identity,string currentPassword,string newPassword,RecoverySetup setup)
    {
        ValidatePassword(newPassword);
        if (identity.Role != Role.Administrator || currentPassword.Length > 256)
            throw new UnauthorizedAccessException("Identifiants incorrects.");
        using var db = database.Open();
        using var tx = db.BeginTransaction(deferred:false);
        var state = ReadRecovery(db,tx,identity.Username);
        if (state is null || state.Id != identity.Id || Revision(state.PasswordSalt) != identity.CredentialRevision ||
            !Matches(state.PasswordHash,Hash(currentPassword,state.PasswordSalt,state.PasswordIterations)))
            throw new UnauthorizedAccessException("Identifiants incorrects.");
        Rotate(db,tx,state,newPassword,setup,"AdministratorPasswordChanged");
        tx.Commit();
    }

    public void Recover(string username,RecoveryMethod method,string secret,string newPassword,RecoverySetup setup)
    {
        ValidatePassword(newPassword);
        if (!Enum.IsDefined(method)) throw new ArgumentException("Méthode de récupération invalide.");
        using var db = database.Open();
        using var tx = db.BeginTransaction(deferred:false);
        var state = ReadRecovery(db,tx,username);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (state?.PhraseSalt is null || state.RetryAfter > now)
            throw new UnauthorizedAccessException("Récupération indisponible. Vérifiez la saisie ou réessayez dans quelques instants.");

        bool valid = method switch
        {
            RecoveryMethod.Phrase when secret.Length <= 2048 => Matches(state.PhraseHash!,Hash(secret,state.PhraseSalt,state.PhraseIterations)),
            RecoveryMethod.Code when secret.Length <= 128 => Matches(state.CodeHash!,CodeHash(secret)),
            _ => false
        };
        if (!valid)
        {
            int count = state.RetryAfter > 0 ? 1 : checked(state.Failures + 1);
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE account_recovery SET failed_attempts=$count,retry_after=$retry WHERE account_id=$id";
            cmd.Parameters.AddWithValue("$id",state.Id);
            cmd.Parameters.AddWithValue("$count",count);
            cmd.Parameters.AddWithValue("$retry",count >= 5 ? now + 60 : 0);
            cmd.ExecuteNonQuery();
            AuditCredential(db,tx,state.Id,"AdministratorRecoveryFailed");
            tx.Commit();
            throw new UnauthorizedAccessException("Récupération indisponible. Vérifiez la saisie ou réessayez dans quelques instants.");
        }
        Rotate(db,tx,state,newPassword,setup,"AdministratorPasswordRecovered");
        tx.Commit();
    }

    private static void Rotate(SqliteConnection db,SqliteTransaction tx,RecoveryState state,string password,RecoverySetup setup,string action)
    {
        if (Matches(state.PasswordHash,Hash(password,state.PasswordSalt,state.PasswordIterations)))
            throw new ArgumentException("Le nouveau mot de passe doit être différent.");
        if (state.PhraseSalt is not null && Matches(state.PhraseHash!,Hash(setup.Phrase,state.PhraseSalt,state.PhraseIterations)))
            throw new ArgumentException("Choisissez une phrase différente de la phrase actuelle.");
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Hash(password,salt,Iterations);
        try
        {
            cmd.CommandText = "UPDATE accounts SET salt=$salt,password_hash=$hash,iterations=$iterations,must_change_password=0 WHERE id=$id";
            cmd.Parameters.AddWithValue("$salt",salt);
            cmd.Parameters.AddWithValue("$hash",hash);
            cmd.Parameters.AddWithValue("$iterations",Iterations);
            cmd.Parameters.AddWithValue("$id",state.Id);
            cmd.ExecuteNonQuery();
            WriteRecovery(db,tx,state.Id,setup);
            AuditCredential(db,tx,state.Id,action);
        }
        finally { CryptographicOperations.ZeroMemory(hash); }
    }

    private static void WriteRecovery(SqliteConnection db,SqliteTransaction tx,long id,RecoverySetup setup)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        var salt = RandomNumberGenerator.GetBytes(16);
        var phrase = Hash(setup.Phrase,salt,Iterations);
        var code = CodeHash(setup.Code);
        try
        {
            cmd.CommandText = """
INSERT INTO account_recovery(account_id,phrase_salt,phrase_hash,phrase_iterations,code_hash)
VALUES($id,$salt,$phrase,$iterations,$code)
ON CONFLICT(account_id) DO UPDATE SET phrase_salt=excluded.phrase_salt,phrase_hash=excluded.phrase_hash,
 phrase_iterations=excluded.phrase_iterations,code_hash=excluded.code_hash,failed_attempts=0,retry_after=0
""";
            cmd.Parameters.AddWithValue("$id",id);
            cmd.Parameters.AddWithValue("$salt",salt);
            cmd.Parameters.AddWithValue("$phrase",phrase);
            cmd.Parameters.AddWithValue("$iterations",Iterations);
            cmd.Parameters.AddWithValue("$code",code);
            cmd.ExecuteNonQuery();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(phrase);
            CryptographicOperations.ZeroMemory(code);
        }
    }

    private static void AuditCredential(SqliteConnection db,SqliteTransaction tx,long id,string action)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details)
VALUES($id,$time,$action,'Account',$id,'{}')
""";
        cmd.Parameters.AddWithValue("$id",id);
        cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$action",action);
        cmd.ExecuteNonQuery();
    }
}
