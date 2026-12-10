using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;
using Scraper.Domain.Content;
using Scraper.Domain.Sites;
using Scraper.Infrastructure.Persistence.Converters;

namespace Scraper.Infrastructure.Persistence.Configurations;

/// <summary>
/// Chunks of a version (P16a), written once with it: ON CONFLICT (document_version_id, chunker, ordinal) DO NOTHING.
/// Retrieval reads the <c>current_chunks</c> view (created by the AddChunks migration): only chunks of a document's current
/// version, on pages that are not removed.
/// </summary>
internal sealed class ChunkConfiguration : IEntityTypeConfiguration<Chunk>
{
    public void Configure(EntityTypeBuilder<Chunk> builder)
    {
        builder.ToTable("chunks");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.SiteId).HasMaxLength(32);
        builder.Property(c => c.SourceUrl).IsNormalizedUrl();
        builder.Property(c => c.Chunker).IsEnumText();
        builder.Property(c => c.HeadingPath).IsTextArray();
        builder.Property(c => c.ContentHash).IsContentHash();
        builder.Property(c => c.AuthorHandles).IsTextArray();

        builder.HasIndex(c => new { c.DocumentVersionId, c.Chunker, c.Ordinal }).IsUnique();

        // Chunk-level full-text search for hybrid search (P17): built by PostgreSQL from exactly what is embedded, so the
        // two scores see the same text. A stored generated column, so the store never writes it. A shadow property.
        builder.Property<NpgsqlTsVector>(DocumentVersionConfiguration.SearchVector)
            .HasComputedColumnSql("to_tsvector('english'::regconfig, embed_text)", stored: true);
        builder.HasIndex(DocumentVersionConfiguration.SearchVector).HasMethod("gin");

        builder.HasOne<Document>().WithMany().HasForeignKey(c => c.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DocumentVersion>().WithMany().HasForeignKey(c => c.DocumentVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SiteConfig>().WithMany().HasForeignKey(c => c.SiteId).OnDelete(DeleteBehavior.Restrict);
    }
}
