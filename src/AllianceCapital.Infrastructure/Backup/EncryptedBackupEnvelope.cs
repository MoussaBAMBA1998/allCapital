using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace AllianceCapital.Infrastructure.Backup;

/// <summary>
/// Authenticated, versioned in-memory envelope. This primitive is deliberately not a backup or
/// restore workflow: callers must separately snapshot/validate data and enforce authorization.
/// No plaintext is written to disk here. The entire payload must fit in memory.
/// </summary>
public static class EncryptedBackupEnvelope
{
    private static ReadOnlySpan<byte> Magic => "ACBKUP01"u8;
    public const int MaximumPayloadBytes = 128 * 1024 * 1024;
    private const int Iterations = 600_000;
    private const int SaltLength = 16, NonceLength = 12, TagLength = 16;
    // magic | KDF iterations | salt | nonce | plaintext length
    private const int HeaderLength = 8 + 4 + SaltLength + NonceLength + 8;

    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, string passphrase)
    {
        ValidatePassphrase(passphrase);
        if (plaintext.Length == 0 || plaintext.Length > MaximumPayloadBytes)
            throw new ArgumentOutOfRangeException(nameof(plaintext));
        byte[] envelope = new byte[checked(HeaderLength + plaintext.Length + TagLength)];
        Span<byte> header = envelope.AsSpan(0, HeaderLength);
        Magic.CopyTo(header); BinaryPrimitives.WriteInt32BigEndian(header[8..], Iterations);
        RandomNumberGenerator.Fill(header.Slice(12, SaltLength));
        RandomNumberGenerator.Fill(header.Slice(12 + SaltLength, NonceLength));
        BinaryPrimitives.WriteInt64BigEndian(header[(HeaderLength - 8)..], plaintext.Length);
        byte[] key = DeriveKey(passphrase, header.Slice(12, SaltLength));
        try
        {
            using var aes = new AesGcm(key, TagLength);
            aes.Encrypt(header.Slice(12 + SaltLength, NonceLength), plaintext,
                envelope.AsSpan(HeaderLength, plaintext.Length), envelope.AsSpan(HeaderLength + plaintext.Length, TagLength), header);
            return envelope;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    public static byte[] Decrypt(ReadOnlySpan<byte> envelope, string passphrase)
    {
        ValidatePassphrase(passphrase);
        if (envelope.Length < HeaderLength + TagLength + 1) throw InvalidEnvelope();
        var header = envelope[..HeaderLength];
        if (!header[..8].SequenceEqual(Magic) || BinaryPrimitives.ReadInt32BigEndian(header[8..]) != Iterations)
            throw InvalidEnvelope();
        long size = BinaryPrimitives.ReadInt64BigEndian(header[(HeaderLength - 8)..]);
        if (size <= 0 || size > MaximumPayloadBytes || size != envelope.Length - HeaderLength - TagLength)
            throw InvalidEnvelope();
        byte[] key = DeriveKey(passphrase, header.Slice(12, SaltLength));
        byte[] plaintext = new byte[(int)size];
        try
        {
            using var aes = new AesGcm(key, TagLength);
            aes.Decrypt(header.Slice(12 + SaltLength, NonceLength), envelope.Slice(HeaderLength, (int)size),
                envelope.Slice(HeaderLength + (int)size, TagLength), plaintext, header);
            return plaintext;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw InvalidEnvelope();
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    private static byte[] DeriveKey(string passphrase, ReadOnlySpan<byte> salt)
    {
        byte[] password = Encoding.UTF8.GetBytes(passphrase);
        try { return Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32); }
        finally { CryptographicOperations.ZeroMemory(password); }
    }
    private static void ValidatePassphrase(string passphrase)
    {
        if (passphrase is null || passphrase.Length < 12 || passphrase.Length > 1024 || string.IsNullOrWhiteSpace(passphrase))
            throw new ArgumentException("La phrase secrète doit contenir entre 12 et 1024 caractères.", nameof(passphrase));
    }
    private static CryptographicException InvalidEnvelope() => new("Archive invalide ou phrase secrète incorrecte.");
}
