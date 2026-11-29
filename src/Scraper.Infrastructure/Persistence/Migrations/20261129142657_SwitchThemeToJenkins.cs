using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SwitchThemeToJenkins : Migration
    {
        /// <summary>
        /// The GTA sites are dropped with the theme (ADR 0014). Their rows are purged first, children before parents, because
        /// every foreign key is ON DELETE RESTRICT: otherwise deleting the seed rows would fail on any database that crawled
        /// them. Only rows of the old sites are touched; on a fresh database (CI, a clean checkout) nothing matches. This is a
        /// one-off removal of a dropped theme; the crawler itself still never deletes (ADR 0010).
        /// </summary>
        /// <summary>The site ids of the dropped theme (used by the purge, and by the test that proves it).</summary>
        public static readonly string[] OldSiteIds = ["gtaboom", "gta5mods", "newswire"];

        private const string PurgeOldSites = """
            CREATE TEMP TABLE old_pages ON COMMIT DROP AS SELECT id FROM pages WHERE site_id IN ('gtaboom', 'gta5mods', 'newswire');
            CREATE TEMP TABLE old_jobs ON COMMIT DROP AS SELECT id FROM crawl_jobs WHERE site_id IN ('gtaboom', 'gta5mods', 'newswire');
            CREATE TEMP TABLE old_tasks ON COMMIT DROP AS SELECT id FROM crawl_tasks WHERE crawl_job_id IN (SELECT id FROM old_jobs);
            CREATE TEMP TABLE old_documents ON COMMIT DROP AS SELECT id FROM documents WHERE page_id IN (SELECT id FROM old_pages);
            DELETE FROM content_blocks WHERE document_version_id IN
                (SELECT id FROM document_versions WHERE document_id IN (SELECT id FROM old_documents));
            DELETE FROM metrics_snapshots WHERE document_id IN (SELECT id FROM old_documents) OR crawl_task_id IN (SELECT id FROM old_tasks);
            DELETE FROM document_rejections WHERE site_id IN ('gtaboom', 'gta5mods', 'newswire')
                OR page_id IN (SELECT id FROM old_pages) OR crawl_task_id IN (SELECT id FROM old_tasks);
            UPDATE documents SET current_version_id = NULL WHERE id IN (SELECT id FROM old_documents);
            DELETE FROM document_versions WHERE document_id IN (SELECT id FROM old_documents);
            DELETE FROM documents WHERE id IN (SELECT id FROM old_documents);
            DELETE FROM page_fetches WHERE page_id IN (SELECT id FROM old_pages) OR crawl_task_id IN (SELECT id FROM old_tasks);
            DELETE FROM links WHERE source_page_id IN (SELECT id FROM old_pages);
            DELETE FROM dead_letter_entries WHERE site_id IN ('gtaboom', 'gta5mods', 'newswire') OR crawl_task_id IN (SELECT id FROM old_tasks);
            UPDATE crawl_tasks SET discovered_by_task_id = NULL, page_id = NULL WHERE id IN (SELECT id FROM old_tasks);
            DELETE FROM crawl_tasks WHERE id IN (SELECT id FROM old_tasks);
            DELETE FROM crawl_jobs WHERE id IN (SELECT id FROM old_jobs);
            DELETE FROM pages WHERE id IN (SELECT id FROM old_pages);
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PurgeOldSites);

            migrationBuilder.DropIndex(
                name: "ix_document_versions_vehicle_name",
                table: "document_versions");

            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "gta5mods");

            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "gtaboom");

            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "newswire");

            migrationBuilder.DropColumn(
                name: "downloads",
                table: "metrics_snapshots");

            migrationBuilder.DropColumn(
                name: "vehicle_name",
                table: "document_versions");

            migrationBuilder.InsertData(
                table: "sites",
                columns: new[] { "id", "allowed_path_prefixes", "base_url", "excluded_path_patterns", "fetch_mode", "max_depth", "max_pages", "name", "requests_per_second", "seed_urls" },
                values: new object[,]
                {
                    { "artifacthub", new[] { "/packages" }, "https://artifacthub.io/", new string[0], "Browser", 1, 200, "Artifact Hub", 0.2m, new[] { "https://artifacthub.io/packages/search?kind=11&kind=18&kind=7&page=1&sort=relevance" } },
                    { "jenkins-community", new[] { "/t", "/latest", "/c" }, "https://community.jenkins.io/", new[] { "/u/", "/t/*.md$", "/t/*.rss$", "/t/*/print" }, "Http", 1, 500, "Jenkins community forum", 0.5m, new[] { "https://community.jenkins.io/latest" } },
                    { "jenkins-io", new[] { "/doc", "/blog" }, "https://www.jenkins.io/", new string[0], "Http", 2, 150, "jenkins.io", 1m, new[] { "https://www.jenkins.io/doc", "https://www.jenkins.io/blog" } }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "artifacthub");

            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-community");

            migrationBuilder.DeleteData(
                table: "sites",
                keyColumn: "id",
                keyValue: "jenkins-io");

            migrationBuilder.AddColumn<long>(
                name: "downloads",
                table: "metrics_snapshots",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vehicle_name",
                table: "document_versions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.InsertData(
                table: "sites",
                columns: new[] { "id", "allowed_path_prefixes", "base_url", "excluded_path_patterns", "fetch_mode", "max_depth", "max_pages", "name", "requests_per_second", "seed_urls" },
                values: new object[,]
                {
                    { "gta5mods", new[] { "/vehicles" }, "https://www.gta5-mods.com/vehicles", new string[0], "Http", 1, 1000, "GTA5-Mods.com", 0.5m, new[] { "https://www.gta5-mods.com/vehicles" } },
                    { "gtaboom", new[] { "/vehicles", "/gta-v-vehicles-database-1fbe" }, "https://www.gtaboom.com/", new string[0], "Http", 3, 200, "GTA BOOM", 0.5m, new[] { "https://www.gtaboom.com/gta-v-vehicles-database-1fbe" } },
                    { "newswire", new[] { "/newswire" }, "https://www.rockstargames.com/newswire", new string[0], "Browser", 2, 200, "Rockstar Newswire", 0.2m, new[] { "https://www.rockstargames.com/newswire" } }
                });

            migrationBuilder.CreateIndex(
                name: "ix_document_versions_vehicle_name",
                table: "document_versions",
                column: "vehicle_name");
        }
    }
}
