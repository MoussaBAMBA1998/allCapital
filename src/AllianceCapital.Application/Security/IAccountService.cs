using AllianceCapital.Domain.Security;

namespace AllianceCapital.Application.Security;

public sealed record AccountIdentity(long Id, string Username, Role Role, string CredentialRevision, bool MustChangePassword = false);

/// <summary>Bootstrap creates the two accounts once, on a new installation.</summary>
public interface IAccountService
{
    bool IsInitialized();
    void Initialize(string administratorPassword, string standardPassword);
    AccountIdentity? Authenticate(string username, string password);
    void ChangeOwnPassword(long accountId, string currentPassword, string newPassword);
    bool IsSessionCurrent(AccountIdentity identity);
    void ResetOtherPassword(AccountIdentity administrator, string administratorPassword, string targetUsername, string temporaryPassword);
}
