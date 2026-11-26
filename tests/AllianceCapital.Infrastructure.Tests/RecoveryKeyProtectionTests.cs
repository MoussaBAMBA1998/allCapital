using System.Security.Cryptography;
using AllianceCapital.Infrastructure.Backup;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Requires actual Windows DPAPI"; }
}

public sealed class RecoveryKeyProtectionTests
{
    private const string Passphrase = "Phrase de récupération fictive 2027!";
    [Fact] public void RecoveryEnvelopeIsPortableAuthenticatedAndBoundToProfile()
    {
        Guid profile = Guid.NewGuid(); byte[] key = RecoveryKeyProtection.CreateKey();
        byte[] first = RecoveryKeyProtection.CreateRecoveryEnvelope(profile, key, Passphrase);
        byte[] second = RecoveryKeyProtection.CreateRecoveryEnvelope(profile, key, Passphrase);
        Assert.NotEqual(first, second);
        byte[] recovered = RecoveryKeyProtection.RecoverFromEnvelope(profile, first, Passphrase);
        try { Assert.Equal(key, recovered); }
        finally { CryptographicOperations.ZeroMemory(recovered); CryptographicOperations.ZeroMemory(key); }
        Assert.Throws<CryptographicException>(() => RecoveryKeyProtection.RecoverFromEnvelope(Guid.NewGuid(), first, Passphrase));
        Assert.Throws<CryptographicException>(() => RecoveryKeyProtection.RecoverFromEnvelope(profile, first, "Mauvaise phrase secrète"));
        first[^1] ^= 1;
        Assert.Throws<CryptographicException>(() => RecoveryKeyProtection.RecoverFromEnvelope(profile, first, Passphrase));
    }
    [Fact] public void RejectsInvalidInputsAndGeneralBackupPayload()
    {
        var profile=Guid.NewGuid(); var key=RecoveryKeyProtection.CreateKey();
        Assert.Throws<ArgumentException>(()=>RecoveryKeyProtection.CreateRecoveryEnvelope(Guid.Empty,key,Passphrase));
        Assert.Throws<ArgumentException>(()=>RecoveryKeyProtection.CreateRecoveryEnvelope(profile,new byte[31],Passphrase));
        Assert.Throws<CryptographicException>(()=>RecoveryKeyProtection.RecoverFromEnvelope(profile,new byte[1025],Passphrase));
        byte[] other=EncryptedBackupEnvelope.Encrypt("not-a-key"u8,Passphrase);
        Assert.Throws<CryptographicException>(()=>RecoveryKeyProtection.RecoverFromEnvelope(profile,other,Passphrase));
        CryptographicOperations.ZeroMemory(key);
    }
    [Fact] public void DpapiIsNotEmulatedOnNonWindows()
    {
        if (OperatingSystem.IsWindows()) return; // Windows-specific test is below.
        Assert.Throws<PlatformNotSupportedException>(()=>RecoveryKeyProtection.ProtectForCurrentWindowsUser(Guid.NewGuid(),new byte[32]));
        Assert.Throws<PlatformNotSupportedException>(()=>RecoveryKeyProtection.UnprotectForCurrentWindowsUser(Guid.NewGuid(),new byte[32]));
    }
    [WindowsFact] public void WindowsDpapiRoundTripWhenRunOnWindows()
    {
        Guid profile=Guid.NewGuid();byte[] key=RecoveryKeyProtection.CreateKey();
        try
        {
            byte[] protectedKey=RecoveryKeyProtection.ProtectForCurrentWindowsUser(profile,key);
            byte[] unprotected=RecoveryKeyProtection.UnprotectForCurrentWindowsUser(profile,protectedKey);
            try { Assert.Equal(key,unprotected); } finally { CryptographicOperations.ZeroMemory(unprotected); }
            Assert.Throws<CryptographicException>(()=>RecoveryKeyProtection.UnprotectForCurrentWindowsUser(Guid.NewGuid(),protectedKey));
            protectedKey[^1]^=1;
            Assert.Throws<CryptographicException>(()=>RecoveryKeyProtection.UnprotectForCurrentWindowsUser(profile,protectedKey));
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }
}
