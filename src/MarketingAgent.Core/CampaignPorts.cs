namespace MarketingAgent.Core;

public sealed record ProductReference(Guid Id, string Name, bool Archived, IReadOnlyList<string> MediaHashes);
public sealed record CampaignReference(Guid Id, Guid ProductId, int Version, bool Approved);
public sealed record SaleReference(Guid SaleId, Guid ProductId, string? MarketSource,
    string? ExternalReference, DateOnly TransactionDate, string Currency, long MerchandiseMinor);
public sealed record CampaignRevision(Guid Id, Guid ProductId, int Version, string DraftJson);
public sealed record CampaignApproval(
    Guid Id, Guid CampaignId, int Revision, string SnapshotJson, string Digest,
    string Actor, DateTime ApprovedUtc, string? ExceptionReason);
public sealed record ApprovedAgreement(Guid Id, string Seller, string Version, string Currency, int CommissionBps);
public sealed record CampaignImage(string Hash, string Mime, byte[] Content);
public sealed record PerformanceV1(Guid CampaignId, long? Impressions, long? SpendMinor, string Provenance);

public interface ICatalogPort
{
    Task<ProductReference?> FindProduct(Guid id, CancellationToken ct);
}

public interface ICampaignPort
{
    Task<CampaignReference[]> ListCampaigns(CancellationToken ct);
    Task<CampaignRevision?> FindCampaign(Guid id, CancellationToken ct);
    Task<CampaignApproval?> FindApproval(Guid id, int revision, CancellationToken ct);
    Task<ApprovedAgreement?> FindAgreement(Guid id, CancellationToken ct);
    Task Insert(CampaignRevision draft, CancellationToken ct);
    Task<bool> Replace(CampaignRevision draft, int expectedRevision, CancellationToken ct);
    Task AppendApproval(CampaignApproval approval, CancellationToken ct);
    Task RegisterAgreement(ApprovedAgreement agreement, CancellationToken ct);
}

public interface ILedgerReadPort
{
    Task<SaleReference[]> ListSales(CancellationToken ct);
    Task<int> CountProductEvents(Guid productId, CancellationToken ct);
}

public interface IMediaPort
{
    Task<CampaignImage?> FindImage(Guid productId, string hash, CancellationToken ct);
}

public interface IPerformanceDataPort
{
    Task<PerformanceV1?> Read(Guid campaignId, CancellationToken ct);
}

public sealed record RecommendationV1(
    int SchemaVersion, Guid CampaignId, string PolicyVersion, string Provenance,
    string Code, string Explanation, long? ObservedSpendMinor);

public interface ICampaignRecommendationService
{
    Task<RecommendationV1?> Recommend(Guid campaignId, CancellationToken ct);
}

// Future provider-specific execution ports are intentionally unregistered.
public interface IMarketplaceListingAdapter
{
    string Channel { get; }
}

public interface IAdvertisingAdapter
{
    string Channel { get; }
}

public interface IManualCampaignAdapter
{
    byte[] Package(CampaignApproval approval, IReadOnlyList<CampaignImage> media);
}
