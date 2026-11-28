namespace AllianceCapital.Domain.Contracts;

public enum ContractKind { Historical, Credit, Installment }

public static class ContractRules
{
    public static string ShortReference(long id) => "CTR-" + id.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    public static long RequiredForDelivery(ContractKind kind, long price, long initialAmount) => kind switch
    {
        ContractKind.Credit => initialAmount,
        ContractKind.Installment => price,
        _ => 0
    };

    public static DateOnly DueDate(DateOnly deliveryDate, int negotiatedMonths)
    {
        if (negotiatedMonths <= 0) throw new ArgumentOutOfRangeException(nameof(negotiatedMonths));
        return deliveryDate.AddMonths(negotiatedMonths);
    }

    /// <summary>Authorization and physical-return verification are checked by the caller.</summary>
    public static bool CanCancel(bool alreadyCancelled, bool hasAnyRecordedPayment,
        bool delivered, bool physicalReturnVerified, bool administratorAuthorized) =>
        !alreadyCancelled && !hasAnyRecordedPayment && administratorAuthorized &&
        (!delivered || physicalReturnVerified);
}
