using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddThemeNeutralColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "excluded_path_patterns",
                table: "sites",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<long>(
                name: "replies",
                table: "metrics_snapshots",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "stars",
                table: "metrics_snapshots",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "concepts",
                table: "document_versions",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "gta5mods",
                column: "excluded_path_patterns",
                value: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "gtaboom",
                column: "excluded_path_patterns",
                value: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "newswire",
                column: "excluded_path_patterns",
                value: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite",
                column: "excluded_path_patterns",
                value: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite-bench",
                column: "excluded_path_patterns",
                value: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite-versions",
                column: "excluded_path_patterns",
                value: new string[0]);

            migrationBuilder.CreateIndex(
                name: "ix_document_versions_concepts",
                table: "document_versions",
                column: "concepts")
                .Annotation("Npgsql:IndexMethod", "gin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_document_versions_concepts",
                table: "document_versions");

            migrationBuilder.DropColumn(
                name: "excluded_path_patterns",
                table: "sites");

            migrationBuilder.DropColumn(
                name: "replies",
                table: "metrics_snapshots");

            migrationBuilder.DropColumn(
                name: "stars",
                table: "metrics_snapshots");

            migrationBuilder.DropColumn(
                name: "concepts",
                table: "document_versions");
        }
    }
}
