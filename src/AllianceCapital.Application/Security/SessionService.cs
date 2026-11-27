using System.Collections.Concurrent;
using System.Security.Cryptography;
using AllianceCapital.Domain.Security;

namespace AllianceCapital.Application.Security;

/// <summary>In-memory bearer sessions; tokens are random, expire, and are not persisted.</summary>
public sealed class SessionService(IAccountService accounts, TimeProvider? clock = null)
{
    private readonly ConcurrentDictionary<string, Session> _sessions = new();
    private readonly object _credentialsGate = new();
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);
    private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(30);
    private const int FailureLimit = 5;
    // Process-local only: bounded three buckets, never persisted or logged. Monotonic timestamps
    // keep a wall-clock adjustment from extending the pause indefinitely.
    private readonly Dictionary<string, FailureState> _failures = new(StringComparer.Ordinal);
    private sealed record FailureState(int Count, long First, long? BlockedAt);
    private string LoginBucket(string? username)
    {
        var name=(username??"").Trim();
        if (name.Equals((accounts as IAdministratorRecovery)?.AdministratorUsername() ?? "admin",StringComparison.OrdinalIgnoreCase)) return "admin";
        if (name.Equals("standard",StringComparison.OrdinalIgnoreCase)) return "standard";
        return "other";
    }
    private sealed record Session(AccountIdentity Identity, DateTimeOffset ExpiresAt);

    public string? Login(string username, string password)
    {
        lock (_credentialsGate)
        {
            string bucket=LoginBucket(username);long now=_clock.GetTimestamp();
            FailureState? state=null;
            if (_failures.TryGetValue(bucket,out var previous))
            {
                state=previous;
                if(state.BlockedAt is long blocked)
                {
                    if(_clock.GetElapsedTime(blocked,now)<Cooldown)return null;
                    _failures.Remove(bucket);state=null;
                }
                else if(_clock.GetElapsedTime(state.First,now)>=FailureWindow){_failures.Remove(bucket);state=null;}
            }
            var identity = accounts.Authenticate(username, password);
            if (identity is null)
            {
                int count=(state?.Count??0)+1;
                _failures[bucket]=new FailureState(count,state?.First??now,count>=FailureLimit?now:null);
                return null;
            }
            _failures.Remove(bucket);
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            if (!_sessions.TryAdd(token, new Session(identity, _clock.GetUtcNow().Add(SessionLifetime))))
                throw new InvalidOperationException("Impossible de créer une session.");
            return token;
        }
    }

    public void Logout(string? token)
    {
        if (token is not null) _sessions.TryRemove(token, out _);
    }

    /// <summary>Change own password and revoke this account's sessions in this process.</summary>
    public void ChangeOwnPassword(string? token, string currentPassword, string newPassword, string confirmation)
    {
        lock (_credentialsGate)
        {
            var actor = Require(token, administrator: false, allowPasswordChange: true);
            if (newPassword != confirmation) throw new ArgumentException("Les confirmations ne correspondent pas.");
            accounts.ChangeOwnPassword(actor.Id, currentPassword, newPassword);
            foreach (var pair in _sessions)
                if (pair.Value.Identity.Id == actor.Id) _sessions.TryRemove(pair.Key, out _);
        }
    }

    public bool IsAdministrator(string token) => Require(token,administrator:false,allowPasswordChange:true).Role == Role.Administrator;

    public void RenewAdministrator(string token,string currentPassword,string newPassword,RecoverySetup setup)
    {
        lock (_credentialsGate)
        {
            var actor = Require(token,administrator:true,allowPasswordChange:true);
            ((IAdministratorRecovery)accounts).Renew(actor,currentPassword,newPassword,setup);
            foreach (var pair in _sessions)
                if (pair.Value.Identity.Id == actor.Id) _sessions.TryRemove(pair.Key,out _);
        }
    }

    public bool RequiresPasswordChange(string? token) => Require(token, administrator: false, allowPasswordChange: true).MustChangePassword;

    public void ResetOtherPassword(string? token, string administratorPassword, string targetUsername, string temporaryPassword, string confirmation)
    {
        lock (_credentialsGate)
        {
            var actor = RequireAdministrator(token);
            if (temporaryPassword != confirmation) throw new ArgumentException("Les confirmations ne correspondent pas.");
            accounts.ResetOtherPassword(actor, administratorPassword, targetUsername, temporaryPassword);
        }
    }

    public AccountIdentity RequireDaily(string? token) => Require(token, administrator: false);
    public AccountIdentity RequireAdministrator(string? token) => Require(token, administrator: true);

    private AccountIdentity Require(string? token, bool administrator, bool allowPasswordChange = false)
    {
        if (token is null || !_sessions.TryGetValue(token, out var session)) throw new UnauthorizedAccessException("Session invalide.");
        if (session.ExpiresAt <= _clock.GetUtcNow())
        {
            _sessions.TryRemove(token, out _);
            throw new UnauthorizedAccessException("La session a expiré.");
        }
        if (!RoleRules.CanPerformDailyOperations(session.Identity.Role) ||
            (administrator && !RoleRules.CanPerformAdministrativeOperations(session.Identity.Role)))
            throw new UnauthorizedAccessException("Autorisation insuffisante.");
        if (!accounts.IsSessionCurrent(session.Identity))
        {
            _sessions.TryRemove(token, out _);
            throw new UnauthorizedAccessException("La session n'est plus valide. Reconnectez-vous.");
        }
        if (session.Identity.MustChangePassword && !allowPasswordChange) throw new UnauthorizedAccessException("Le changement de mot de passe est obligatoire.");
        return session.Identity;
    }
}
