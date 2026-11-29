using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KeepTrailingSlashInSeeds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-io",
                column: "seed_urls",
                value: new[] { "https://www.jenkins.io/doc/", "https://www.jenkins.io/blog/" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-io",
                column: "seed_urls",
                value: new[] { "https://www.jenkins.io/doc", "https://www.jenkins.io/blog" });
        }
    }
}
