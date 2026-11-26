using System.Security.Cryptography;
using AllianceCapital.Infrastructure.Backup;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class EncryptedBackupEnvelopeTests
{
    private const string Passphrase = "phrase-de-test-longue";
    [Fact] public void RoundTripAndRandomSaltAndNonce()
    {
        byte[] data = "Données fictives – test"u8.ToArray();
        var first = EncryptedBackupEnvelope.Encrypt(data, Passphrase);
        var second = EncryptedBackupEnvelope.Encrypt(data, Passphrase);
        Assert.NotEqual(first, second);
        Assert.Equal(data, EncryptedBackupEnvelope.Decrypt(first, Passphrase));
        Assert.Equal(data, EncryptedBackupEnvelope.Decrypt(second, Passphrase));
        Assert.DoesNotContain(Convert.ToHexString(data), Convert.ToHexString(first));
    }
    [Fact] public void WrongPassphraseFailsClosed()
    {
        var blob=EncryptedBackupEnvelope.Encrypt("fictif"u8,Passphrase);
        Assert.Throws<CryptographicException>(()=>EncryptedBackupEnvelope.Decrypt(blob,"autre-phrase-secrete"));
    }
    [Theory] [InlineData(12)] [InlineData(28)] [InlineData(48)] [InlineData(60)]
    public void TamperingIsRejected(int offset)
    {
        var blob=EncryptedBackupEnvelope.Encrypt("contenu fictif assez long"u8,Passphrase);
        blob[offset]^=1;
        Assert.Throws<CryptographicException>(()=>EncryptedBackupEnvelope.Decrypt(blob,Passphrase));
    }
    [Fact] public void InvalidAndTruncatedEnvelopesAreRejected()
    {
        var blob=EncryptedBackupEnvelope.Encrypt("fictif"u8,Passphrase);
        Assert.Throws<CryptographicException>(()=>EncryptedBackupEnvelope.Decrypt(blob[..^1],Passphrase));
        Assert.Throws<CryptographicException>(()=>EncryptedBackupEnvelope.Decrypt([],Passphrase));
        blob[0]^=1;Assert.Throws<CryptographicException>(()=>EncryptedBackupEnvelope.Decrypt(blob,Passphrase));
    }
    [Fact] public void WeakPassphraseAndEmptyPayloadAreRejected()
    {
        Assert.Throws<ArgumentException>(()=>EncryptedBackupEnvelope.Encrypt("x"u8,"court"));
        Assert.Throws<ArgumentOutOfRangeException>(()=>EncryptedBackupEnvelope.Encrypt([],Passphrase));
    }
}
