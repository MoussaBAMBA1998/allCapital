namespace AllianceCapital.Application.Backups;

/// <summary>
/// Experimental preparation only. This service never replaces live data and its result must
/// not be used as authorization to restore: source bytes and live state can change afterwards.
/// A future restore must revalidate under its own exclusive, crash-safe maintenance protocol.
/// </summary>
public sealed class RestorePreflightService(BackupService backups)
{
    public sealed record Result(BackupSummary Candidate, BackupSummary Safety);

    public Result Prepare(string sessionToken, string sourcePath, string sourcePassphrase,
        string safetyPath, string safetyPassphrase)
    {
        // Verify enforces administrator authorization before accessing the source.
        var candidate = backups.Verify(sessionToken, sourcePath, sourcePassphrase);
        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(safetyPath),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("La sauvegarde de sécurité doit avoir un autre nom.");
        // Create does not overwrite. It independently enforces administrator authorization and
        // reads back and validates the published encrypted bytes; verify again after creation.
        var created = backups.Create(sessionToken, safetyPath, safetyPassphrase);
        var verified = backups.Verify(sessionToken, safetyPath, safetyPassphrase);
        if (created != verified) throw new InvalidDataException("Copie de sécurité incohérente.");
        return new(candidate, verified);
    }
}
