using AllianceCapital.Application.Security;

namespace AllianceCapital.Application.Stock;

public sealed record MotorcycleInput(string Brand, string Model, string Chassis, long ReferencePrice, DateOnly StockDate, string? Notes);
public sealed record MotorcycleRecord(long Id, MotorcycleInput Details, string Status);
public interface IMotorcycleRepository
{
    MotorcycleRecord Create(MotorcycleInput input, long actorId);
    IReadOnlyList<MotorcycleRecord> Search(string query);
    void Update(long id, MotorcycleInput input, long actorId);
}
public sealed class MotorcycleService(IMotorcycleRepository repository, SessionService sessions)
{
    public MotorcycleRecord Create(string token, MotorcycleInput input)
    {
        var actor = sessions.RequireDaily(token);
        return repository.Create(Validate(input), actor.Id);
    }
    public void Update(string token, long id, MotorcycleInput input)
    {
        var actor = sessions.RequireDaily(token);
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        repository.Update(id, Validate(input), actor.Id);
    }
    public static MotorcycleInput Validate(MotorcycleInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.Brand) || string.IsNullOrWhiteSpace(input.Model) || string.IsNullOrWhiteSpace(input.Chassis) || input.ReferencePrice <= 0)
            throw new ArgumentException("La marque, le modèle, le châssis et un prix positif sont obligatoires.");
        var normalized = input with { Brand = input.Brand.Trim(), Model = input.Model.Trim(), Chassis = input.Chassis.Trim(), Notes = input.Notes?.Trim() };
        if (normalized.Brand.Length > 200 || normalized.Model.Length > 200 || normalized.Chassis.Length > 200 || normalized.Notes?.Length > 2000)
            throw new ArgumentException("Le texte saisi est trop long.");
        return normalized;
    }
    public IReadOnlyList<MotorcycleRecord> Search(string token, string? query)
    {
        sessions.RequireDaily(token); return repository.Search((query ?? "").Trim());
    }
}
