using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;
using Scraper.Domain.Content;
using Scraper.Infrastructure.Persistence.Converters;

namespace Scraper.Infrastructure.Persistence.Configurations;

internal sealed class DocumentVersionConfiguration : IEntityTypeConfiguration<DocumentVersion>
{
    public const string SearchVector = "SearchVector";

    public void Configure(EntityTypeBuilder<DocumentVersion> builder)
    {
        builder.ToTable("document_versions");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.ContentHash).IsContentHash();
        builder.Property(v => v.SiteFields)
            .HasConversion(
                JsonColumn.Converter<SiteFields>(SiteFieldsJsonConverter.Options),
                JsonColumn.Comparer<SiteFields>(SiteFieldsJsonConverter.Options))
            .HasColumnType(JsonColumn.ColumnType);

        // Unchanged content creates no new version: ON CONFLICT (document_id, content_hash) DO NOTHING.
        builder.HasIndex(v => new { v.DocumentId, v.ContentHash }).IsUnique();
        // Version 1, 2, 3, … per document (max + 1 under the document's row lock).
        builder.HasIndex(v => new { v.DocumentId, v.VersionNumber }).IsUnique();
        // Phase 2 links documents across sites by shared concepts (plugins, tools): "which documents mention maven?".
        builder.Property(v => v.Concepts).IsTextArray();
        builder.HasIndex(v => v.Concepts).HasMethod("gin");
        // Full-text search (P10, ADR 0016): weighted title (A) > headings (B) > body and code (C). A version never changes,
        // so the store computes its vector once, in the same transaction, with the SQL function document_search_vector
        // (created by the AddDocumentSearch migration). A shadow property: the domain model doesn't know about search.
        builder.Property<NpgsqlTsVector?>(SearchVector).IsRequired(false);
        builder.HasIndex(SearchVector).HasMethod("gin");

        builder.HasOne<Document>().WithMany().HasForeignKey(v => v.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(v => v.Blocks).WithOne().HasForeignKey(BlockConfiguration.VersionForeignKey).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(v => v.Blocks).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
