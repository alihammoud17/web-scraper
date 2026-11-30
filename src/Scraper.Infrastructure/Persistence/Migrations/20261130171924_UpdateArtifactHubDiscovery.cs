using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdateArtifactHubDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "artifacthub",
                columns: new[] { "allowed_path_prefixes", "max_pages", "render_ready_selector", "seed_urls" },
                values: new object[] { new[] { "/packages/search", "/packages/tekton-task", "/packages/tekton-pipeline", "/packages/argo-template" }, 160, "body:has([data-testid='readme']) div:has(button[aria-label='Star package']) > span.badge, [class*='noDataWrapper'], a[href^='/packages/tekton-']:not([data-testid='relatedPackageLink']):not([href*='#']), a[href^='/packages/argo-']:not([data-testid='relatedPackageLink']):not([href*='#'])", new[] { "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=1&sort=relevance", "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=2&sort=relevance", "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=3&sort=relevance", "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=4&sort=relevance", "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=5&sort=relevance", "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=6&sort=relevance", "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=7&sort=relevance" } });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "sites",
                keyColumn: "id",
                keyValue: "artifacthub",
                columns: new[] { "allowed_path_prefixes", "max_pages", "render_ready_selector", "seed_urls" },
                values: new object[] { new[] { "/packages" }, 200, "[data-testid='readme'], [class*='noDataWrapper'], a[href^='/packages/tekton-']:not([data-testid='relatedPackageLink']), a[href^='/packages/argo-']:not([data-testid='relatedPackageLink'])", new[] { "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=1&sort=relevance" } });
        }
    }
}
