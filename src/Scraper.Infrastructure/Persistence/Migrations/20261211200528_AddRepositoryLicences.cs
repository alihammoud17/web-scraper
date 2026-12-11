using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scraper.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// P18a: a licence for every document, so each <c>/ask</c> citation names one (Phase 2 compliance gate, point 3).
    /// <list type="bullet">
    /// <item><c>artifacthub_repository_licences</c>: the hand-checked licences of Artifact Hub packages' source repositories,
    /// copied from <c>docs/compliance/artifacthub-repository-licences.csv</c> (the evidence; a test keeps both equal).
    /// <c>package = '*'</c> covers every package of the repository. Read by SQL only, outside the EF model.</item>
    /// <item><c>document_licences</c>: the licence of each document's current version. jenkins.io is CC BY-SA 4.0; an
    /// Artifact Hub package has its own licence, else its source repository's, else none; the forum states none, so its
    /// posts may only be quoted briefly; other sites (TestSite) have none. A document without a licence is never sent to
    /// the chat model.</item>
    /// </list>
    /// </summary>
    public partial class AddRepositoryLicences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE artifacthub_repository_licences (
                    repository text NOT NULL,
                    package text NOT NULL,
                    licence text NOT NULL,
                    source_repository text NOT NULL,
                    licence_file text NOT NULL,
                    checked date NOT NULL,
                    CONSTRAINT pk_artifacthub_repository_licences PRIMARY KEY (repository, package)
                );

                INSERT INTO artifacthub_repository_licences (repository, package, licence, source_repository, licence_file, checked) VALUES
                ('tekton-catalog-tasks', '*', 'Apache-2.0', 'https://github.com/tektoncd/catalog', 'https://github.com/tektoncd/catalog/blob/main/LICENSE', DATE '2026-12-02'),
                ('tekton-catalog-pipelines', '*', 'Apache-2.0', 'https://github.com/tektoncd/catalog', 'https://github.com/tektoncd/catalog/blob/main/LICENSE', DATE '2026-12-02'),
                ('enterprise-contract', '*', 'Apache-2.0', 'https://github.com/conforma/cli', 'https://github.com/conforma/cli/blob/main/LICENSE', DATE '2026-12-02'),
                ('kubevirt-tekton-tasks', '*', 'Apache-2.0', 'https://github.com/kubevirt/kubevirt-tekton-tasks', 'https://github.com/kubevirt/kubevirt-tekton-tasks/blob/v0.26.0/LICENSE', DATE '2026-12-02'),
                ('shortbrain-tekton-tasks', '*', 'Apache-2.0', 'https://github.com/shortbrain/tektoncd-catalog', 'https://github.com/shortbrain/tektoncd-catalog/blob/main/LICENSE', DATE '2026-12-02'),
                ('startx-tekton-catalog', '*', 'GPL-3.0', 'https://github.com/startxfr/tekton-catalog', 'https://github.com/startxfr/tekton-catalog/blob/stable/LICENSE', DATE '2026-12-02'),
                ('tekton-tasks', '*', 'Apache-2.0', 'https://github.com/robertjr14/tektoncd-catalog', 'https://github.com/robertjr14/tektoncd-catalog/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-tasks', 'buildah', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-containers', 'https://github.com/openshift-pipelines/task-containers/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-tasks', 'buildah-ns', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-containers', 'https://github.com/openshift-pipelines/task-containers/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-tasks', 'buildpacks', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-buildpacks', 'https://github.com/openshift-pipelines/task-buildpacks/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-tasks', 'git', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-git', 'https://github.com/openshift-pipelines/task-git/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-tasks', 'git-clone', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-git', 'https://github.com/openshift-pipelines/task-git/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-tasks', 'openshift-client', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-openshift', 'https://github.com/openshift-pipelines/task-openshift/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-experimental-tasks', 'buildah', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-containers', 'https://github.com/openshift-pipelines/task-containers/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-experimental-tasks', 'buildah-ns', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-containers', 'https://github.com/openshift-pipelines/task-containers/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-experimental-tasks', 'git', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-git', 'https://github.com/openshift-pipelines/task-git/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-experimental-tasks', 'git-cli', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-git', 'https://github.com/openshift-pipelines/task-git/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-experimental-tasks', 'git-clone', 'Apache-2.0', 'https://github.com/openshift-pipelines/task-git', 'https://github.com/openshift-pipelines/task-git/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-experimental-tasks', 'go-crane-image', 'Apache-2.0', 'https://github.com/shortbrain/golang-tasks', 'https://github.com/shortbrain/golang-tasks/blob/main/LICENSE', DATE '2026-12-02'),
                ('redhat-tekton-experimental-tasks', 'go-ko-image', 'Apache-2.0', 'https://github.com/shortbrain/golang-tasks', 'https://github.com/shortbrain/golang-tasks/blob/main/LICENSE', DATE '2026-12-02');
                """);

            // Package URLs are https://artifacthub.io/packages/<kind>/<repository>/<package>; a row for the package beats "*"
            // (the same rule as scripts/export-sample.sql).
            migrationBuilder.Sql("""
                CREATE VIEW document_licences AS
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW document_licences;");
            migrationBuilder.Sql("DROP TABLE artifacthub_repository_licences;");
        }
    }
}
