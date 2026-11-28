using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdateSiteSeedsForContentPipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "gtacars");

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "gta5mods",
                column: "max_depth",
                value: 1);

            migrationBuilder.InsertData(
                table: "sites",
                columns: new[] { "id", "allowed_path_prefixes", "base_url", "fetch_mode", "max_depth", "max_pages", "name", "requests_per_second", "seed_urls" },
                values: new object[] { "gtaboom", new[] { "/vehicles", "/gta-v-vehicles-database-1fbe" }, "https://www.gtaboom.com/", "Http", 3, 200, "GTA BOOM", 0.5m, new[] { "https://www.gtaboom.com/gta-v-vehicles-database-1fbe" } });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "gtaboom");

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "gta5mods",
                column: "max_depth",
                value: 2);

            migrationBuilder.InsertData(
                table: "sites",
                columns: new[] { "id", "allowed_path_prefixes", "base_url", "fetch_mode", "max_depth", "max_pages", "name", "requests_per_second", "seed_urls" },
                values: new object[] { "gtacars", new string[0], "https://gtacars.net/", "Http", 3, 1000, "GTACars.net", 0.5m, new[] { "https://gtacars.net/" } });
        }
    }
}
