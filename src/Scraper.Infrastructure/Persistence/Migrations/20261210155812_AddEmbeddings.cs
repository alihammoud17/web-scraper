using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The embedding cache (P16b, ADR 0020/0021): one vector per (model, chunk content hash). Hand-written SQL, and outside
    /// the EF model, because EF can't map <c>vector</c> without a pgvector client package. Chunks find their vector by
    /// joining on (model, content_hash); there is no FK, since one vector serves every chunk with that text.
    /// </summary>
    public partial class AddEmbeddings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE embeddings (
                    model text NOT NULL,
                    content_hash text NOT NULL,
                    embedding vector(768) NOT NULL,
                    created_at timestamp with time zone NOT NULL,
                    CONSTRAINT pk_embeddings PRIMARY KEY (model, content_hash)
                );
                """);
            // Nearest-neighbour search by cosine distance (P17): HNSW, pgvector's default build settings.
            migrationBuilder.Sql("CREATE INDEX ix_embeddings_embedding ON embeddings USING hnsw (embedding vector_cosine_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE embeddings;");
        }
    }
}
