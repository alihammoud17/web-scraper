using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBrowserFetching : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "render_ready_selector",
                table: "sites",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "artifacthub",
                column: "render_ready_selector",
                value: "[data-testid='readme'], [class*='noDataWrapper'], a[href^='/packages/tekton-']:not([data-testid='relatedPackageLink']), a[href^='/packages/argo-']:not([data-testid='relatedPackageLink'])");

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-community",
                column: "render_ready_selector",
                value: null);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-io",
                column: "render_ready_selector",
                value: null);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite",
                column: "render_ready_selector",
                value: null);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite-bench",
                column: "render_ready_selector",
                value: null);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite-versions",
                column: "render_ready_selector",
                value: null);

            migrationBuilder.InsertData(
                table: "sites",
                columns: new[] { "id", "allowed_path_prefixes", "base_url", "excluded_path_patterns", "fetch_mode", "max_depth", "max_pages", "name", "pagination_path_patterns", "requests_per_second", "render_ready_selector", "seed_urls" },
                values: new object[] { "testsite-browser", new[] { "/js" }, "http://testsite-browser:8080/", new string[0], "Browser", 2, 50, "Scraper Test Site (browser demo)", new string[0], 5m, "#links a", new[] { "http://testsite-browser:8080/js/1" } });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite-browser");

            migrationBuilder.DropColumn(
                name: "render_ready_selector",
                table: "sites");
        }
    }
}
