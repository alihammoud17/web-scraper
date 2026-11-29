using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPaginationPatterns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "pagination_path_patterns",
                table: "sites",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "artifacthub",
                column: "pagination_path_patterns",
                value: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-community",
                columns: new[] { "max_pages", "pagination_path_patterns" },
                values: new object[] { 600, new[] { "/latest", "/c/" } });

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-io",
                columns: new[] { "max_pages", "pagination_path_patterns" },
                values: new object[] { 300, new string[0] });

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite",
                column: "pagination_path_patterns",
                value: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite-bench",
                column: "pagination_path_patterns",
                value: new string[0]);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "testsite-versions",
                column: "pagination_path_patterns",
                value: new string[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pagination_path_patterns",
                table: "sites");

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-community",
                column: "max_pages",
                value: 500);

            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-io",
                column: "max_pages",
                value: 150);
        }
    }
}
