using AllianceCapital.Domain.Reminders;
using AllianceCapital.Application.Security;
using AllianceCapital.Domain.Payments;
using AllianceCapital.Domain.Security;

namespace AllianceCapital.Application.Payments;

public sealed record PaymentRequest(string OperationId, long ContractId, long Amount, DateOnly Date, string Method, string? TransactionReference, string? Notes);
public sealed record ContractPaymentState(long Price, long Paid, bool Cancelled);
public sealed record PaymentReceipt(string Reference, long Amount, long NewBalance);
public sealed record PaymentHistoryItem(long Id, string Reference, long Amount, DateOnly Date, string Method, string? TransactionReference, string? Notes, bool Reversed);

public sealed record PaymentScheduleData(DateOnly ContractDate, DateOnly? Anchor, int Months, long Price,
    long InitialAmount, bool Fixed, IReadOnlyList<ScheduledPayment> Payments);
public sealed record PaymentScheduleView(bool Fixed, IReadOnlyList<FixedInstallment> Rows);

/// <summary>The repository executes the callback within one write transaction.</summary>
public interface IPaymentRepository
{
    T InTransaction<T>(Func<IPaymentTransaction, T> work);
    IReadOnlyList<PaymentHistoryItem> GetHistory(long contractId);
    PaymentScheduleData GetSchedule(long contractId);
}

public interface IPaymentTransaction
{
    ContractPaymentState? GetContract(long id);
    PaymentReceipt? FindReplay(PaymentRequest request, long actorId, long remaining);
    void InsertPayment(string reference, PaymentRequest payment, long actorId);
    void RecordAudit(long actorId, string reference, long contractId, long amount);
}

public sealed class PaymentService(IPaymentRepository repository, SessionService sessions)
{
    public IReadOnlyList<PaymentHistoryItem> History(string sessionToken, long contractId)
    {
        sessions.RequireDaily(sessionToken);
        if (contractId <= 0) throw new ArgumentOutOfRangeException(nameof(contractId));
        return repository.GetHistory(contractId);
    }
    public PaymentScheduleView Schedule(string token,long contractId,DateOnly today)
    {
        sessions.RequireDaily(token);
        var data = repository.GetSchedule(contractId);
        if (data.Fixed)
            return new(true,FixedSchedule.Allocate(data.ContractDate,data.Anchor,data.Months,data.Price,data.InitialAmount,data.Payments));
        if (data.Anchor is not { } anchor) return new(false,[]);
        var rows = MonthlySchedule.Calculate(anchor,data.Months,data.Price,data.InitialAmount,data.Payments.Where(p=>p.Date<=today))
            .Select((e,i)=>new FixedInstallment(i+1,e.Due,e.Amount,e.Amount-e.Unpaid,e.SettledOn)).ToArray();
        return new(false,rows);
    }

    public static PaymentRequest Validate(PaymentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if(request.ContractId<=0 || string.IsNullOrWhiteSpace(request.OperationId) || request.OperationId.Trim().Length>200)
            throw new ArgumentException("Contrat ou identifiant d'opération invalide (200 caractères maximum).");
        if(request.Amount<=0)throw new ArgumentException("Le montant doit être un entier positif en FCFA.");
        if(string.IsNullOrWhiteSpace(request.Method)||request.Method.Trim().Length>200)throw new ArgumentException("Le mode de paiement est obligatoire (200 caractères maximum).");
        if(request.TransactionReference?.Length>200 || request.Notes?.Length>2000)throw new ArgumentException("Référence : 200 caractères maximum ; observation : 2000 caractères maximum.");
        return request with {OperationId=request.OperationId.Trim(),Method=request.Method.Trim(),TransactionReference=request.TransactionReference?.Trim(),Notes=request.Notes?.Trim()};
    }
    public PaymentReceipt Record(string sessionToken, PaymentRequest request)
    {
        var actor = sessions.RequireDaily(sessionToken);
        request = Validate(request);
        return repository.InTransaction(tx =>
        {
            var contract = tx.GetContract(request.ContractId) ?? throw new InvalidOperationException("Contrat introuvable.");
            var replay = tx.FindReplay(request, actor.Id, checked(contract.Price - contract.Paid));
            if (replay is not null) return replay;
            if (contract.Cancelled) throw new InvalidOperationException("Le contrat est annulé.");
            PaymentRules.ValidateNewPayment(contract.Price, contract.Paid, request.Amount);
            string reference = "PAY-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
            tx.InsertPayment(reference, request, actor.Id);
            tx.RecordAudit(actor.Id, reference, request.ContractId, request.Amount);
            return new PaymentReceipt(reference, request.Amount, PaymentRules.RemainingBalance(contract.Price, checked(contract.Paid + request.Amount)));
        });
    }
}
