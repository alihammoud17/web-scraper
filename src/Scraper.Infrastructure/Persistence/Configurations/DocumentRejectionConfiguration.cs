using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scraper.Domain.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Pages;
using Scraper.Domain.Sites;
using Scraper.Infrastructure.Persistence.Converters;

namespace Scraper.Infrastructure.Persistence.Configurations;

internal sealed class DocumentRejectionConfiguration : IEntityTypeConfiguration<DocumentRejection>
{
    public void Configure(EntityTypeBuilder<DocumentRejection> builder)
    {
        builder.ToTable("document_rejections");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.SiteId).HasMaxLength(32);
        builder.Property(r => r.Url).IsNormalizedUrl();
        builder.Property(r => r.Reasons).IsTextArray();
        builder.Property(r => r.Title).HasMaxLength(300);

        // One rejection per task: ON CONFLICT (crawl_task_id) DO NOTHING.
        builder.HasIndex(r => r.CrawlTaskId).IsUnique();
        // "Rejections per site, recent first": the selector-breakage alarm.
        builder.HasIndex(r => new { r.SiteId, r.RejectedAt });

        builder.HasOne<CrawlTask>().WithMany().HasForeignKey(r => r.CrawlTaskId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Page>().WithMany().HasForeignKey(r => r.PageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SiteConfig>().WithMany().HasForeignKey(r => r.SiteId).OnDelete(DeleteBehavior.Restrict);
    }
}
