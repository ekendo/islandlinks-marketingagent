using Microsoft.EntityFrameworkCore;

namespace MarketingAgent.Api.Infrastructure;

public sealed class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? SourceInstance { get; set; }
    public Guid? SourceItem { get; set; }
    public string? SourceRevision { get; set; }
    public string? ProjectionDigest { get; set; }
    public string Kind { get; set; } = "physical";
    public string Name { get; set; } = "";
    public string? Sku { get; set; }
    public string? DownloadUrl { get; set; }
    public string? DigitalFormat { get; set; }
    public long? CostMinor { get; set; }
    public long? AskingMinor { get; set; }
    public string? Currency { get; set; }
    public bool Archived { get; set; }
    public List<CreativeCopy> Copy { get; set; } = [];
    public List<ProductMedia> Media { get; set; } = [];
}

public sealed class CreativeCopy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public string Locale { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class MediaBlob
{
    public string Hash { get; set; } = "";
    public string Mime { get; set; } = "";
    public byte[] Content { get; set; } = [];
}

public sealed class ProductMedia
{
    public Guid ProductId { get; set; }
    public int Position { get; set; }
    public string BlobHash { get; set; } = "";
}

public sealed class Campaign
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public string DraftJson { get; set; } = "{}";
    public int Revision { get; set; }
    public long? Impressions { get; set; }
    public long? ObservedSpendMinor { get; set; }
}

public sealed class ApprovalSnapshot
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public int Revision { get; set; }
    public string? ExceptionReason { get; set; }
    public string SnapshotJson { get; set; } = "";
    public string Digest { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTime ApprovedUtc { get; set; }
}

public sealed class SellerAgreement
{
    public Guid Id { get; set; }
    public string Seller { get; set; } = "";
    public string Version { get; set; } = "";
    public string Currency { get; set; } = "";
    public int CommissionBps { get; set; }
}

public sealed class LedgerEntry
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    public Guid SaleId { get; set; }
    public Guid ProductId { get; set; }
    public string Kind { get; set; } = "";
    public string? MarketSource { get; set; }
    public string? ExternalReference { get; set; }
    public string? NormalizedReference { get; set; }
    public DateOnly? TransactionDate { get; set; }
    public string RequestHash { get; set; } = "";
    public string StateJson { get; set; } = "";
    public long? NetDeltaMinor { get; set; }
    public long? CommissionDeltaMinor { get; set; }
    public string? AllocationDeltaJson { get; set; }
    public DateTime RecordedUtc { get; set; }
}

public sealed class Store(DbContextOptions<Store> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<MediaBlob> Blobs => Set<MediaBlob>();
    public DbSet<LedgerEntry> Ledger => Set<LedgerEntry>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Product>().HasIndex(x => new { x.SourceInstance, x.SourceItem }).IsUnique();
        model.Entity<Product>().HasMany(x => x.Copy).WithOne().HasForeignKey(x => x.ProductId);
        model.Entity<Product>().HasMany(x => x.Media).WithOne().HasForeignKey(x => x.ProductId);
        model.Entity<CreativeCopy>().HasIndex(x => new { x.ProductId, x.Locale, x.Channel }).IsUnique();
        model.Entity<MediaBlob>().HasKey(x => x.Hash);
        model.Entity<ProductMedia>().HasKey(x => new { x.ProductId, x.Position });
        model.Entity<ProductMedia>().HasOne<MediaBlob>().WithMany().HasForeignKey(x => x.BlobHash).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Campaign>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ApprovalSnapshot>().HasOne<Campaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ApprovalSnapshot>().HasIndex(x => new { x.CampaignId, x.Revision })
            .IsUnique().HasFilter("\"Revision\" > 0");
        model.Entity<SellerAgreement>().HasIndex(x => new { x.Seller, x.Version }).IsUnique();
        model.Entity<LedgerEntry>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<LedgerEntry>().HasIndex(x => x.EventId).IsUnique();
        model.Entity<LedgerEntry>().HasIndex(x => new { x.SaleId, x.Id });
        model.Entity<LedgerEntry>().HasIndex(x => new { x.MarketSource, x.NormalizedReference }).IsUnique();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CheckImmutableEntries();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        CheckImmutableEntries();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void CheckImmutableEntries()
    {
        if (ChangeTracker.Entries().Any(e => e.Entity is LedgerEntry or ApprovalSnapshot or SellerAgreement &&
            e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Ledger events and approval snapshots are immutable.");
    }
}
