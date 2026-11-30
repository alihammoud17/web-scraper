using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixArtifactHubReadySelector : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "artifacthub",
                column: "render_ready_selector",
                value: "div:has(button[aria-label='Star package']) > span.badge, [class*='noDataWrapper'], a[href^='/packages/tekton-']:not([data-testid='relatedPackageLink']):not([data-testid='readme'] a):not([href*='#']), a[href^='/packages/argo-']:not([data-testid='relatedPackageLink']):not([data-testid='readme'] a):not([href*='#'])");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "artifacthub",
                column: "render_ready_selector",
                value: "body:has([data-testid='readme']) div:has(button[aria-label='Star package']) > span.badge, [class*='noDataWrapper'], a[href^='/packages/tekton-']:not([data-testid='relatedPackageLink']):not([href*='#']), a[href^='/packages/argo-']:not([data-testid='relatedPackageLink']):not([href*='#'])");
        }
    }
}
