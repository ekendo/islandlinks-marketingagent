using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MarketingAgent.Core;
using MarketingAgent.Api.Infrastructure;

namespace MarketingAgent.Api.Vendor;

public sealed record LedgerCommand(
    Guid EventId, Guid SaleId, Guid ProductId, string Kind,
    Sale? Sale = null, CommercialAgreement? Agreement = null, bool AgreementAccepted = false,
    Refund? Recovery = null, long? ExpenseMinor = null, string? ExpenseType = null, bool CostBasisUnknown = false, string? MarketSource = null,
    string? ExternalReference = null, DateOnly? TransactionDate = null);

internal sealed record LedgerState(Sale Sale, CommercialAgreement? Agreement, Refund Recovery,
    bool CostBasisUnknown, bool Cancelled, Settlement? Settlement);

internal static class RecordLedger
{
    private static readonly JsonSerializerOptions LegacyWire = new()
    {
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver
        {
            Modifiers = { type =>
            {
                if (type.Type != typeof(LedgerCommand)) return;
                for (int index = type.Properties.Count - 1; index >= 0; index--)
                    if (type.Properties[index].Name is nameof(LedgerCommand.MarketSource) or
                        nameof(LedgerCommand.ExternalReference) or nameof(LedgerCommand.TransactionDate))
                        type.Properties.RemoveAt(index);
            } }
        }
    };

    public static async Task<LedgerEntry> Apply(Store store, LedgerCommand command, CancellationToken ct)
    {
        if (command.EventId == Guid.Empty || command.SaleId == Guid.Empty || command.ProductId == Guid.Empty)
            throw new RequestProblem("Event, sale and product identifiers are required.");
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(command, command.MarketSource is null && command.ExternalReference is null && command.TransactionDate is null
            ? LegacyWire : null));
        string hash = ApprovalDigest.Compute(json.RootElement);
        await using var tx = await store.Database.BeginTransactionAsync(ct);
        var retry = await store.Ledger.SingleOrDefaultAsync(e => e.EventId == command.EventId, ct);
        if (retry is not null)
            return retry.RequestHash == hash ? retry : throw new RequestProblem("Event ID already used with a different payload.", 409);

        bool identified = command.MarketSource is not null || command.ExternalReference is not null || command.TransactionDate is not null;
        string? source = command.MarketSource?.Trim().ToLowerInvariant();
        string? reference = command.ExternalReference?.Trim();
        if (identified && (command.Kind != "sale" || source is not { Length: > 0 and <= 64 } ||
            source.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')) ||
            reference is not { Length: > 0 and <= 160 } || reference.Any(char.IsControl) ||
            command.TransactionDate is null || command.TransactionDate == DateOnly.MinValue))
            throw new RequestProblem("A sale identity requires a source code, reference and transaction date.");

        var previous = await store.Ledger.Where(e => e.SaleId == command.SaleId)
            .OrderByDescending(e => e.Id).FirstOrDefaultAsync(ct);
        var old = previous is null ? null : JsonSerializer.Deserialize<LedgerState>(previous.StateJson)!;
        if (previous is not null && previous.ProductId != command.ProductId)
            throw new RequestProblem("Sale identifier belongs to another product.", 409);
        LedgerState next;
        if (old is null)
        {
            if (command.Kind != "sale" || command.Sale is null ||
                (command.Agreement is not null && !command.AgreementAccepted) ||
                command.Recovery is not null || command.ExpenseMinor is not null ||
                (command.CostBasisUnknown && command.Sale.ItemCostMinor != 0))
                throw new RequestProblem("Record a sale with explicit cost basis and authorization for any agreement first.");
            if (!await store.Products.AnyAsync(x => x.Id == command.ProductId && !x.Archived, ct))
                throw new RequestProblem("Product not found or archived.", 404);
            next = Settle(command.Sale, command.Agreement, Refund.None, command.CostBasisUnknown, false);
        }
        else
        {
            if (command.Sale is not null || command.Agreement is not null ||
                (old.Cancelled && command.Kind == "cancel"))
                throw new RequestProblem("Sale already recorded or cancelled.", 409);
            next = command.Kind switch
            {
                "refund" when command.Recovery is { } refund && !old.Cancelled && command.ExpenseMinor is null =>
                    Settle(old.Sale, old.Agreement, Add(old.Recovery, refund), old.CostBasisUnknown, false),
                "cancel" when command.Recovery is { MerchandiseMinor: 0, ShippingRevenueMinor: 0 } credit && !old.Cancelled && command.ExpenseMinor is null =>
                    Settle(old.Sale, old.Agreement, Add(old.Recovery, credit) with
                    {
                        MerchandiseMinor = old.Sale.MerchandiseMinor, ShippingRevenueMinor = old.Sale.ShippingRevenueMinor
                    }, old.CostBasisUnknown, true),
                "expense" when command.ExpenseMinor is > 0 && command.Recovery is null =>
                    Settle(Expense(old.Sale, command.ExpenseType, command.ExpenseMinor.Value), old.Agreement,
                        old.Recovery, old.CostBasisUnknown, old.Cancelled),
                _ => throw new RequestProblem("Invalid ledger command for this sale.")
            };
        }

        var before = old?.Settlement;
        var after = next.Settlement;
        var entry = new LedgerEntry
        {
            EventId = command.EventId, SaleId = command.SaleId, ProductId = command.ProductId,
            Kind = command.Kind, RequestHash = hash, StateJson = JsonSerializer.Serialize(next),
            MarketSource = source, ExternalReference = reference, NormalizedReference = reference?.ToUpperInvariant(),
            TransactionDate = command.TransactionDate,
            RecordedUtc = DateTime.UtcNow,
            NetDeltaMinor = after is null ? null : after.NetProfitMinor - (before?.NetProfitMinor ?? 0),
            CommissionDeltaMinor = after is null ? null : after.CommissionMinor - (before?.CommissionMinor ?? 0),
            AllocationDeltaJson = AllocationDelta(before?.Allocation, after?.Allocation)
        };
        store.Ledger.Add(entry);
        await store.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return entry;
    }

    private static LedgerState Settle(Sale sale, CommercialAgreement? agreement, Refund refund, bool unknown, bool cancelled)
    {
        var result = Profitability.Reconcile(sale, agreement, refund);
        return new(sale, agreement, refund, unknown, cancelled, unknown ? null : result);
    }

    private static Sale Expense(Sale sale, string? type, long amount) => type switch
    {
        "marketplace" => sale with { MarketplaceFeesMinor = Increase(sale.MarketplaceFeesMinor, amount) },
        "fulfillment" => sale with { FulfillmentMinor = Increase(sale.FulfillmentMinor, amount) },
        "advertising" => sale with { AdSpendMinor = Increase(sale.AdSpendMinor, amount) },
        "provider" => sale with { ProviderFeesMinor = Increase(sale.ProviderFeesMinor, amount) },
        _ => throw new RequestProblem("Unknown expense type.")
    };

    private static Refund Add(Refund a, Refund b) => new(
        Increase(a.MerchandiseMinor, b.MerchandiseMinor), Increase(a.ShippingRevenueMinor, b.ShippingRevenueMinor),
        Increase(a.ItemCostRecoveredMinor, b.ItemCostRecoveredMinor), Increase(a.MarketplaceFeesRecoveredMinor, b.MarketplaceFeesRecoveredMinor),
        Increase(a.FulfillmentRecoveredMinor, b.FulfillmentRecoveredMinor), Increase(a.AdSpendRecoveredMinor, b.AdSpendRecoveredMinor),
        Increase(a.ProviderFeesRecoveredMinor, b.ProviderFeesRecoveredMinor));

    private static long Increase(long previous, long amount)
    {
        if (amount < 0 || amount > Profitability.MaximumWireMinor - previous)
            throw new RequestProblem("Invalid minor-unit adjustment.");
        return previous + amount;
    }

    private static string? AllocationDelta(ProfitAllocation? before, ProfitAllocation? after)
    {
        if (before is null && after is null)
            return null;
        return JsonSerializer.Serialize(new ProfitAllocation(
            (after?.IdeaMinor ?? 0) - (before?.IdeaMinor ?? 0),
            (after?.ProductLaborMinor ?? 0) - (before?.ProductLaborMinor ?? 0),
            (after?.MarketingLaborMinor ?? 0) - (before?.MarketingLaborMinor ?? 0),
            (after?.SaleAttributionMinor ?? 0) - (before?.SaleAttributionMinor ?? 0)));
    }
}
