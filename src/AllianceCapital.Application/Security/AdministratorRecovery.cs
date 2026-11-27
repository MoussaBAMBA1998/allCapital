using System.Security.Cryptography;

namespace AllianceCapital.Application.Security;

public enum RecoveryMethod { Phrase, Code }

public sealed class RecoverySetup
{
    public string Phrase { get; }
    public string Code { get; }

    private RecoverySetup(string phrase)
    {
        Phrase = phrase;
        Code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    }

    public static RecoverySetup Generate(string phrase)
    {
        ArgumentNullException.ThrowIfNull(phrase);
        if (string.IsNullOrWhiteSpace(phrase)) throw new ArgumentException("Saisissez une phrase de récupération.");
        if (phrase.Length > 2048) throw new ArgumentException("La phrase peut contenir jusqu’à 2048 caractères.");
        return new RecoverySetup(phrase);
    }
}

public interface IAdministratorRecovery
{
    void Initialize(string administratorName,string administratorPassword,string standardPassword,RecoverySetup setup);
    string? AdministratorUsername();
    void Renew(AccountIdentity identity,string currentPassword,string newPassword,RecoverySetup setup);
    void Recover(string username,RecoveryMethod method,string secret,string newPassword,RecoverySetup setup);
}
