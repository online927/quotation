using Microsoft.EntityFrameworkCore;
using Quotation.Data.Entities;

namespace Quotation.Data;

public class QuotationDbContext(DbContextOptions<QuotationDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockGroup> StockGroups => Set<StockGroup>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<QuotationHeader> Quotations => Set<QuotationHeader>();
    public DbSet<QuotationLine> QuotationLines => Set<QuotationLine>();
    public DbSet<NumberSeries> NumberSeries => Set<NumberSeries>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<ApiSession> ApiSessions => Set<ApiSession>();
    public DbSet<SettingEntry> Settings => Set<SettingEntry>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<AiRequest> AiRequests => Set<AiRequest>();
    public DbSet<FormaterMatch> FormaterMatches => Set<FormaterMatch>();
    public DbSet<ProductDatasheet> Datasheets => Set<ProductDatasheet>();
    public DbSet<QuotationNote> QuotationNotes => Set<QuotationNote>();
    public DbSet<FollowUpEntry> FollowUps => Set<FollowUpEntry>();
    public DbSet<ProductPicture> ProductPictures => Set<ProductPicture>();
    public DbSet<DictionaryWord> DictionaryWords => Set<DictionaryWord>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Product>(e =>
        {
            e.HasIndex(x => x.TallyGuid).IsUnique();
            e.HasIndex(x => x.Name);
            e.Property(x => x.Name).UseCollation("NOCASE");
        });

        b.Entity<StockGroup>(e =>
        {
            e.HasIndex(x => x.TallyGuid).IsUnique();
            e.HasIndex(x => x.Name);
            e.Property(x => x.Name).UseCollation("NOCASE");
        });

        b.Entity<Unit>(e =>
        {
            e.HasIndex(x => x.TallyGuid).IsUnique();
            e.Property(x => x.Name).UseCollation("NOCASE");
        });

        b.Entity<Customer>(e =>
        {
            e.HasIndex(x => x.TallyGuid).IsUnique();
            e.HasIndex(x => x.Name);
            e.HasIndex(x => x.Gstin);
            e.Property(x => x.Name).UseCollation("NOCASE");
        });

        b.Entity<QuotationHeader>(e =>
        {
            e.HasIndex(x => x.ClientKey); // Round 38 (Q10): a create sent again finds the quotation already made
            e.ToTable("Quotations");
            e.HasKey(x => x.Id);
            // Final safety net against duplicate numbers (NULLs are allowed for un-numbered AI drafts).
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => new { x.DocType, x.FinancialYearStart, x.Sequence }).IsUnique();
            e.HasIndex(x => x.Date);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.CustomerId);
            e.OwnsOne(x => x.Buyer, o => o.WithOwner());
            e.OwnsOne(x => x.Consignee, o => o.WithOwner());
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.QuotationId).OnDelete(DeleteBehavior.Cascade);
            // Deleted quotations are invisible everywhere except the admin's Deleted list (IgnoreQueryFilters).
            e.HasQueryFilter(x => x.DeletedUtc == null);
            e.HasIndex(x => x.DeletedUtc);
        });

        b.Entity<QuotationNote>(e => e.HasIndex(x => x.QuotationId)); // Round 39 (Z8)
        b.Entity<FollowUpEntry>(e => e.HasIndex(x => x.QuotationId)); // Round 44 (FU-1)
        b.Entity<ProductPicture>(e => e.HasIndex(x => x.ProductId).IsUnique()); // Round 44 (PI-1)
        b.Entity<DictionaryWord>(e => // Round 48 (SD-2): one row per word, whatever its capitals
        {
            e.Property(x => x.Word).UseCollation("NOCASE");
            e.HasIndex(x => x.Word).IsUnique();
        });

        b.Entity<QuotationLine>(e =>
        {
            e.HasIndex(x => new { x.QuotationId, x.LineNo });
            e.HasIndex(x => x.ProductId);
        });

        b.Entity<NumberSeries>(e =>
        {
            e.HasIndex(x => new { x.SeriesKey, x.FinancialYearStart }).IsUnique();
        });

        b.Entity<EmailMessage>(e =>
        {
            // Guarantees an e-mail is never ingested twice, even across restarts.
            e.HasIndex(x => x.GmailMessageId).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.ThreadId);
        });

        b.Entity<AppUser>(e =>
        {
            e.ToTable("Users");
            e.Property(x => x.Username).UseCollation("NOCASE");
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Theme).HasMaxLength(10).HasDefaultValue("Light");
            e.Property(x => x.PdfLayout).HasMaxLength(10);
            e.Property(x => x.PdfFileOrder).HasMaxLength(20);
            e.Property(x => x.SealPinHash).HasMaxLength(200);
        });

        b.Entity<ApiSession>(e =>
        {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<SettingEntry>(e =>
        {
            e.HasKey(x => x.Key);
        });

        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("AuditLog");
            e.HasIndex(x => x.AtUtc);
            e.HasIndex(x => new { x.EntityType, x.EntityId });
        });

        b.Entity<SyncRun>(e => e.HasIndex(x => x.StartedUtc));

        b.Entity<AiRequest>(e =>
        {
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.CreatedUtc);
            e.HasIndex(x => x.EmailMessageId);
        });

        b.Entity<FormaterMatch>(e => e.HasIndex(x => new { x.Kind, x.Typed }).IsUnique());
        b.Entity<ProductDatasheet>(e => e.HasIndex(x => x.ProductId).IsUnique());
    }
}
