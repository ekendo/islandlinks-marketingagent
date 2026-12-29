using MarketingAgent.Core;
using System.Text.Json;

var sale = new Sale("USD", 2500, 0, 800, 300, 400, 200, 0);
var agreement = new CommercialAgreement("synthetic-v1", "USD", 1000, true);

var baseline = Profitability.Reconcile(sale, agreement, Refund.None);
Equal(550L, baseline.NetProfitMinor);
Equal(250L, baseline.CommissionMinor);
Equal(750L, baseline.DeductionsMinor);
Equal(-125L, baseline.DeductionHeadroomMinor);
Equal(true, baseline.OverDeductionCap);
Equal(new ProfitAllocation(138, 138, 137, 137), baseline.Allocation);

var withProvider = Profitability.Reconcile(sale with { ProviderFeesMinor = 50 }, agreement, Refund.None);
Equal(500L, withProvider.NetProfitMinor);
Equal(new ProfitAllocation(125, 125, 125, 125), withProvider.Allocation);

var withoutAgreement = Profitability.Reconcile(sale, null, Refund.None);
Equal(800L, withoutAgreement.NetProfitMinor);
Equal(0L, withoutAgreement.CommissionMinor);
Equal<ProfitAllocation?>(null, withoutAgreement.Allocation);

var partial = Profitability.Reconcile(sale, agreement, Refund.None with
{
    MerchandiseMinor = 500,
    MarketplaceFeesRecoveredMinor = 60
});
Equal(160L, partial.NetProfitMinor);
Equal(200L, partial.CommissionMinor);
Equal(new ProfitAllocation(40, 40, 40, 40), partial.Allocation);

var full = Profitability.Reconcile(sale with { ProviderFeesMinor = 50 }, agreement, Refund.None with
{
    MerchandiseMinor = 2500,
    ItemCostRecoveredMinor = 800
});
Equal(-950L, full.NetProfitMinor);
Equal(0L, full.CommissionMinor);
Equal<ProfitAllocation?>(null, full.Allocation);

var schedule = new MarketplaceFeeSchedule("synthetic-v1", "USD", MarketplaceFeeBase.MerchandiseAndShipping, 1250, 30);
Equal(155L, Profitability.EstimateMarketplaceFee(schedule, "USD", 900, 100));
Equal(143L, Profitability.EstimateMarketplaceFee(schedule with { Base = MarketplaceFeeBase.Merchandise }, "USD", 900, 100));
Equal(1L, Profitability.Reconcile(sale with { MerchandiseMinor = 5 }, agreement, Refund.None).CommissionMinor);
Reject<ArgumentOutOfRangeException>(() => Profitability.Reconcile(sale, agreement, Refund.None with { MerchandiseMinor = 2501 }));
Reject<ArgumentException>(() => Profitability.Reconcile(sale, agreement with { Currency = "EUR" }, Refund.None));
Reject<ArgumentOutOfRangeException>(() => Profitability.Reconcile(sale with { AdSpendMinor = -1 }, agreement, Refund.None));
Reject<ArgumentOutOfRangeException>(() => Profitability.Reconcile(sale with { MerchandiseMinor = Profitability.MaximumWireMinor + 1 }, agreement, Refund.None));
Console.WriteLine("Finance assertions passed.");

using var fixture = JsonDocument.Parse(File.ReadAllText("tests/fixtures/approval.json"));
string expectedHash = File.ReadAllText("tests/fixtures/approval.sha256").Trim();
Equal(expectedHash, ApprovalDigest.Compute(fixture.RootElement));
using var negativeZero = JsonDocument.Parse("-0");
using var zero = JsonDocument.Parse("0");
Equal(ApprovalDigest.Compute(zero.RootElement), ApprovalDigest.Compute(negativeZero.RootElement));
using var unsafeInteger = JsonDocument.Parse("9007199254740992");
using var fraction = JsonDocument.Parse("0.5");
using var duplicate = JsonDocument.Parse("""{"actor":"one","actor":"two"}""");
Reject<ArgumentException>(() => ApprovalDigest.Compute(unsafeInteger.RootElement));
Reject<ArgumentException>(() => ApprovalDigest.Compute(fraction.RootElement));
Reject<ArgumentException>(() => ApprovalDigest.Compute(duplicate.RootElement));
Console.WriteLine("C# approval assertions passed and match the TypeScript fixture.");

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected {expected}, got {actual}");
}

static void Reject<T>(Action action) where T : Exception
{
    try
    {
        action();
    }
    catch (T)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(T).Name}");
}
