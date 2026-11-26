using AllianceCapital.Application.Security;

namespace AllianceCapital.Application.Expenses;

public sealed record ExpenseInput(DateOnly Date,string Category,long Amount,string Description,long? MotorcycleId,long? ContractId);
public sealed record ExpenseRecord(long Id,ExpenseInput Details);
public interface IExpenseRepository
{
    ExpenseRecord Create(ExpenseInput input,long actorId);
    IReadOnlyList<ExpenseRecord> List();
}
public sealed class ExpenseService(IExpenseRepository repository,SessionService sessions)
{
    public static IReadOnlyList<string> Categories { get; }=Array.AsReadOnly(new[]{"Transport","Entretien","Fournitures","Loyer","Autres"});
    public ExpenseRecord Create(string token,ExpenseInput input)
    {
        var actor=sessions.RequireDaily(token);
        return repository.Create(Validate(input),actor.Id);
    }
    public static ExpenseInput Validate(ExpenseInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if(!Categories.Contains(input.Category) || input.Amount<=0 || string.IsNullOrWhiteSpace(input.Description) || input.Description.Trim().Length>2000 ||
            input.MotorcycleId is <= 0 || input.ContractId is <= 0 || (input.MotorcycleId is not null && input.ContractId is not null))
            throw new ArgumentException("Catégorie, montant, description ou association invalide.");
        return input with {Description=input.Description.Trim()};
    }
    public IReadOnlyList<ExpenseRecord> List(string token){sessions.RequireDaily(token);return repository.List();}
}
