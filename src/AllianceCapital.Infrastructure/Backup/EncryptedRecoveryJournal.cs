using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AllianceCapital.Application.Backups;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Backup;

/// <summary>
/// Isolated experimental encrypted journal. Not wired to production, restore, or startup.
/// The caller must supply and protect an independent random 256-bit key. This class does not
/// provide key storage, rollback-proof external anchors, ACLs, or a maintenance protocol.
/// </summary>
public sealed class EncryptedRecoveryJournal : IRecoveryJournal, IDisposable
{
    private const long MaximumEntries = 1_000_000;
    private const int MaximumPayload = 4096;
    private const string Schema = """
CREATE TABLE journal_meta (id INTEGER PRIMARY KEY CHECK(id=1), profile BLOB NOT NULL, head INTEGER NOT NULL, head_mac BLOB NOT NULL);
CREATE TABLE journal_entry (seq INTEGER PRIMARY KEY, event_id BLOB NOT NULL UNIQUE, nonce BLOB NOT NULL UNIQUE, ciphertext BLOB NOT NULL, tag BLOB NOT NULL, prev_mac BLOB NOT NULL, mac BLOB NOT NULL);
""";
    private readonly object _sync = new();
    private readonly string _connectionString;
    private readonly Guid _profile;
    private byte[]? _encryptionKey;
    private byte[]? _authenticationKey;

    private EncryptedRecoveryJournal(string path, Guid profile, ReadOnlySpan<byte> key)
    {
        if (profile == Guid.Empty) throw new ArgumentException("Identifiant de profil invalide.", nameof(profile));
        if (key.Length != 32) throw new ArgumentException("Une clé aléatoire de 256 bits est requise.", nameof(key));
        _profile = profile;
        _connectionString = new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(path), Mode = SqliteOpenMode.ReadWrite, Pooling = false, DefaultTimeout = 5 }.ToString();
        _encryptionKey = Derive(key, "AllianceCapital/recovery/encryption/v1", profile);
        _authenticationKey = Derive(key, "AllianceCapital/recovery/authentication/v1", profile);
    }

    // CreateNew ensures an existing journal, even an empty one, is never overwritten.
    public static EncryptedRecoveryJournal Create(string path, Guid profile, ReadOnlySpan<byte> key)
    {
        var journal = new EncryptedRecoveryJournal(path, profile, key);
        try
        {
            using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            using var db = journal.Open();
            using var tx = db.BeginTransaction(deferred: false);
            using var cmd = db.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = Schema; cmd.ExecuteNonQuery();
            cmd.CommandText = "INSERT INTO journal_meta(id,profile,head,head_mac) VALUES(1,$p,0,$mac)";
            cmd.Parameters.AddWithValue("$p", profile.ToByteArray()); cmd.Parameters.AddWithValue("$mac", journal.Genesis()); cmd.ExecuteNonQuery();
            tx.Commit();
            return journal;
        }
        catch { journal.Dispose(); throw; } // preserve the partial file for inspection
    }
    public static EncryptedRecoveryJournal OpenExisting(string path, Guid profile, ReadOnlySpan<byte> key)
    {
        var journal = new EncryptedRecoveryJournal(path, profile, key);
        try { _ = journal.ReadVerified(); return journal; }
        catch { journal.Dispose(); throw; }
    }

    public void Append(RecoveryJournalEvent entry)
    {
        Validate(entry);
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(entry);
        try
        {
            if (payload.Length > MaximumPayload) throw new InvalidDataException("Événement trop volumineux.");
            lock (_sync)
            {
                EnsureNotDisposed();
                using var db = Open(); using var tx = db.BeginTransaction(deferred: false);
                var (head, previous, entries) = Verify(db, tx);
                var existing = entries.SingleOrDefault(e => e.EventId == entry.EventId);
                if (existing is not null)
                {
                    if (existing != entry) throw new InvalidDataException("Identifiant d'événement réutilisé avec un contenu différent.");
                    tx.Commit(); return;
                }
                if (head >= MaximumEntries) throw new InvalidDataException("Limite du journal atteinte.");
                long sequence = checked(head + 1); byte[] id = entry.EventId.ToByteArray();
                byte[] nonce = RandomNumberGenerator.GetBytes(12), ciphertext = new byte[payload.Length], tag = new byte[16];
                byte[] aad = Header(sequence, id, previous);
                using (var aes = new AesGcm(_encryptionKey!, 16)) aes.Encrypt(nonce, payload, ciphertext, tag, aad);
                byte[] mac = EntryMac(aad, nonce, ciphertext, tag);
                using var cmd = db.CreateCommand(); cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO journal_entry(seq,event_id,nonce,ciphertext,tag,prev_mac,mac) VALUES($s,$id,$n,$c,$t,$p,$m)";
                cmd.Parameters.AddWithValue("$s", sequence); cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$n", nonce);
                cmd.Parameters.AddWithValue("$c", ciphertext); cmd.Parameters.AddWithValue("$t", tag); cmd.Parameters.AddWithValue("$p", previous); cmd.Parameters.AddWithValue("$m", mac); cmd.ExecuteNonQuery();
                cmd.Parameters.Clear(); cmd.CommandText = "UPDATE journal_meta SET head=$s,head_mac=$m WHERE id=1 AND head=$old";
                cmd.Parameters.AddWithValue("$s", sequence); cmd.Parameters.AddWithValue("$m", mac); cmd.Parameters.AddWithValue("$old", head);
                if (cmd.ExecuteNonQuery() != 1) throw new InvalidDataException("Tête du journal incohérente.");
                tx.Commit();
            }
        }
        finally { CryptographicOperations.ZeroMemory(payload); }
    }

    public IReadOnlyList<RecoveryJournalEvent> ReadVerified()
    {
        lock (_sync)
        {
            EnsureNotDisposed(); using var db = Open(); using var tx = db.BeginTransaction();
            var (_, _, entries) = Verify(db, tx); tx.Commit(); return entries.AsReadOnly();
        }
    }

    /// <summary>Optional authenticated checkpoint; callers must protect and store it separately.
    /// It detects rollback only as far as that checkpoint. It is not a public-key signature.</summary>
    public byte[] CreateCheckpoint()
    {
        lock (_sync)
        {
            EnsureNotDisposed(); using var db = Open(); using var tx = db.BeginTransaction();
            var (head, mac, _) = Verify(db, tx);
            byte[] result = new byte[88]; _profile.ToByteArray().CopyTo(result, 0);
            BinaryPrimitives.WriteInt64BigEndian(result.AsSpan(16, 8), head); mac.CopyTo(result, 24);
            CheckpointMac(result.AsSpan(0, 56)).CopyTo(result, 56); tx.Commit(); return result;
        }
    }
    public void VerifyCheckpoint(ReadOnlySpan<byte> checkpoint)
    {
        lock (_sync)
        {
            EnsureNotDisposed();
            if (checkpoint.Length != 88 || !checkpoint[..16].SequenceEqual(_profile.ToByteArray()) ||
                !CryptographicOperations.FixedTimeEquals(CheckpointMac(checkpoint[..56]), checkpoint[56..]))
                throw new InvalidDataException("Témoin invalide.");
            long anchored = BinaryPrimitives.ReadInt64BigEndian(checkpoint.Slice(16, 8));
            using var db = Open(); using var tx = db.BeginTransaction();
            var (head, _, _) = Verify(db, tx);
            if (anchored < 0 || anchored > head) throw new InvalidDataException("Journal antérieur au témoin.");
            byte[] atAnchor;
            if (anchored == 0) atAnchor = Genesis();
            else
            {
                using var cmd = db.CreateCommand(); cmd.Transaction = tx;
                cmd.CommandText = "SELECT mac FROM journal_entry WHERE seq=$s"; cmd.Parameters.AddWithValue("$s", anchored);
                atAnchor = cmd.ExecuteScalar() as byte[] ?? throw new InvalidDataException("Témoin introuvable dans le journal.");
            }
            if (atAnchor.Length != 32 || !CryptographicOperations.FixedTimeEquals(atAnchor, checkpoint.Slice(24, 32)))
                throw new InvalidDataException("Journal divergent du témoin.");
            tx.Commit();
        }
    }
    private byte[] CheckpointMac(ReadOnlySpan<byte> data)
    {
        using var h = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, _authenticationKey!);
        h.AppendData("AllianceCapital/recovery/checkpoint/v1"u8); h.AppendData(data); return h.GetHashAndReset();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connectionString); db.Open();
        try { using var cmd = db.CreateCommand(); cmd.CommandText = "PRAGMA trusted_schema=OFF; PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;"; cmd.ExecuteNonQuery(); return db; }
        catch { db.Dispose(); throw; }
    }
    private (long Head, byte[] Mac, List<RecoveryJournalEvent> Entries) Verify(SqliteConnection db, SqliteTransaction tx)
    {
        VerifySchema(db, tx);
        using var command = db.CreateCommand(); command.Transaction = tx; command.CommandText = "PRAGMA integrity_check";
        using (var check = command.ExecuteReader()) if (!check.Read() || check.GetString(0) != "ok" || check.Read()) throw new InvalidDataException("Journal corrompu.");
        command.CommandText = "SELECT profile,head,head_mac FROM journal_meta WHERE id=1";
        long head; byte[] final;
        using (var meta = command.ExecuteReader())
        {
            if (!meta.Read()) throw new InvalidDataException("En-tête du journal absent.");
            byte[] profile = (byte[])meta[0]; head = meta.GetInt64(1); final = (byte[])meta[2];
            if (meta.Read() || !profile.AsSpan().SequenceEqual(_profile.ToByteArray()) || head < 0 || head > MaximumEntries || final.Length != 32)
                throw new InvalidDataException("En-tête du journal invalide.");
        }
        command.CommandText = "SELECT seq,event_id,nonce,ciphertext,tag,prev_mac,mac FROM journal_entry ORDER BY seq";
        var events = new List<RecoveryJournalEvent>(); byte[] previous = Genesis(); long expected = 0;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            long sequence = reader.GetInt64(0); byte[] id = (byte[])reader[1], nonce = (byte[])reader[2], cipher = (byte[])reader[3], tag = (byte[])reader[4], prev = (byte[])reader[5], mac = (byte[])reader[6];
            if (sequence != ++expected || expected > MaximumEntries || id.Length != 16 || nonce.Length != 12 || cipher.Length is < 1 or > MaximumPayload || tag.Length != 16 || prev.Length != 32 || mac.Length != 32 || !CryptographicOperations.FixedTimeEquals(previous, prev))
                throw new InvalidDataException("Chaîne du journal invalide.");
            byte[] aad = Header(sequence, id, previous); byte[] calculated = EntryMac(aad, nonce, cipher, tag);
            if (!CryptographicOperations.FixedTimeEquals(mac, calculated)) throw new InvalidDataException("Authentification du journal impossible.");
            byte[] plaintext = new byte[cipher.Length];
            try
            {
                using var aes = new AesGcm(_encryptionKey!, 16); aes.Decrypt(nonce, cipher, tag, plaintext, aad);
                var entry = JsonSerializer.Deserialize<RecoveryJournalEvent>(plaintext) ?? throw new InvalidDataException("Événement invalide.");
                Validate(entry); if (entry.EventId != new Guid(id)) throw new InvalidDataException("Identifiant d'événement invalide.");
                events.Add(entry);
            }
            catch (CryptographicException e) { throw new InvalidDataException("Authentification du journal impossible.", e); }
            catch (JsonException e) { throw new InvalidDataException("Événement invalide.", e); }
            finally { CryptographicOperations.ZeroMemory(plaintext); }
            previous = mac;
        }
        if (head != expected || !CryptographicOperations.FixedTimeEquals(previous, final)) throw new InvalidDataException("Journal tronqué ou incohérent.");
        return (head, previous, events);
    }
    private static void VerifySchema(SqliteConnection db, SqliteTransaction tx)
    {
        using var reference = new SqliteConnection("Data Source=:memory:;Pooling=False"); reference.Open();
        using (var c = reference.CreateCommand()) { c.CommandText = Schema; c.ExecuteNonQuery(); }
        static List<string> Get(SqliteConnection connection, SqliteTransaction? transaction)
        {
            using var cmd = connection.CreateCommand(); cmd.Transaction = transaction;
            cmd.CommandText = "SELECT type,name,tbl_name,coalesce(sql,'') FROM sqlite_schema WHERE substr(name,1,7)<>'sqlite_' ORDER BY type,name COLLATE BINARY";
            using var reader = cmd.ExecuteReader(); var result = new List<string>();
            while (reader.Read()) { if (result.Count >= 64) throw new InvalidDataException("Schéma invalide."); result.Add(string.Join('\u001f', reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3))); }
            return result;
        }
        if (!Get(reference, null).SequenceEqual(Get(db, tx))) throw new InvalidDataException("Schéma du journal modifié.");
    }
    private byte[] Genesis() => HMACSHA256.HashData(_authenticationKey!, Encoding.UTF8.GetBytes("AllianceCapital/recovery/genesis/v1/" + _profile.ToString("N")));
    private static byte[] Derive(ReadOnlySpan<byte> root, string domain, Guid profile) => HMACSHA256.HashData(root, Encoding.UTF8.GetBytes(domain + "/" + profile.ToString("N")));
    private byte[] Header(long seq, byte[] id, byte[] previous)
    {
        byte[] result = new byte[16 + 8 + 16 + 32]; _profile.ToByteArray().CopyTo(result, 0);
        BinaryPrimitives.WriteInt64BigEndian(result.AsSpan(16, 8), seq); id.CopyTo(result, 24); previous.CopyTo(result, 40); return result;
    }
    private byte[] EntryMac(byte[] aad, byte[] nonce, byte[] cipher, byte[] tag)
    {
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, _authenticationKey!);
        hmac.AppendData("AllianceCapital/recovery/entry/v1"u8); hmac.AppendData(aad); hmac.AppendData(nonce); hmac.AppendData(cipher); hmac.AppendData(tag); return hmac.GetHashAndReset();
    }
    private static void Validate(RecoveryJournalEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.EventId == Guid.Empty || e.OperationId == Guid.Empty || !Enum.IsDefined(e.Kind) || e.OccurredUtc.Offset != TimeSpan.Zero || e.OriginGeneration == Guid.Empty || e.TargetGeneration == Guid.Empty || e.AdministratorId is <= 0)
            throw new InvalidDataException("Événement de récupération invalide.");
        if ((e.AdministratorId is null) != (e.AdministratorName is null) || e.AdministratorName is { Length: 0 or > 80 } || (e.AdministratorName is not null && e.AdministratorName.Any(char.IsControl)))
            throw new InvalidDataException("Identité invalide.");
        static bool IsHash(string? hash) => hash is null || (hash.Length == 64 && hash.All(char.IsAsciiHexDigit));
        if (!IsHash(e.SourceSha256) || !IsHash(e.SafetySha256)) throw new InvalidDataException("Empreinte invalide.");
    }
    private void EnsureNotDisposed() { if (_encryptionKey is null || _authenticationKey is null) throw new ObjectDisposedException(nameof(EncryptedRecoveryJournal)); }
    public void Dispose()
    {
        lock (_sync)
        {
            if (_encryptionKey is not null) CryptographicOperations.ZeroMemory(_encryptionKey);
            if (_authenticationKey is not null) CryptographicOperations.ZeroMemory(_authenticationKey);
            _encryptionKey = null; _authenticationKey = null;
        }
    }
}
