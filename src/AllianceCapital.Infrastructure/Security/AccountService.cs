using System.Security.Cryptography;
using AllianceCapital.Application.Security;
using AllianceCapital.Domain.Security;
using AllianceCapital.Infrastructure.Persistence;

namespace AllianceCapital.Infrastructure.Security;

public sealed partial class AccountService(Database database) : IAccountService, IAdministratorRecovery
{
    private const int Iterations = 600_000;
    private static readonly byte[] UnknownAccountSalt = SHA256.HashData("AllianceCapital-unknown-login"u8.ToArray())[..16];
    private static byte[] Hash(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);

    public bool IsInitialized()
    {
        using var connection = database.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM accounts";
        return Convert.ToInt64(cmd.ExecuteScalar()) == 2;
    }

    public void Initialize(string administratorPassword, string standardPassword)
        => InitializeCore("admin",administratorPassword,standardPassword,null);

    public void Initialize(string administratorName,string administratorPassword,string standardPassword,RecoverySetup setup)
    {
        administratorName = administratorName.Trim();
        if (administratorName.Length is <1 or >100 || administratorName.Any(char.IsControl) ||
            administratorName.Equals("standard",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choisissez un nom d’administrateur distinct de « standard » (100 caractères maximum).");
        InitializeCore(administratorName,administratorPassword,standardPassword,setup);
    }

    private void InitializeCore(string administratorName,string administratorPassword,string standardPassword,RecoverySetup? setup)
    {
        ValidatePassword(administratorPassword);
        ValidatePassword(standardPassword);
        if (administratorPassword == standardPassword) throw new ArgumentException("Les mots de passe doivent être différents.");
        using var connection = database.Open();
        using var tx = connection.BeginTransaction();
        using var check = connection.CreateCommand();
        check.Transaction = tx;
        check.CommandText = "SELECT COUNT(*) FROM accounts";
        if (Convert.ToInt64(check.ExecuteScalar()) != 0) throw new InvalidOperationException("Les comptes sont déjà initialisés.");
        long administratorId = Insert(administratorName, Role.Administrator, administratorPassword);
        Insert("standard", Role.Standard, standardPassword);
        if (setup is not null)
        {
            WriteRecovery(connection,tx,administratorId,setup);
            AuditCredential(connection,tx,administratorId,"AdministratorRecoveryEnrolled");
        }
        tx.Commit();
        long Insert(string username, Role role, string password)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(16);
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO accounts(username,role,salt,password_hash,iterations) VALUES($u,$r,$s,$h,$i); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$u", username); cmd.Parameters.AddWithValue("$r", role.ToString());
            cmd.Parameters.AddWithValue("$s", salt); cmd.Parameters.AddWithValue("$h", Hash(password, salt, Iterations));
            cmd.Parameters.AddWithValue("$i", Iterations); return (long)cmd.ExecuteScalar()!;
        }
    }

    public AccountIdentity? Authenticate(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || password is null || password.Length > 256) return null;
        using var connection = database.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id,username,role,salt,password_hash,iterations,must_change_password FROM accounts WHERE username=$u";
        cmd.Parameters.AddWithValue("$u", username.Trim());
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            var dummy=Hash(password,UnknownAccountSalt,Iterations);CryptographicOperations.ZeroMemory(dummy);return null;
        }
        var expected = (byte[])reader[4];
        var actual = Hash(password, (byte[])reader[3], reader.GetInt32(5));
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(expected, actual)) return null;
            return new AccountIdentity(reader.GetInt64(0), reader.GetString(1), Enum.Parse<Role>(reader.GetString(2)), Revision((byte[])reader[3]),reader.GetInt32(6)!=0);
        }
        finally{CryptographicOperations.ZeroMemory(actual);}
    }

    private static string Revision(byte[] salt) => Convert.ToHexString(SHA256.HashData(salt));
    public bool IsSessionCurrent(AccountIdentity identity)
    {
        using var db=database.Open();using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT username,role,salt,must_change_password FROM accounts WHERE id=$id";cmd.Parameters.AddWithValue("$id",identity.Id);
        using var reader=cmd.ExecuteReader();
        return reader.Read() && string.Equals(reader.GetString(0),identity.Username,StringComparison.Ordinal) &&
            string.Equals(reader.GetString(1),identity.Role.ToString(),StringComparison.Ordinal) &&
            string.Equals(Revision((byte[])reader[2]),identity.CredentialRevision,StringComparison.Ordinal) && (reader.GetInt32(3)!=0)==identity.MustChangePassword;
    }

    public void ChangeOwnPassword(long accountId, string currentPassword, string newPassword)
    {
        ValidatePassword(newPassword);
        if (accountId <= 0 || currentPassword is null || currentPassword.Length > 256) throw new UnauthorizedAccessException("Mot de passe actuel incorrect.");
        if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal)) throw new ArgumentException("Le nouveau mot de passe doit être différent.");
        using var db = database.Open(); using var tx = db.BeginTransaction(deferred: false); using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT salt,password_hash,iterations,role FROM accounts WHERE id=$id"; cmd.Parameters.AddWithValue("$id", accountId);
        byte[] salt, expected; int iterations;
        using(var reader=cmd.ExecuteReader())
        {
            if(!reader.Read())throw new UnauthorizedAccessException("Mot de passe actuel incorrect.");
            if (reader.GetString(3) == Role.Administrator.ToString()) throw new InvalidOperationException("Renouvelez les moyens de récupération avec le mot de passe.");
            salt=(byte[])reader[0];expected=(byte[])reader[1];iterations=reader.GetInt32(2);
        }
        byte[] actual=Hash(currentPassword,salt,iterations);
        try { if (!CryptographicOperations.FixedTimeEquals(expected,actual)) throw new UnauthorizedAccessException("Mot de passe actuel incorrect."); }
        finally { CryptographicOperations.ZeroMemory(actual); }
        byte[] newSalt=RandomNumberGenerator.GetBytes(16), newHash=Hash(newPassword,newSalt,Iterations);
        try
        {
            cmd.Parameters.Clear();cmd.CommandText="UPDATE accounts SET salt=$s,password_hash=$h,iterations=$i,must_change_password=0 WHERE id=$id";
            cmd.Parameters.AddWithValue("$s",newSalt);cmd.Parameters.AddWithValue("$h",newHash);cmd.Parameters.AddWithValue("$i",Iterations);cmd.Parameters.AddWithValue("$id",accountId);
            if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Compte introuvable.");
            cmd.Parameters.Clear();cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($id,$at,'PasswordChanged','Account',$id,'{}')";
            cmd.Parameters.AddWithValue("$id",accountId);cmd.Parameters.AddWithValue("$at",DateTimeOffset.UtcNow.ToString("O"));cmd.ExecuteNonQuery();tx.Commit();
        }
        finally{CryptographicOperations.ZeroMemory(newHash);}
    }

    public void ResetOtherPassword(AccountIdentity administrator, string administratorPassword, string targetUsername, string temporaryPassword)
    {
        ValidatePassword(temporaryPassword);
        if (administrator is null || administrator.Role != Role.Administrator || administrator.MustChangePassword || administratorPassword is null || administratorPassword.Length > 256 || string.IsNullOrWhiteSpace(targetUsername))
            throw new UnauthorizedAccessException("Authentification administrateur requise.");
        using var db=database.Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT username,role,salt,password_hash,iterations,must_change_password FROM accounts WHERE id=$id";cmd.Parameters.AddWithValue("$id",administrator.Id);
        byte[] salt, expected;int iterations;
        using(var reader=cmd.ExecuteReader())
        {
            if(!reader.Read() || reader.GetString(0)!=administrator.Username || reader.GetString(1)!="Administrator" || reader.GetInt32(5)!=0 || Revision((byte[])reader[2])!=administrator.CredentialRevision)
                throw new UnauthorizedAccessException("Authentification administrateur requise.");
            salt=(byte[])reader[2];expected=(byte[])reader[3];iterations=reader.GetInt32(4);
        }
        var actual=Hash(administratorPassword,salt,iterations);
        try { if(!CryptographicOperations.FixedTimeEquals(expected,actual))throw new UnauthorizedAccessException("Authentification administrateur requise."); }
        finally{CryptographicOperations.ZeroMemory(actual);}
        cmd.Parameters.Clear();cmd.CommandText="SELECT id FROM accounts WHERE username=$username AND id<>$admin";
        cmd.Parameters.AddWithValue("$username",targetUsername.Trim());cmd.Parameters.AddWithValue("$admin",administrator.Id);
        var found=cmd.ExecuteScalar();if(found is null)throw new ArgumentException("Autre compte introuvable.");long target=(long)found;
        byte[] newSalt=RandomNumberGenerator.GetBytes(16), newHash=Hash(temporaryPassword,newSalt,Iterations);
        try
        {
            cmd.Parameters.Clear();cmd.CommandText="UPDATE accounts SET salt=$s,password_hash=$h,iterations=$i,must_change_password=1 WHERE id=$id";
            cmd.Parameters.AddWithValue("$s",newSalt);cmd.Parameters.AddWithValue("$h",newHash);cmd.Parameters.AddWithValue("$i",Iterations);cmd.Parameters.AddWithValue("$id",target);
            if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Compte introuvable.");
            cmd.Parameters.Clear();cmd.CommandText="INSERT INTO audit_events(actor_id,occurred_at,action,entity_type,entity_id,details) VALUES($actor,$at,'PasswordReset','Account',$target,'{}')";
            cmd.Parameters.AddWithValue("$actor",administrator.Id);cmd.Parameters.AddWithValue("$at",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$target",target);cmd.ExecuteNonQuery();tx.Commit();
        }
        finally{CryptographicOperations.ZeroMemory(newHash);}
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12 || password.Length > 256)
            throw new ArgumentException("Le mot de passe doit contenir entre 12 et 256 caractères.");
    }
}
