using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVersioningTestSite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "sites",
                columns: new[] { "id", "allowed_path_prefixes", "base_url", "fetch_mode", "max_depth", "max_pages", "name", "requests_per_second", "seed_urls" },
                values: new object[] { "testsite-versions", new[] { "/editable" }, "http://testsite-versions:8080/", "Http", 0, 100, "Scraper Test Site (versioning demo)", 5m, new[] { "http://testsite-versions:8080/editable/demo" } });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite-versions");
        }
    }
}
