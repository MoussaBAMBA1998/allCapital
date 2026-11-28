using AllianceCapital.Application.Security;
using AllianceCapital.Application.Expenses;

namespace AllianceCapital.Application.Approvals;

public sealed record PaymentCorrection(long PaymentId,long Amount,DateOnly Date,string Method,string? TransactionReference,string? Notes,string Reason);
public sealed record ExpenseCorrection(long ExpenseId,ExpenseInput Proposed,string Reason);
public sealed record DeliveryCorrection(long ContractId,DateOnly Date,string? Notes,string Reason);
public sealed record ApprovalRecord(long Id,string Kind,long TargetId,string ProposedData,string Reason,string RequestedBy,string RequestedAt,string Status,string? DecidedBy,string? DecidedAt,string? DecisionReason, long? ContractId = null);
public interface IApprovalRepository
{
    long RequestPayment(PaymentCorrection input,long actorId);
    long RequestDelivery(DeliveryCorrection input,long actorId);
    long RequestExpense(ExpenseCorrection input,long actorId);
    IReadOnlyList<ApprovalRecord> List();
    void Decide(long requestId,bool approve,string? reason,long actorId);
}
public sealed class ApprovalService(IApprovalRepository repository,SessionService sessions)
{
    public long RequestPayment(string token,PaymentCorrection input)
    {
        var actor=sessions.RequireDaily(token);ArgumentNullException.ThrowIfNull(input);
        if(input.PaymentId<=0||input.Amount<=0||string.IsNullOrWhiteSpace(input.Method)||input.Method.Trim().Length>200||input.TransactionReference?.Length>200||input.Notes?.Length>2000||string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Trim().Length>2000)
            throw new ArgumentException("Paiement, montant positif, mode et motif sont obligatoires.");
        return repository.RequestPayment(input with{Method=input.Method.Trim(),Reason=input.Reason.Trim(),Notes=input.Notes?.Trim(),TransactionReference=input.TransactionReference?.Trim()},actor.Id);
    }
    public long RequestDelivery(string token,DeliveryCorrection input)
    {
        var actor=sessions.RequireDaily(token);ArgumentNullException.ThrowIfNull(input);
        if(input.ContractId<=0||string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Trim().Length>2000||input.Notes?.Length>4000)throw new ArgumentException("Le contrat et le motif sont obligatoires.");
        return repository.RequestDelivery(input with{Reason=input.Reason.Trim(),Notes=input.Notes?.Trim()},actor.Id);
    }
    public long RequestExpense(string token,ExpenseCorrection input)
    {
        var actor=sessions.RequireDaily(token);ArgumentNullException.ThrowIfNull(input);
        if(input.ExpenseId<=0||string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Trim().Length>2000)throw new ArgumentException("La dépense et le motif sont obligatoires.");
        return repository.RequestExpense(input with { Proposed=ExpenseService.Validate(input.Proposed), Reason=input.Reason.Trim() },actor.Id);
    }
    public IReadOnlyList<ApprovalRecord> List(string token){sessions.RequireDaily(token);return repository.List();}
    public void Decide(string token,long id,bool approve,string? reason)
    {
        var actor=sessions.RequireAdministrator(token);
        if(id<=0||(!approve&&string.IsNullOrWhiteSpace(reason))||reason?.Trim().Length>2000)throw new ArgumentException("Un motif de rejet est obligatoire.");
        repository.Decide(id,approve,reason?.Trim(),actor.Id);
    }
}
