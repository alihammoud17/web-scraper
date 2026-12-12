using Microsoft.EntityFrameworkCore;
using Scraper.Application.Search;
using Scraper.Domain.Content;
using Scraper.Infrastructure.Persistence;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>
/// The licence of every document (P18a; TestSite's since P19): the <c>document_licences</c> view, the repository licences copied from the
/// checked CSV, and the retriever that carries text and licence to <c>/ask</c>. Here (not in Infrastructure.Tests) for
/// <see cref="TestData"/>, which writes documents through the real store.
/// </summary>
public sealed class DocumentLicenceTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private readonly PostgresDatabase _database = new();

    public Task InitializeAsync() => _database.InitializeAsync();

    public Task DisposeAsync() => _database.DisposeAsync();

    [PostgresFact]
    public async Task Each_site_gets_its_licence_and_a_package_its_own_before_its_repositorys()
    {
        var data = new TestData(_database);
        var docs = await data.DocumentAsync("jenkins-io", "https://www.jenkins.io/doc/book/pipeline/", "Pipeline", Body, T0, fields: Doc);
        var forum = await data.DocumentAsync("jenkins-community", "https://community.jenkins.io/t/agents/1", "Agents",
            [ContentBlock.Heading("#1 alice", 2), .. Body], T0, fields: new ForumTopicFields("Using Jenkins", [], "alice", T0, null));
        var own = await Package(data, "tekton-catalog-tasks", "git-clone", license: "MIT");
        var repository = await Package(data, "redhat-tekton-tasks", "git-clone", license: null);
        var unknown = await Package(data, "redhat-tekton-tasks", "not-checked", license: null);
        var test = await data.DocumentAsync("testsite", "http://testsite:8080/editable/licence", "Test", Body, T0);
        var versions = await data.DocumentAsync("testsite-versions", "http://testsite-versions:8080/editable/licence", "Test", Body, T0);

        var licences = await LicencesAsync();

        Assert.Equal(("CC BY-SA 4.0", "site"), licences[docs]);
        Assert.Equal(("No licence stated: short quotes only", "site"), licences[forum]);
        Assert.Equal(("MIT", "package"), licences[own]);
        Assert.Equal(("Apache-2.0", "repository"), licences[repository]);
        Assert.Equal((null, null), licences[unknown]); // redhat-tekton-tasks is checked per package, and this one wasn't
        Assert.Equal(("Own test content (local TestSite)", "site"), licences[test]); // P19: the injection checks need it
        Assert.Equal(("Own test content (local TestSite)", "site"), licences[versions]);
    }

    [PostgresFact]
    public async Task The_retriever_returns_each_candidates_text_and_licence()
    {
        var data = new TestData(_database);
        await data.DocumentAsync("jenkins-io", "https://www.jenkins.io/doc/book/quokka/", "Quokka", [ContentBlock.Paragraph("The quokka step binds credentials.")], T0, fields: Doc);
        await data.DocumentAsync("testsite", "http://testsite:8080/editable/quokka", "Quokka test", [ContentBlock.Paragraph("A quokka on the test site.")], T0);
        await using var db = _database.CreateContext();

        var candidates = await new PostgresChunkRetriever(db).RetrieveAsync("quokka", embedding: null, siteId: null, ChunkerKind.Structure, CancellationToken.None);

        var docs = Assert.Single(candidates, c => c.SiteId == "jenkins-io");
        Assert.Equal(("The quokka step binds credentials.", "CC BY-SA 4.0"), (docs.Text, docs.Licence));
        Assert.Contains("\u0002quokka\u0003", docs.Snippet, StringComparison.Ordinal);
        Assert.Equal("Own test content (local TestSite)", Assert.Single(candidates, c => c.SiteId == "testsite").Licence);
    }

    [PostgresFact]
    public async Task The_migrations_repository_licences_equal_the_checked_csv()
    {
        var csv = File.ReadAllLines(Path.Combine(RepositoryRoot(), "docs", "compliance", "artifacthub-repository-licences.csv"))
            .Skip(1).Where(l => l.Length > 0)
            .Select(l => l.Split(','))
            .Select(f => $"{f[0]}|{f[1]}|{f[3]}|{f[2]}|{f[4]}|{f[5]}")
            .Order(StringComparer.Ordinal);
        await using var db = _database.CreateContext();

        var table = await db.Database.SqlQuery<string>($"""
            SELECT concat_ws('|', repository, package, licence, source_repository, licence_file, to_char(checked, 'YYYY-MM-DD')) AS "Value"
            FROM artifacthub_repository_licences
            """).ToListAsync();

        Assert.Equal(csv, table.Order(StringComparer.Ordinal));
    }

    /// <summary>New blocks each time: a block's id is made with it, and two documents can't share one.</summary>
    private static IReadOnlyList<Block> Body => [ContentBlock.Paragraph("Some text about pipelines.")];

    private static readonly JenkinsDocFields Doc = new("book", JenkinsPageKind.Documentation, [], []);

    private static Task<Guid> Package(TestData data, string repository, string package, string? license) =>
        data.DocumentAsync("artifacthub", $"https://artifacthub.io/packages/tekton-task/{repository}/{package}", package, Body, T0,
            fields: new ArtifactHubPackageFields("Tekton task", repository, "0.1", "publisher", license));

    private async Task<Dictionary<Guid, (string? Licence, string? Source)>> LicencesAsync()
    {
        await using var db = _database.CreateContext();
        var rows = await db.Database.SqlQuery<LicenceRow>($"SELECT document_id, licence, licence_source FROM document_licences").ToListAsync();
        return rows.ToDictionary(r => r.DocumentId, r => (r.Licence, r.LicenceSource));
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
            {
                return directory.FullName;
            }
        }
        throw new InvalidOperationException("The repository root (Directory.Packages.props) was not found.");
    }

    private sealed record LicenceRow(Guid DocumentId, string? Licence, string? LicenceSource);
}
