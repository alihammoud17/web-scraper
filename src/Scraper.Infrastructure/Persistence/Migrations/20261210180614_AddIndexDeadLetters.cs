using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// P16b PR 3: dead letters of either kind (a crawl task or an index job, one of the two ids set, a CHECK enforcing it),
    /// and a chunk-level full-text vector for hybrid search (P17), generated from <c>embed_text</c>. <c>current_chunks</c>
    /// is recreated around the new column, because a view's <c>*</c> is expanded when the view is created.
    /// </summary>
    public partial class AddIndexDeadLetters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "crawl_task_id",
                table: "dead_letter_entries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "document_version_id",
                table: "dead_letter_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "dead_letter_entries",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Crawl");

            migrationBuilder.AddColumn<NpgsqlTsVector>(
                name: "search_vector",
                table: "chunks",
                type: "tsvector",
                nullable: true,
                computedColumnSql: "to_tsvector('english'::regconfig, embed_text)",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_dead_letter_entries_document_version_id",
                table: "dead_letter_entries",
                column: "document_version_id",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_dead_letter_entries_kind",
                table: "dead_letter_entries",
                sql: "(kind = 'Crawl' AND crawl_task_id IS NOT NULL AND document_version_id IS NULL) OR (kind = 'Index' AND document_version_id IS NOT NULL AND crawl_task_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_chunks_search_vector",
                table: "chunks",
                column: "search_vector")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.AddForeignKey(
                name: "fk_dead_letter_entries_document_versions_document_version_id",
                table: "dead_letter_entries",
                column: "document_version_id",
                principalTable: "document_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("DROP VIEW current_chunks;");
            migrationBuilder.Sql("""
                CREATE VIEW current_chunks AS
                SELECT c.*
                FROM chunks c
                JOIN documents d ON d.current_version_id = c.document_version_id
                JOIN pages p ON p.id = d.page_id
                WHERE p.removed_at IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW current_chunks;");

            migrationBuilder.DropForeignKey(
                name: "fk_dead_letter_entries_document_versions_document_version_id",
                table: "dead_letter_entries");

            migrationBuilder.DropIndex(
                name: "ix_dead_letter_entries_document_version_id",
                table: "dead_letter_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dead_letter_entries_kind",
                table: "dead_letter_entries");

            migrationBuilder.DropIndex(
                name: "ix_chunks_search_vector",
                table: "chunks");

            migrationBuilder.DropColumn(
                name: "search_vector",
                table: "chunks");

            migrationBuilder.Sql("""
                CREATE VIEW current_chunks AS
                SELECT c.*
                FROM chunks c
                JOIN documents d ON d.current_version_id = c.document_version_id
                JOIN pages p ON p.id = d.page_id
                WHERE p.removed_at IS NULL;
                """);

            migrationBuilder.DropColumn(
                name: "document_version_id",
                table: "dead_letter_entries");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "dead_letter_entries");

            migrationBuilder.AlterColumn<Guid>(
                name: "crawl_task_id",
                table: "dead_letter_entries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
