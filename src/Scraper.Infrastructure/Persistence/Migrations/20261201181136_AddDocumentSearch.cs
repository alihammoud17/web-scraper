using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<NpgsqlTsVector>(
                name: "search_vector",
                table: "document_versions",
                type: "tsvector",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_document_versions_search_vector",
                table: "document_versions",
                column: "search_vector")
                .Annotation("Npgsql:IndexMethod", "gin");

            // The text of a version's headings, in order.
            migrationBuilder.Sql("""
                CREATE FUNCTION document_heading_text(version_id uuid) RETURNS text
                LANGUAGE sql STABLE AS $$
                    SELECT coalesce(string_agg(b.text, E'\n' ORDER BY b.ordinal), '')
                    FROM content_blocks b
                    WHERE b.document_version_id = version_id AND b.kind = 'Heading'
                $$;
                """);

            // Everything else, in order: paragraphs, list items, table caption, header and cells, and code. For the index
            // (for_index = true) code punctuation becomes spaces, so docker.image, maven:3.9 and tekton.dev/v1 split into
            // searchable words instead of single host/file tokens. Snippets use the text as stored (for_index = false).
            migrationBuilder.Sql("""
                CREATE FUNCTION document_body_text(version_id uuid, for_index boolean) RETURNS text
                LANGUAGE sql STABLE AS $$
                    SELECT coalesce(string_agg(part, E'\n' ORDER BY ordinal), '')
                    FROM (
                        SELECT b.ordinal,
                               CASE
                                   WHEN b.block_type = 'table' THEN concat_ws(' ', b.caption,
                                       (SELECT string_agg(h, ' ') FROM jsonb_array_elements_text(b.header) AS h),
                                       (SELECT string_agg(c, ' ') FROM jsonb_array_elements(b.rows) AS r, jsonb_array_elements_text(r) AS c))
                                   WHEN b.kind = 'List' THEN array_to_string(b.list_items, ' ')
                                   WHEN b.kind = 'Code' AND for_index THEN translate(b.text, './:=', '    ')
                                   ELSE b.text
                               END AS part
                        FROM content_blocks b
                        WHERE b.document_version_id = version_id AND b.kind IS DISTINCT FROM 'Heading'
                    ) parts
                $$;
                """);

            // The weighted vector: title A > headings B > body and code C. The body is capped at 1 M characters because
            // to_tsvector refuses a vector over 1 MB. The single definition used by the store and by the backfill below.
            migrationBuilder.Sql("""
                CREATE FUNCTION document_search_vector(version_id uuid) RETURNS tsvector
                LANGUAGE sql STABLE AS $$
                    SELECT setweight(to_tsvector('english'::regconfig, v.title), 'A')
                        || setweight(to_tsvector('english'::regconfig, document_heading_text(v.id)), 'B')
                        || setweight(to_tsvector('english'::regconfig, left(document_body_text(v.id, true), 1000000)), 'C')
                    FROM document_versions v
                    WHERE v.id = version_id
                $$;
                """);

            // Versions written before this migration get their vector now; later ones get it when the store writes them.
            migrationBuilder.Sql("UPDATE document_versions SET search_vector = document_search_vector(id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION document_search_vector(uuid);");
            migrationBuilder.Sql("DROP FUNCTION document_body_text(uuid, boolean);");
            migrationBuilder.Sql("DROP FUNCTION document_heading_text(uuid);");

            migrationBuilder.DropIndex(
                name: "ix_document_versions_search_vector",
                table: "document_versions");

            migrationBuilder.DropColumn(
                name: "search_vector",
                table: "document_versions");
        }
    }
}
