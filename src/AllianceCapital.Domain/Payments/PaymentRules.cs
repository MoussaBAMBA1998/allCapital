namespace AllianceCapital.Domain.Payments;

/// <summary>All amounts are whole FCFA. Payment totals include valid payments only.</summary>
public static class PaymentRules
{
    public static long RemainingBalance(long agreedPrice, long validPaymentTotal)
    {
        if (agreedPrice <= 0) throw new ArgumentOutOfRangeException(nameof(agreedPrice));
        if (validPaymentTotal < 0 || validPaymentTotal > agreedPrice)
            throw new ArgumentOutOfRangeException(nameof(validPaymentTotal));
        return checked(agreedPrice - validPaymentTotal);
    }

    public static void ValidateNewPayment(long agreedPrice, long validPaymentTotal, long amount)
    {
        var remaining = RemainingBalance(agreedPrice, validPaymentTotal);
        if (amount <= 0 || amount > remaining)
            throw new ArgumentOutOfRangeException(nameof(amount), "Le montant doit être positif et ne peut pas dépasser le reste à payer.");
    }
}
