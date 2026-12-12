using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// P19: TestSite documents (our own local content, all four site ids) get a licence in <c>document_licences</c>, so
    /// <c>/ask</c> sends them to the model like any licensed page. The evaluation plants three prompt-injection pages on
    /// TestSite; without a licence they were dropped before the model and the checks tested nothing. The live sites'
    /// rows are unchanged; the view keeps its columns (CREATE OR REPLACE).
    /// </summary>
    public partial class LicenceTestSite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE VIEW document_licences AS
                SELECT d.id AS document_id,
                       CASE p.site_id
                           WHEN 'jenkins-io' THEN 'CC BY-SA 4.0'
                           WHEN 'jenkins-community' THEN 'No licence stated: short quotes only'
                           WHEN 'artifacthub' THEN coalesce(nullif(v.site_fields ->> 'license', ''), r.licence)
                           WHEN 'testsite' THEN 'Own test content (local TestSite)'
                           WHEN 'testsite-bench' THEN 'Own test content (local TestSite)'
                           WHEN 'testsite-versions' THEN 'Own test content (local TestSite)'
                           WHEN 'testsite-browser' THEN 'Own test content (local TestSite)'
                       END AS licence,
                       CASE
                           WHEN p.site_id IN ('jenkins-io', 'jenkins-community', 'testsite', 'testsite-bench', 'testsite-versions', 'testsite-browser') THEN 'site'
                           WHEN p.site_id = 'artifacthub' AND nullif(v.site_fields ->> 'license', '') IS NOT NULL THEN 'package'
                           WHEN p.site_id = 'artifacthub' AND r.licence IS NOT NULL THEN 'repository'
                       END AS licence_source
                FROM documents d
                JOIN pages p ON p.id = d.page_id
                JOIN document_versions v ON v.id = d.current_version_id
                LEFT JOIN LATERAL (
                    SELECT r.licence
                    FROM artifacthub_repository_licences r
                    WHERE p.site_id = 'artifacthub' AND r.repository = v.site_fields ->> 'repository'
                      AND r.package IN ('*', split_part(p.url, '/', 7))
                    ORDER BY r.package = '*'
                    LIMIT 1) r ON true;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE VIEW document_licences AS
                SELECT d.id AS document_id,
                       CASE p.site_id
                           WHEN 'jenkins-io' THEN 'CC BY-SA 4.0'
                           WHEN 'jenkins-community' THEN 'No licence stated: short quotes only'
                           WHEN 'artifacthub' THEN coalesce(nullif(v.site_fields ->> 'license', ''), r.licence)
                       END AS licence,
                       CASE
                           WHEN p.site_id IN ('jenkins-io', 'jenkins-community') THEN 'site'
                           WHEN p.site_id = 'artifacthub' AND nullif(v.site_fields ->> 'license', '') IS NOT NULL THEN 'package'
                           WHEN p.site_id = 'artifacthub' AND r.licence IS NOT NULL THEN 'repository'
                       END AS licence_source
                FROM documents d
                JOIN pages p ON p.id = d.page_id
                JOIN document_versions v ON v.id = d.current_version_id
                LEFT JOIN LATERAL (
                    SELECT r.licence
                    FROM artifacthub_repository_licences r
                    WHERE p.site_id = 'artifacthub' AND r.repository = v.site_fields ->> 'repository'
                      AND r.package IN ('*', split_part(p.url, '/', 7))
                    ORDER BY r.package = '*'
                    LIMIT 1) r ON true;
                """);
        }
    }
}
