using AllianceCapital.Application.Security;
using AllianceCapital.Domain.Contracts;

namespace AllianceCapital.Application.Contracts;

public sealed record ContractInput(long ClientId, long MotorcycleId, long Price, DateOnly ContractDate, int Months, string? Terms,
    ContractKind Kind = ContractKind.Historical, long InitialAmount = 0);
public sealed record ContractRecord(long Id, string Reference, long ClientId, string ClientName, long MotorcycleId, string MotorcycleName,
    long Price, long Paid, DateOnly ContractDate, int Months, string? Terms, DateOnly? DeliveryDate, bool Cancelled, string? DeliveryNotes,
    ContractKind Kind = ContractKind.Historical, long InitialAmount = 0, DateOnly? FirstPaymentDate = null, bool FixedSchedule = false)
{
    public string ShortReference => ContractRules.ShortReference(Id);
    public long Remaining => checked(Price-Paid);
    public DateOnly? DueDate => Kind == ContractKind.Historical
        ? DeliveryDate?.AddMonths(Months)
        : FirstPaymentDate?.AddDays(checked(30 * Months));
    public string Status => Cancelled ? "Annulé" : Remaining == 0 ? "Soldé" : "Actif";
}
public interface IContractRepository
{
    ContractRecord Create(ContractInput input, long actorId);
    void Deliver(long id, DateOnly date, string? notes, long actorId);
    void Cancel(long id, bool returnVerified, string reason, long actorId);
    IReadOnlyList<ContractRecord> Search(string query);
}
public sealed class ContractService(IContractRepository repository, SessionService sessions)
{
    public ContractRecord Create(string token, ContractInput input)
    {
        var actor=sessions.RequireDaily(token);
        return repository.Create(Validate(input),actor.Id);
    }
    public static ContractInput Validate(ContractInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if(input.ClientId<=0 || input.MotorcycleId<=0 || input.Price<=0 || input.Months<=0 || input.Months>1200 || input.Terms?.Length>4000)
            throw new ArgumentException("Client, moto, prix entier positif et durée de 1 à 1200 mois sont obligatoires ; conditions : 4000 caractères maximum.");
        if (!Enum.IsDefined(input.Kind) ||
            (input.Kind == ContractKind.Credit && (input.Months > 12 || input.InitialAmount <= 0 || input.InitialAmount > input.Price)) ||
            (input.Kind != ContractKind.Credit && input.InitialAmount != 0) ||
            (input.Kind == ContractKind.Installment && input.Months is not (6 or 12)))
            throw new ArgumentException("Crédit : 1 à 12 mois et somme initiale positive au plus égale au prix. Tempérament : 6 ou 12 mois.");
        long financed = input.Price - input.InitialAmount;
        if (input.Kind != ContractKind.Historical && financed > 0 && financed < input.Months)
            throw new ArgumentException("Le montant à échelonner doit permettre au moins 1 FCFA par échéance.");
        try
        {
            if (input.Kind == ContractKind.Historical) _ = ContractRules.DueDate(input.ContractDate,input.Months);
            else _ = input.ContractDate.AddDays(30 * input.Months);
        }
        catch(ArgumentOutOfRangeException){ throw new ArgumentException("La durée ne permet pas de calculer une échéance valide à partir de la date du contrat."); }
        return input with { Terms=input.Terms?.Trim() };
    }
    public static void ValidateDeliveryDate(DateOnly date,DateOnly contractDate,int months)
    {
        if(date<contractDate)throw new ArgumentException("La remise ne peut pas précéder le contrat.");
        try { _=ContractRules.DueDate(date,months); }
        catch(ArgumentOutOfRangeException){throw new ArgumentException("Cette date et cette durée ne permettent pas de calculer une échéance valide.");}
    }
    public void Deliver(string token,long id,DateOnly date,string? notes)
    {
        var actor=sessions.RequireDaily(token);
        if(id<=0 || notes?.Length>4000) throw new ArgumentException("Remise invalide.");
        repository.Deliver(id,date,notes?.Trim(),actor.Id);
    }
    public void Cancel(string token,long id,bool returnVerified,string reason)
    {
        var actor=sessions.RequireAdministrator(token);
        if(id<=0 || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length>2000) throw new ArgumentException("Un motif d'annulation est obligatoire.");
        repository.Cancel(id,returnVerified,reason.Trim(),actor.Id);
    }
    public IReadOnlyList<ContractRecord> Search(string token,string? query)
    {
        sessions.RequireDaily(token); return repository.Search((query??"").Trim());
    }
}
