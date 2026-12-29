using MarketingAgent.Core;
using Microsoft.EntityFrameworkCore;

namespace MarketingAgent.Api.Infrastructure;

internal sealed class EfCampaignPorts(Store store) :
    ICatalogPort, ICampaignPort, ILedgerReadPort, IMediaPort, IPerformanceDataPort
{
    public async Task<ProductReference?> FindProduct(Guid id, CancellationToken ct)
    {
        var product = await store.Products.AsNoTracking().Include(x => x.Media)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        return product is null ? null : new(product.Id, product.Name, product.Archived,
            product.Media.Select(x => x.BlobHash).ToArray());
    }

    public Task<CampaignReference[]> ListCampaigns(CancellationToken ct) => store.Set<Campaign>()
        .AsNoTracking().Where(c => c.Revision > 0).OrderBy(c => c.Id)
        .Select(c => new CampaignReference(c.Id, c.ProductId, c.Revision,
            store.Set<ApprovalSnapshot>().Any(a => a.CampaignId == c.Id && a.Revision == c.Revision)))
        .ToArrayAsync(ct);

    private sealed record StoredSale(Sale Sale);

    public async Task<SaleReference[]> ListSales(CancellationToken ct)
    {
        var rows = await store.Ledger.AsNoTracking().Where(e => e.Kind == "sale").OrderByDescending(e => e.Id)
            .Select(e => new { e.SaleId, e.ProductId, e.MarketSource, e.ExternalReference, e.TransactionDate,
                e.RecordedUtc, e.StateJson }).ToArrayAsync(ct);
        return rows.Select(row =>
        {
            var state = System.Text.Json.JsonSerializer.Deserialize<StoredSale>(row.StateJson)!;
            return new SaleReference(row.SaleId, row.ProductId, row.MarketSource, row.ExternalReference,
                row.TransactionDate ?? DateOnly.FromDateTime(row.RecordedUtc), state.Sale.Currency, state.Sale.MerchandiseMinor);
        }).ToArray();
    }

    public Task<CampaignRevision?> FindCampaign(Guid id, CancellationToken ct) =>
        store.Set<Campaign>().AsNoTracking().Where(c => c.Id == id)
            .Select(c => new CampaignRevision(c.Id, c.ProductId, c.Revision, c.DraftJson)).SingleOrDefaultAsync(ct);

    public Task<CampaignApproval?> FindApproval(Guid id, int revision, CancellationToken ct) =>
        store.Set<ApprovalSnapshot>().AsNoTracking().Where(a => a.CampaignId == id && a.Revision == revision)
            .Select(a => new CampaignApproval(a.Id, a.CampaignId, a.Revision, a.SnapshotJson,
                a.Digest, a.Actor, a.ApprovedUtc, a.ExceptionReason)).SingleOrDefaultAsync(ct);

    public Task<ApprovedAgreement?> FindAgreement(Guid id, CancellationToken ct) =>
        store.Set<SellerAgreement>().AsNoTracking().Where(a => a.Id == id)
            .Select(a => new ApprovedAgreement(a.Id, a.Seller, a.Version, a.Currency, a.CommissionBps))
            .SingleOrDefaultAsync(ct);

    public async Task Insert(CampaignRevision draft, CancellationToken ct)
    {
        store.Add(new Campaign { Id = draft.Id, ProductId = draft.ProductId, Revision = draft.Version, DraftJson = draft.DraftJson });
        await store.SaveChangesAsync(ct);
    }

    public async Task<bool> Replace(CampaignRevision draft, int expectedRevision, CancellationToken ct) =>
        await store.Set<Campaign>().Where(c => c.Id == draft.Id && c.Revision == expectedRevision)
            .ExecuteUpdateAsync(update => update.SetProperty(c => c.Revision, draft.Version)
                .SetProperty(c => c.DraftJson, draft.DraftJson), ct) == 1;

    public async Task AppendApproval(CampaignApproval approval, CancellationToken ct)
    {
        await using var tx = await store.Database.BeginTransactionAsync(ct);
        if (!await store.Set<Campaign>().AnyAsync(c => c.Id == approval.CampaignId && c.Revision == approval.Revision, ct))
            throw new RequestProblem("Campaign changed during review.", 409);

        store.Add(new ApprovalSnapshot
        {
            Id = approval.Id, CampaignId = approval.CampaignId, Revision = approval.Revision, SnapshotJson = approval.SnapshotJson,
            Digest = approval.Digest, Actor = approval.Actor, ApprovedUtc = approval.ApprovedUtc, ExceptionReason = approval.ExceptionReason
        });
        await store.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task RegisterAgreement(ApprovedAgreement agreement, CancellationToken ct)
    {
        store.Add(new SellerAgreement
        {
            Id = agreement.Id, Seller = agreement.Seller, Version = agreement.Version,
            Currency = agreement.Currency, CommissionBps = agreement.CommissionBps
        });
        await store.SaveChangesAsync(ct);
    }

    public async Task<CampaignImage?> FindImage(Guid productId, string hash, CancellationToken ct)
    {
        var blob = await store.Blobs.AsNoTracking().Where(b => b.Hash == hash &&
            store.Set<ProductMedia>().Any(m => m.ProductId == productId && m.BlobHash == hash)).SingleOrDefaultAsync(ct);
        return blob is null ? null : new(blob.Hash, blob.Mime, blob.Content);
    }

    public Task<PerformanceV1?> Read(Guid campaignId, CancellationToken ct) => store.Set<Campaign>()
        .AsNoTracking().Where(c => c.Id == campaignId)
        .Select(c => new PerformanceV1(c.Id, c.Impressions, c.ObservedSpendMinor, "local-campaign-observations"))
        .SingleOrDefaultAsync(ct);

    public Task<int> CountProductEvents(Guid productId, CancellationToken ct) =>
        store.Ledger.AsNoTracking().CountAsync(e => e.ProductId == productId, ct);
}
