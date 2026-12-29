using System.Text.Json;
using Json.Schema;
using MarketingAgent.Core;

namespace MarketingAgent.Api.Peer;

internal sealed class CampaignWorkflow(
    ICatalogPort catalog, ICampaignPort campaigns, IMediaPort media,
    ILedgerReadPort ledger, IManualCampaignAdapter manual, TimeProvider clock)
{
    private static readonly JsonSchema Schema = LoadSchema();
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<object> Save(JsonElement raw, Guid? id, int? expectedRevision, CancellationToken ct)
    {
        var draft = Parse(raw);
        await CheckProduct(draft, ct);
        _ = await Agreement(draft, ct);
        var current = id is { } key ? await RequireCampaign(key, ct) : null;
        if (current is not null && (current.Version != expectedRevision || current.ProductId != draft.ProductId))
            throw new RequestProblem("Campaign revision or product has changed.", 409);

        var revision = new CampaignRevision(id ?? Guid.NewGuid(), draft.ProductId,
            current is null ? 1 : checked(current.Version + 1), raw.GetRawText());
        if (current is null)
            await campaigns.Insert(revision, ct);
        else if (!await campaigns.Replace(revision, current.Version, ct))
            throw new RequestProblem("Campaign changed during editing.", 409);
        return new { revision.Id, revision.Version, requiresReview = true };
    }

    public async Task<object> ReplaceCreatives(Guid id, int revision, JsonElement creatives, CancellationToken ct)
    {
        _ = ApprovalDigest.Compute(creatives);
        var row = await RequireCampaign(id, ct);
        using var existing = JsonDocument.Parse(row.DraftJson);
        var draft = existing.RootElement.EnumerateObject()
            .ToDictionary(field => field.Name, field => field.Value, StringComparer.Ordinal);
        draft["creatives"] = creatives;
        return await Save(JsonSerializer.SerializeToElement(draft), id, revision, ct);
    }

    public async Task<JsonElement> ReadCreatives(Guid id, CancellationToken ct)
    {
        var row = await RequireCampaign(id, ct);
        using var draft = JsonDocument.Parse(row.DraftJson);
        return draft.RootElement.GetProperty("creatives").Clone();
    }

    public async Task<object> Read(Guid id, CancellationToken ct)
    {
        var row = await RequireCampaign(id, ct);
        using var draft = JsonDocument.Parse(row.DraftJson);
        return new { row.Id, row.Version, draft = draft.RootElement.Clone() };
    }

    public async Task<object> Preview(Guid id, CancellationToken ct)
    {
        var row = await RequireCampaign(id, ct);
        using var json = JsonDocument.Parse(row.DraftJson);
        var draft = Parse(json.RootElement);
        var agreement = await Agreement(draft, ct);
        var financial = Calculate(draft, agreement);
        var breakEven = BreakEven(draft, agreement, financial);
        return new
        {
            row.Id, row.Version, digest = ApprovalDigest.Compute(json.RootElement),
            estimateStatus = financial is null ? "UNKNOWN" : "estimated",
            estimate = financial, breakEvenMerchandiseMinor = breakEven,
            commercialAgreement = agreement is null ? null : new
            {
                agreement.Id, agreement.Version, agreement.Currency, agreement.CommissionBps, basis = "merchandise"
            },
            existingLedgerEventCount = await ledger.CountProductEvents(draft.ProductId, ct),
            creatives = draft.Creatives.Select(c => new { c.Locale, direction = c.Locale == "ar" ? "rtl" : "ltr", c.Headline, c.Body, c.Cta })
        };
    }

    public async Task<CampaignApproval> Approve(Guid id, JsonElement raw, CancellationToken ct)
    {
        RequireKeys(raw, "revision", "digest", "actor", "exceptionReason");
        int revision = raw.GetProperty("revision").GetInt32();
        string digest = raw.GetProperty("digest").GetString() ?? "";
        string actor = raw.GetProperty("actor").GetString()?.Trim() ?? "";
        string? reason = raw.GetProperty("exceptionReason").GetString()?.Trim();
        if (actor.Length is < 1 or > 120 || reason?.Length > 500)
            throw new RequestProblem("Approval requires a bounded local actor and exception reason.");

        var row = await RequireCampaign(id, ct);
        using var json = JsonDocument.Parse(row.DraftJson);
        if (row.Version != revision || digest != ApprovalDigest.Compute(json.RootElement) ||
            await campaigns.FindApproval(id, revision, ct) is not null)
            throw new RequestProblem("Approval is stale, mismatched or already recorded.", 409);
        var draft = Parse(json.RootElement);
        await CheckProduct(draft, ct);
        var now = clock.GetUtcNow();
        if (draft.EndUtc <= now)
            throw new RequestProblem("Campaign schedule has expired.", 409);
        var estimate = Calculate(draft, await Agreement(draft, ct));
        if (estimate is null)
            throw new RequestProblem("Resolve UNKNOWN cost and revenue assumptions before approving.", 409);
        if (estimate.OverDeductionCap && string.IsNullOrWhiteSpace(reason))
            throw new RequestProblem("A deduction-cap exception requires explicit rationale.", 409);

        var approved = new CampaignApproval(Guid.NewGuid(), id, revision, row.DraftJson, digest, actor, now.UtcDateTime,
            estimate.OverDeductionCap ? reason : null);
        await campaigns.AppendApproval(approved, ct);
        return approved;
    }

    public async Task<byte[]> Export(Guid id, int revision, CancellationToken ct)
    {
        var row = await RequireCampaign(id, ct);
        var approval = await campaigns.FindApproval(id, revision, ct);
        if (revision != row.Version || approval is null || approval.SnapshotJson != row.DraftJson)
            throw new RequestProblem("Export requires approval of this exact current revision.", 409);
        using var json = JsonDocument.Parse(approval.SnapshotJson);
        if (ApprovalDigest.Compute(json.RootElement) != approval.Digest)
            throw new RequestProblem("Stored approval no longer matches the snapshot.", 409);
        var draft = Parse(json.RootElement);
        if (draft.EndUtc <= clock.GetUtcNow())
            throw new RequestProblem("Campaign schedule has expired.", 409);
        await CheckProduct(draft, ct);
        List<CampaignImage> images = [];
        long bytes = 0;
        foreach (string hash in draft.MediaHashes)
        {
            var image = await media.FindImage(draft.ProductId, hash, ct);
            if (image is null || (bytes += image.Content.Length) > 32L * 1024 * 1024)
                throw new RequestProblem("Approved media is missing or exceeds the export limit.", 409);
            images.Add(image);
        }
        byte[] package = manual.Package(approval, images);
        if ((await RequireCampaign(id, ct)).Version != revision)
            throw new RequestProblem("Campaign changed during export.", 409);
        return package;
    }

    public async Task<ApprovedAgreement> RegisterAgreement(JsonElement raw, CancellationToken ct)
    {
        RequireKeys(raw, "seller", "version", "currency", "commissionBps", "accepted", "basis");
        string seller = raw.GetProperty("seller").GetString()?.Trim() ?? "";
        string version = raw.GetProperty("version").GetString()?.Trim() ?? "";
        string currency = raw.GetProperty("currency").GetString() ?? "";
        int rate = raw.GetProperty("commissionBps").GetInt32();
        if (!raw.GetProperty("accepted").GetBoolean() || raw.GetProperty("basis").GetString() != "merchandise" ||
            seller.Length is < 1 or > 120 || version.Length is < 1 or > 100 || rate is < 0 or >= 10_000 ||
            currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
            throw new RequestProblem("Agreement requires explicit acceptance, version, currency and merchandise commission basis.");
        var agreement = new ApprovedAgreement(Guid.NewGuid(), seller, version, currency, rate);
        await campaigns.RegisterAgreement(agreement, ct);
        return agreement;
    }

    private async Task<CampaignRevision> RequireCampaign(Guid id, CancellationToken ct) =>
        await campaigns.FindCampaign(id, ct) ?? throw new RequestProblem("Campaign not found.", 404);

    private async Task CheckProduct(CampaignDraft draft, CancellationToken ct)
    {
        var product = await catalog.FindProduct(draft.ProductId, ct);
        if (product is null || product.Archived)
            throw new RequestProblem("Product is missing or archived.", 404);
        if (!draft.MediaHashes.All(hash => product.MediaHashes.Contains(hash, StringComparer.Ordinal)))
            throw new RequestProblem("Media must be a listing copy belonging to the selected product.");
    }

    private async Task<ApprovedAgreement?> Agreement(CampaignDraft draft, CancellationToken ct)
    {
        if (draft.AgreementId is not { } id)
            return null;
        var agreement = await campaigns.FindAgreement(id, ct);
        if (agreement is null || agreement.Currency != draft.Currency)
            throw new RequestProblem("Agreement must refer to an accepted version in the campaign currency.");
        return agreement;
    }

    private static CampaignDraft Parse(JsonElement input)
    {
        _ = ApprovalDigest.Compute(input);
        if (!Schema.Evaluate(input, new EvaluationOptions { RequireFormatValidation = true }).IsValid)
            throw new RequestProblem("Invalid campaign-draft v1. Use the versioned schema and ordinary safe integers.");
        var draft = input.Deserialize<CampaignDraft>(Wire)!;
        if (draft.StartUtc >= draft.EndUtc || draft.BidCapMinor > draft.BudgetMinor ||
            draft.Creatives.Select(c => c.Locale).Distinct(StringComparer.Ordinal).Count() != draft.Creatives.Count ||
            draft.Creatives.Any(c => string.IsNullOrWhiteSpace(c.Headline) || string.IsNullOrWhiteSpace(c.Body) || string.IsNullOrWhiteSpace(c.Cta)))
            throw new RequestProblem("Review the schedule, budget, bid cap and distinct nonblank localized creatives.");
        return draft;
    }

    private static Settlement? Calculate(CampaignDraft draft, ApprovedAgreement? agreement)
    {
        if (draft.Assumptions is not { MerchandiseMinor: long merchandise, ItemCostMinor: long cost,
            MarketplaceFeesMinor: long fees, FulfillmentMinor: long fulfillment, ProviderFeesMinor: long provider })
            return null;
        return Profitability.Reconcile(new Sale(draft.Currency, merchandise, 0, cost, fees, fulfillment,
            draft.BudgetMinor, provider), ToFinance(agreement), Refund.None);
    }

    private static long? BreakEven(CampaignDraft draft, ApprovedAgreement? agreement, Settlement? financial)
    {
        if (financial is null)
            return null;
        var assumptions = draft.Assumptions;
        var sale = new Sale(draft.Currency, 0, 0, assumptions.ItemCostMinor!.Value,
            assumptions.MarketplaceFeesMinor!.Value, assumptions.FulfillmentMinor!.Value,
            draft.BudgetMinor, assumptions.ProviderFeesMinor!.Value);
        return Profitability.EstimateBreakEven(sale, ToFinance(agreement));
    }

    private static CommercialAgreement? ToFinance(ApprovedAgreement? agreement) => agreement is null
        ? null : new(agreement.Version, agreement.Currency, agreement.CommissionBps, false);

    private static void RequireKeys(JsonElement raw, params string[] keys)
    {
        _ = ApprovalDigest.Compute(raw);
        if (raw.ValueKind != JsonValueKind.Object ||
            !raw.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys))
            throw new RequestProblem("Request fields do not match this operation.");
    }

    private static JsonSchema LoadSchema()
    {
        using var stream = typeof(CampaignWorkflow).Assembly.GetManifestResourceStream("CampaignDraftV1.json")!;
        using var reader = new StreamReader(stream);
        return JsonSchema.FromText(reader.ReadToEnd());
    }

    private sealed record CampaignDraft(Guid ProductId, string Currency, long BudgetMinor, long BidCapMinor,
        Guid? AgreementId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, Assumptions Assumptions,
        List<Creative> Creatives, List<string> MediaHashes);
    private sealed record Assumptions(long? MerchandiseMinor, long? ItemCostMinor,
        long? MarketplaceFeesMinor, long? FulfillmentMinor, long? ProviderFeesMinor);
    private sealed record Creative(string Locale, string Headline, string Body, string Cta);
}
