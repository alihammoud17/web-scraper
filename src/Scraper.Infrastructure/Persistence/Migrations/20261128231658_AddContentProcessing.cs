using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContentProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_processed_at",
                table: "documents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version_number",
                table: "document_versions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // The default only fills existing rows (there are none: nothing wrote versions before P7). Without it, an insert
            // that forgets the number fails instead of silently creating "version 0".
            migrationBuilder.Sql("ALTER TABLE document_versions ALTER COLUMN version_number DROP DEFAULT;");

            migrationBuilder.CreateTable(
                name: "document_rejections",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    crawl_task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    reasons = table.Column<string[]>(type: "text[]", nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_rejections", x => x.id);
                    table.ForeignKey(
                        name: "fk_document_rejections_crawl_tasks_crawl_task_id",
                        column: x => x.crawl_task_id,
                        principalTable: "crawl_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_document_rejections_pages_page_id",
                        column: x => x.page_id,
                        principalTable: "pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_document_rejections_sites_site_id",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_document_versions_document_id_version_number",
                table: "document_versions",
                columns: new[] { "document_id", "version_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_document_rejections_crawl_task_id",
                table: "document_rejections",
                column: "crawl_task_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_document_rejections_page_id",
                table: "document_rejections",
                column: "page_id");

            migrationBuilder.CreateIndex(
                name: "ix_document_rejections_site_id_rejected_at",
                table: "document_rejections",
                columns: new[] { "site_id", "rejected_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "document_rejections");

            migrationBuilder.DropIndex(
                name: "ix_document_versions_document_id_version_number",
                table: "document_versions");

            migrationBuilder.DropColumn(
                name: "last_processed_at",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "version_number",
                table: "document_versions");
        }
    }
}
