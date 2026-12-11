using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scraper.Domain.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Sites;
using Scraper.Infrastructure.Persistence.Converters;

namespace Scraper.Infrastructure.Persistence.Configurations;

internal sealed class DeadLetterEntryConfiguration : IEntityTypeConfiguration<DeadLetterEntry>
{
    public void Configure(EntityTypeBuilder<DeadLetterEntry> builder)
    {
        builder.ToTable("dead_letter_entries");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.SiteId).HasMaxLength(32);
        builder.Property(d => d.Url!).IsNormalizedUrl(); // nullable (a query job has none); EF never converts a null
        builder.Property(d => d.Kind).IsEnumText().HasDefaultValue(DeadLetterKind.Crawl).HasSentinel(DeadLetterKind.Crawl);

        // One entry per task, per version for an index job (P16b), or per query job (P17): ON CONFLICT (crawl_task_id |
        // document_version_id) DO UPDATE SET last_error, attempt_count, dead_lettered_at; ON CONFLICT (query_id) DO NOTHING.
        // A unique index allows many NULLs.
        builder.HasIndex(d => d.CrawlTaskId).IsUnique();
        builder.HasIndex(d => d.DocumentVersionId).IsUnique();
        builder.HasIndex(d => d.QueryId).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("ck_dead_letter_entries_kind",
            "(kind = 'Crawl' AND crawl_task_id IS NOT NULL AND document_version_id IS NULL AND query_id IS NULL "
            + "AND site_id IS NOT NULL AND url IS NOT NULL) OR "
            + "(kind = 'Index' AND document_version_id IS NOT NULL AND crawl_task_id IS NULL AND query_id IS NULL "
            + "AND site_id IS NOT NULL AND url IS NOT NULL) OR "
            + "(kind = 'Query' AND query_id IS NOT NULL AND query_text IS NOT NULL AND crawl_task_id IS NULL "
            + "AND document_version_id IS NULL)"));

        builder.HasOne<CrawlTask>().WithMany().HasForeignKey(d => d.CrawlTaskId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DocumentVersion>().WithMany().HasForeignKey(d => d.DocumentVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SiteConfig>().WithMany().HasForeignKey(d => d.SiteId).OnDelete(DeleteBehavior.Restrict);
    }
}
