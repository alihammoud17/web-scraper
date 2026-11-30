using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Content;

namespace Scraper.Infrastructure.Tests;

/// <summary>Artifact Hub packages, from pages rendered by the worker's own Playwright fetcher (Fixtures/README.md).</summary>
public sealed class ArtifactHubExtractorTests
{
    private const string Buildah = "https://artifacthub.io/packages/tekton-task/redhat-tekton-tasks/buildah";
    private const string GitClone = "https://artifacthub.io/packages/tekton-task/tekton-catalog-tasks/git-clone";
    private const string Pipeline = "https://artifacthub.io/packages/tekton-pipeline/redhat-pipelines/windows-efi-installer";
    private const string Argo = "https://artifacthub.io/packages/argo-template/sample-templates-catalog/buildkit";
    private readonly ArtifactHubExtractor _extractor = new(new AngleSharpHtmlCleaner());

    [Fact]
    public void A_task_gives_name_kind_version_publisher_and_repository_from_the_page()
    {
        var candidate = Extract("task-buildah.html", Buildah);
        var fields = Assert.IsType<ArtifactHubPackageFields>(candidate.SiteFields);

        Assert.Equal("buildah", candidate.Title);
        Assert.Equal(DocumentKind.Package, candidate.Kind);
        Assert.Equal(new ArtifactHubPackageFields("tekton-task", "redhat-tekton-tasks", "0.8.0", "red-hat", License: null), fields);
        Assert.Null(candidate.PublishedAt);
        Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate with { CapturedAt = DateTimeOffset.UnixEpoch }));
    }

    [Fact]
    public void Pipelines_and_argo_templates_are_documents_too_with_a_licence_where_the_publisher_gives_one()
    {
        var pipeline = Extract("pipeline-windows-efi-installer.html", Pipeline);
        var argo = Extract("argo-buildkit.html", Argo);

        Assert.Equal("OpenShift Virtualization Windows UEFI installer", pipeline.Title); // the display name, not the slug
        Assert.Equal(new ArtifactHubPackageFields("tekton-pipeline", "redhat-pipelines", "5.0.0", "red-hat", License: null), pipeline.SiteFields);
        Assert.Equal(new ArtifactHubPackageFields("argo-template", "sample-templates-catalog", "0.1.0", "artifacthub", "Apache-2.0"), argo.SiteFields);
    }

    [Fact]
    public void Readme_parameter_tables_become_table_blocks()
    {
        var tables = Extract("task-buildah.html", Buildah).Blocks.OfType<TableBlock>().ToList();

        Assert.Equal(3, tables.Count); // Workspace, Params, Results
        var parameters = tables[1];
        Assert.Equal(["Param", "Type", "Default", "Description"], parameters.Header);
        Assert.Equal(9, parameters.Rows.Count);
        Assert.Equal(["IMAGE", "string", "(required)"], parameters.Rows[0].Take(3));
    }

    [Fact]
    public void Blocks_are_the_description_then_the_readme_with_headings_and_code()
    {
        var blocks = Extract("task-git-clone.html", GitClone).Blocks.OfType<ContentBlock>().ToList();

        Assert.StartsWith("These Tasks are Git tasks", blocks[0].Text, StringComparison.Ordinal); // the package description
        Assert.Equal((ContentBlockKind.Heading, "git-clone"), (blocks[1].Kind, blocks[1].Text));
        Assert.Contains(blocks, b => b.Kind == ContentBlockKind.Code && b.Text!.Contains("kind: PipelineRun", StringComparison.Ordinal));
        Assert.Contains(blocks, b => b.Kind == ContentBlockKind.List && b.ListItems!.Any(i => i.StartsWith("url: Repository URL to clone from.", StringComparison.Ordinal)));
    }

    [Fact]
    public void Volatile_parts_of_the_page_never_reach_a_block()
    {
        var candidate = Extract("task-git-clone.html", GitClone);
        var text = string.Join("\n", candidate.Blocks.Select(b => b switch
        {
            ContentBlock c => c.Text ?? string.Join(" ", c.ListItems ?? []),
            TableBlock t => string.Join(" ", t.Header.Concat(t.Rows.SelectMany(r => r))),
            _ => "",
        }));

        foreach (var volatileText in new[] { "Last 30 days views", "Last year activity", "Security report", "vulnerabilities", "Related packages", "Subscriptions" })
        {
            Assert.DoesNotContain(volatileText, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void In_page_links_rendered_as_buttons_keep_their_words()
    {
        var blocks = Extract("task-git-clone.html", GitClone).Blocks.OfType<ContentBlock>();

        Assert.Contains(blocks, b => b.Text?.Contains("see Using basic-auth Credentials below.", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Stars_are_a_metric()
    {
        Assert.Equal(new ContentMetrics(Stars: 1), Extract("task-buildah.html", Buildah).Metrics);
        Assert.Equal(12, Extract("task-git-clone.html", GitClone).Metrics!.Stars);
    }

    [Fact]
    public void Changed_stars_keep_the_hash_and_a_changed_readme_changes_it()
    {
        var original = Extract("task-buildah.html", Buildah);
        var starred = Extract("task-buildah-stars-changed.html", Buildah);
        var edited = Extract("task-buildah-readme-changed.html", Buildah);

        Assert.Equal(42, starred.Metrics!.Stars);
        Assert.Equal(Hash(original), Hash(starred));
        Assert.NotEqual(Hash(original), Hash(edited));
    }

    [Fact]
    public void Concepts_come_from_the_readme()
    {
        var valid = Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(Extract("task-git-clone.html", GitClone) with { CapturedAt = DateTimeOffset.UnixEpoch }));

        Assert.Contains("git", valid.Document.Concepts);
        Assert.Contains("kubernetes", valid.Document.Concepts);
    }

    [Theory]
    [InlineData("https://artifacthub.io/packages/search?kind=7&kind=11&kind=18&sort=relevance&page=1")]
    [InlineData("https://artifacthub.io/packages/helm/argo/argo-cd")]          // another kind: not in this crawl
    [InlineData("https://artifacthub.io/packages/tekton-task/redhat-tekton-tasks/buildah/0.7.0")] // a version page
    public void Search_pages_and_other_kinds_are_not_documents(string url)
    {
        Assert.IsType<ExtractionResult.NotADocument>(_extractor.Extract(FixtureFiles.Read("artifacthub", "search-page-1.html"), NormalizedUrl.Create(url)));
    }

    [Fact]
    public void The_apps_not_found_view_is_a_failure_with_a_reason()
    {
        var failed = Assert.IsType<ExtractionResult.Failed>(
            _extractor.Extract(FixtureFiles.Read("artifacthub", "not-found.html"), NormalizedUrl.Create("https://artifacthub.io/packages/tekton-task/no-such-repo/no-such-package-p9")));

        Assert.StartsWith("package not found", failed.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_package_without_a_readme_is_rejected_with_that_reason()
    {
        var failed = Assert.IsType<ExtractionResult.Failed>(
            _extractor.Extract(FixtureFiles.Read("artifacthub", "task-no-readme.html"), NormalizedUrl.Create("https://artifacthub.io/packages/tekton-task/tekton-catalog-tasks/gogit")));

        Assert.Equal("no README (the publisher provides none)", failed.Reason);
    }

    [Fact]
    public void The_empty_app_shell_without_rendering_fails()
    {
        // What plain HTTP gets: the app shell, no package. Proves the content needs the browser.
        var shell = "<html><head><title>Artifact Hub</title></head><body><noscript>You need to enable JavaScript to run this app.</noscript><div id='root'></div></body></html>";

        Assert.IsType<ExtractionResult.Failed>(_extractor.Extract(shell, NormalizedUrl.Create(Buildah)));
    }

    /// <summary>
    /// Static check against the <b>rendered</b> page (the fetcher's output): every value read is in its markup. For Artifact
    /// Hub the server response is an empty shell, so this proves the extractor reads only what the browser rendered.
    /// </summary>
    [Theory]
    [InlineData("task-buildah.html", Buildah)]
    [InlineData("task-git-clone.html", GitClone)]
    [InlineData("argo-buildkit.html", Argo)]
    public void Every_extracted_value_is_in_the_rendered_page(string file, string url)
    {
        var rendered = FixtureFiles.Read("artifacthub", file);
        var candidate = Extract(file, url);
        var fields = Assert.IsType<ArtifactHubPackageFields>(candidate.SiteFields);

        FixtureFiles.AssertInRawMarkup(rendered, candidate.Title, "title");
        FixtureFiles.AssertInRawMarkup(rendered, $"{fields.Version} · {fields.Publisher}/{fields.Repository}", "version, publisher, repository");
        FixtureFiles.AssertInRawMarkup(rendered, fields.License, "licence");
        foreach (var block in candidate.Blocks)
        {
            switch (block)
            {
                case ContentBlock { Kind: ContentBlockKind.Paragraph or ContentBlockKind.Heading } text:
                    FixtureFiles.AssertInRawMarkup(rendered, text.Text, "README text");
                    break;
                case TableBlock table:
                    foreach (var cell in table.Header.Concat(table.Rows.SelectMany(r => r)))
                    {
                        FixtureFiles.AssertInRawMarkup(rendered, cell, "table cell");
                    }
                    break;
            }
        }
    }

    private DocumentCandidate Extract(string file, string url) =>
        Assert.IsType<ExtractionResult.Extracted>(_extractor.Extract(FixtureFiles.Read("artifacthub", file), NormalizedUrl.Create(url))).Candidate;

    private static ContentHash Hash(DocumentCandidate c) => new DocumentContent(c.Title!, c.PublishedAt, c.SiteFields!, c.Blocks).ComputeHash();
}
