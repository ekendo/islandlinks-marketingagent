namespace MarketingAgent.Core;

public enum MarketplaceFeeBase
{
    Merchandise,
    MerchandiseAndShipping
}

public sealed record MarketplaceFeeSchedule(
    string Version, string Currency, MarketplaceFeeBase Base, int RateBps, long FixedMinor);

public sealed record CommercialAgreement(
    string Version, string Currency, int CommissionBps, bool AllocationAuthorized);

public sealed record Sale(
    string Currency, long MerchandiseMinor, long ShippingRevenueMinor, long ItemCostMinor,
    long MarketplaceFeesMinor, long FulfillmentMinor, long AdSpendMinor, long ProviderFeesMinor);

public sealed record Refund(
    long MerchandiseMinor, long ShippingRevenueMinor, long ItemCostRecoveredMinor,
    long MarketplaceFeesRecoveredMinor, long FulfillmentRecoveredMinor,
    long AdSpendRecoveredMinor, long ProviderFeesRecoveredMinor)
{
    public static Refund None { get; } = new(0, 0, 0, 0, 0, 0, 0);
}

public sealed record ProfitAllocation(
    long IdeaMinor, long ProductLaborMinor, long MarketingLaborMinor, long SaleAttributionMinor);

public sealed record Settlement(
    long NetProfitMinor, long CommissionMinor, long DeductionsMinor, long DeductionHeadroomMinor,
    bool OverDeductionCap, ProfitAllocation? Allocation);

public static class Profitability
{
    public const long MaximumWireMinor = 9_007_199_254_740_991;
    public const int ProposedCommissionBps = 1_000;
    public const int DeductionCapBps = 2_500;

    public static long EstimateMarketplaceFee(
        MarketplaceFeeSchedule schedule, string currency, long merchandise, long shippingRevenue)
    {
        RequireVersionAndCurrency(schedule.Version, schedule.Currency, currency);
        RequireAmounts(merchandise, shippingRevenue, schedule.FixedMinor);
        long basis = schedule.Base switch
        {
            MarketplaceFeeBase.Merchandise => merchandise,
            MarketplaceFeeBase.MerchandiseAndShipping => merchandise + shippingRevenue,
            _ => throw new ArgumentOutOfRangeException(nameof(schedule))
        };
        return CheckWireRange(Rate(basis, schedule.RateBps) + schedule.FixedMinor);
    }

    // Refund represents cumulative reconciled amounts. Costs are recovered only when explicitly credited.
    public static Settlement Reconcile(Sale sale, CommercialAgreement? agreement, Refund refund)
    {
        RequireCurrency(sale.Currency);
        if (agreement is not null)
            RequireVersionAndCurrency(agreement.Version, agreement.Currency, sale.Currency);

        long merchandise = Retained(sale.MerchandiseMinor, refund.MerchandiseMinor);
        long shipping = Retained(sale.ShippingRevenueMinor, refund.ShippingRevenueMinor);
        long cost = Retained(sale.ItemCostMinor, refund.ItemCostRecoveredMinor);
        long fees = Retained(sale.MarketplaceFeesMinor, refund.MarketplaceFeesRecoveredMinor);
        long fulfillment = Retained(sale.FulfillmentMinor, refund.FulfillmentRecoveredMinor);
        long ads = Retained(sale.AdSpendMinor, refund.AdSpendRecoveredMinor);
        long provider = Retained(sale.ProviderFeesMinor, refund.ProviderFeesRecoveredMinor);
        long commission = agreement is null ? 0 : Rate(merchandise, agreement.CommissionBps);
        long deductions = CheckWireRange(fees + ads + commission);
        long profit = CheckWireRange(merchandise + shipping - cost - fulfillment - provider - deductions);

        // Compare before rounding. Headroom is floored to whole minor units.
        decimal cap = merchandise * (decimal)DeductionCapBps / 10_000;
        long headroom = (long)decimal.Floor(cap) - deductions;
        return new(profit, commission, deductions, headroom, deductions > cap,
            agreement?.AllocationAuthorized == true && profit > 0 ? Split(profit) : null);
    }

    public static long? EstimateBreakEven(Sale fixedExpenses, CommercialAgreement? agreement)
    {
        RequireCurrency(fixedExpenses.Currency);
        RequireAmounts(fixedExpenses.ItemCostMinor, fixedExpenses.MarketplaceFeesMinor,
            fixedExpenses.FulfillmentMinor, fixedExpenses.AdSpendMinor, fixedExpenses.ProviderFeesMinor);
        if (agreement is not null)
            RequireVersionAndCurrency(agreement.Version, agreement.Currency, fixedExpenses.Currency);
        decimal cost = (decimal)fixedExpenses.ItemCostMinor + fixedExpenses.MarketplaceFeesMinor +
            fixedExpenses.FulfillmentMinor + fixedExpenses.AdSpendMinor + fixedExpenses.ProviderFeesMinor;
        int rate = agreement?.CommissionBps ?? 0;
        long low = 0, high = MaximumWireMinor;
        if (high - Rate(high, rate) < cost)
            return null;
        while (low < high)
        {
            long middle = low + ((high - low) / 2);
            if (middle - Rate(middle, rate) >= cost)
                high = middle;
            else
                low = middle + 1;
        }
        return low;
    }

    private static ProfitAllocation Split(long profit)
    {
        long share = Math.DivRem(profit, 4, out long remainder);
        // Fixed priority makes repeated settlement and cumulative reversals deterministic.
        return new(share + (remainder > 0 ? 1 : 0), share + (remainder > 1 ? 1 : 0),
            share + (remainder > 2 ? 1 : 0), share);
    }

    private static long Rate(long amount, int basisPoints)
    {
        if (basisPoints is < 0 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(basisPoints));
        return (long)decimal.Round(amount * (decimal)basisPoints / 10_000, 0, MidpointRounding.AwayFromZero);
    }

    private static long Retained(long original, long recovered)
    {
        RequireAmounts(original, recovered);
        if (recovered > original)
            throw new ArgumentOutOfRangeException(nameof(recovered), "Recovery exceeds the original amount.");
        return original - recovered;
    }

    private static void RequireAmounts(params long[] amounts)
    {
        if (amounts.Any(amount => amount is < 0 or > MaximumWireMinor))
            throw new ArgumentOutOfRangeException(nameof(amounts), "Money must use nonnegative safe integer minor units.");
    }

    private static long CheckWireRange(long amount) =>
        amount is < -MaximumWireMinor or > MaximumWireMinor
            ? throw new ArgumentOutOfRangeException(nameof(amount), "Result exceeds safe integer wire range.")
            : amount;

    private static void RequireCurrency(string currency)
    {
        if (currency is null || currency.Length != 3 || currency.Any(letter => letter is < 'A' or > 'Z'))
            throw new ArgumentException("Use an uppercase currency code.", nameof(currency));
    }

    private static void RequireVersionAndCurrency(string version, string configured, string requested)
    {
        RequireCurrency(requested);
        if (string.IsNullOrWhiteSpace(version) || configured != requested)
            throw new ArgumentException("A versioned configuration must match the settlement currency.");
    }
}
