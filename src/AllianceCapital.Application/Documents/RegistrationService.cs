using AllianceCapital.Application.Security;

namespace AllianceCapital.Application.Documents;

public enum HandoverKind { TemporaryPlate, DepositReceipt, FinalPlate }
public sealed record DocumentHandover(long ContractId, HandoverKind Kind, DateOnly Date);
public interface IRegistrationRepository
{
    IReadOnlyList<DocumentHandover> Handovers(long contractId);
    void SaveHandovers(long contractId, IReadOnlyDictionary<HandoverKind,DateOnly?> dates, long actorId);
}

public sealed class RegistrationService(IRegistrationRepository repository,SessionService sessions)
{
    public IReadOnlyList<DocumentHandover> Handovers(string token,long contractId)
    {
        sessions.RequireDaily(token);
        return repository.Handovers(contractId);
    }

    public void SaveHandovers(string token,long contractId,IReadOnlyDictionary<HandoverKind,DateOnly?> dates)
    {
        var actor = sessions.RequireDaily(token);
        if (contractId <= 0 || dates.Keys.Any(kind=>!Enum.IsDefined(kind)) ||
            dates.Values.Any(date=>date > DateOnly.FromDateTime(DateTime.Today)))
            throw new ArgumentException("Sélectionnez un contrat et des dates de remise effectives.");
        repository.SaveHandovers(contractId,dates,actor.Id);
    }
}
