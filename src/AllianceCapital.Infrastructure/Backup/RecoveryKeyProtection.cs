using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace AllianceCapital.Infrastructure.Backup;

/// <summary>
/// Key-protection building blocks. These do not persist keys or activate recovery. The caller
/// must securely and durably store both blobs, authorize access, and verify backup/recovery.
/// The Windows blob is tied to the current user profile; the portable blob is protected by an
/// independent recovery passphrase. Loss of both may permanently lose journal access.
/// </summary>
public static class RecoveryKeyProtection
{
    private const int KeyBytes = 32;
    private const int PayloadBytes = 8 + 16 + KeyBytes;
    private const int MaximumProtectedBytes = 64 * 1024;
    private static ReadOnlySpan<byte> Magic => "ACJRKEY1"u8;
    private static readonly byte[] EntropyDomain = Encoding.ASCII.GetBytes("AllianceCapital/recovery-key/dpapi/v1/");

    public static byte[] CreateKey() => RandomNumberGenerator.GetBytes(KeyBytes);

    public static byte[] CreateRecoveryEnvelope(Guid profileId, ReadOnlySpan<byte> key, string recoveryPassphrase)
    {
        byte[] payload = BuildPayload(profileId, key);
        try { return EncryptedBackupEnvelope.Encrypt(payload, recoveryPassphrase); }
        finally { CryptographicOperations.ZeroMemory(payload); }
    }

    public static byte[] RecoverFromEnvelope(Guid profileId, ReadOnlySpan<byte> envelope, string recoveryPassphrase)
    {
        ValidateProfile(profileId);
        // This is a small key envelope, never a general-purpose backup archive.
        if (envelope.Length > 1024) throw new CryptographicException("Enveloppe de clé invalide.");
        byte[] payload = EncryptedBackupEnvelope.Decrypt(envelope, recoveryPassphrase);
        try { return ExtractPayload(profileId, payload); }
        finally { CryptographicOperations.ZeroMemory(payload); }
    }

    public static byte[] ProtectForCurrentWindowsUser(Guid profileId, ReadOnlySpan<byte> key)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("DPAPI exige Windows.");
        byte[] payload = BuildPayload(profileId, key), entropy = Entropy(profileId);
        try { return ProtectWindows(payload, entropy); }
        finally { CryptographicOperations.ZeroMemory(payload); CryptographicOperations.ZeroMemory(entropy); }
    }

    public static byte[] UnprotectForCurrentWindowsUser(Guid profileId, ReadOnlySpan<byte> protectedKey)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("DPAPI exige Windows.");
        ValidateProfile(profileId);
        if (protectedKey.Length is < 1 or > MaximumProtectedBytes) throw new CryptographicException("Clé protégée invalide.");
        byte[] entropy = Entropy(profileId), payload = [];
        try { payload = UnprotectWindows(protectedKey, entropy); return ExtractPayload(profileId, payload); }
        finally { CryptographicOperations.ZeroMemory(entropy); CryptographicOperations.ZeroMemory(payload); }
    }

    private static byte[] BuildPayload(Guid profileId, ReadOnlySpan<byte> key)
    {
        ValidateProfile(profileId);
        if (key.Length != KeyBytes) throw new ArgumentException("Une clé de 256 bits est requise.", nameof(key));
        byte[] payload = new byte[PayloadBytes]; Magic.CopyTo(payload); profileId.TryWriteBytes(payload.AsSpan(8, 16)); key.CopyTo(payload.AsSpan(24)); return payload;
    }
    private static byte[] ExtractPayload(Guid profileId, ReadOnlySpan<byte> payload)
    {
        if (payload.Length != PayloadBytes || !payload[..8].SequenceEqual(Magic) || new Guid(payload.Slice(8, 16)) != profileId)
            throw new CryptographicException("Enveloppe de clé invalide ou profil incompatible.");
        return payload[24..].ToArray();
    }
    private static void ValidateProfile(Guid profileId) { if (profileId == Guid.Empty) throw new ArgumentException("Identifiant de profil invalide.", nameof(profileId)); }
    private static byte[] Entropy(Guid profileId)
    {
        byte[] data = new byte[EntropyDomain.Length + 16]; EntropyDomain.CopyTo(data, 0); profileId.TryWriteBytes(data.AsSpan(EntropyDomain.Length)); return data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob input, string? description, ref DataBlob entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob input, out IntPtr description, ref DataBlob entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [SupportedOSPlatform("windows")]
    private static byte[] ProtectWindows(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> entropy) => NativeDpapi(payload, entropy, true);
    [SupportedOSPlatform("windows")]
    private static byte[] UnprotectWindows(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> entropy) => NativeDpapi(payload, entropy, false);
    [SupportedOSPlatform("windows")]
    private static byte[] NativeDpapi(ReadOnlySpan<byte> inputBytes, ReadOnlySpan<byte> entropyBytes, bool protect)
    {
        var input = Allocate(inputBytes); DataBlob entropy = default, output = default; IntPtr description = IntPtr.Zero;
        try
        {
            entropy = Allocate(entropyBytes);
            // CRYPTPROTECT_UI_FORBIDDEN; no LOCAL_MACHINE: only this Windows user profile.
            bool ok = protect
                ? CryptProtectData(ref input, null, ref entropy, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref input, out description, ref entropy, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!ok) throw new CryptographicException("Protection DPAPI impossible.", new Win32Exception(Marshal.GetLastWin32Error()));
            if (output.Length is < 1 or > MaximumProtectedBytes || output.Data == IntPtr.Zero) throw new CryptographicException("Réponse DPAPI invalide.");
            byte[] result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally
        {
            ClearAndFreeHGlobal(input); ClearAndFreeHGlobal(entropy);
            if (output.Data != IntPtr.Zero) { ZeroNative(output.Data, output.Length); LocalFree(output.Data); }
            if (description != IntPtr.Zero) LocalFree(description);
        }
    }
    private static DataBlob Allocate(ReadOnlySpan<byte> source)
    {
        IntPtr p = Marshal.AllocHGlobal(source.Length);
        try { for (int i = 0; i < source.Length; i++) Marshal.WriteByte(p, i, source[i]); return new DataBlob { Length = source.Length, Data = p }; }
        catch { ZeroNative(p, source.Length); Marshal.FreeHGlobal(p); throw; }
    }
    private static void ClearAndFreeHGlobal(DataBlob data)
    {
        if (data.Data == IntPtr.Zero) return; ZeroNative(data.Data, data.Length); Marshal.FreeHGlobal(data.Data);
    }
    private static void ZeroNative(IntPtr ptr, int size) { for (int i = 0; i < size; i++) Marshal.WriteByte(ptr, i, 0); }
}
