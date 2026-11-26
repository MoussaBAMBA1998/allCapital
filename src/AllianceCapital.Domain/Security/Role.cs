namespace AllianceCapital.Domain.Security;

public enum Role { Standard, Administrator }

public static class RoleRules
{
    public static bool CanPerformDailyOperations(Role role) =>
        role is Role.Standard or Role.Administrator;
    public static bool CanPerformAdministrativeOperations(Role role) =>
        role == Role.Administrator;
}
