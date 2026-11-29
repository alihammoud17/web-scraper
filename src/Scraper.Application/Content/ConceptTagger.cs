using System.Text.RegularExpressions;
using Scraper.Domain.Content;

namespace Scraper.Application.Content;

/// <summary>
/// Shared concepts for Phase 2's cross-site links, by rules only (no AI): a fixed dictionary of CI/CD tools matched as
/// whole words in the title and blocks, plus plugin ids an extractor found (links to <c>plugins.jenkins.io/&lt;id&gt;</c>),
/// stored as <c>plugin:&lt;id&gt;</c>. The result is lower-case, de-duplicated and sorted, so the same content always gives
/// the same concepts. Concepts are not hashed (ADR 0009/0014): extending the dictionary must not create new versions.
/// </summary>
public static partial class ConceptTagger
{
    /// <summary>Concept → the spellings that mean it (matched case-insensitively as whole words).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Tools = new Dictionary<string, string[]>
    {
        ["agent"] = ["agent", "agents"],
        ["ansible"] = ["Ansible"],
        ["argo"] = ["Argo", "Argo CD", "Argo Workflows"],
        ["artifactory"] = ["Artifactory"],
        ["aws"] = ["AWS"],
        ["azure"] = ["Azure"],
        ["bitbucket"] = ["Bitbucket"],
        ["credentials"] = ["credentials", "credential"],
        ["docker"] = ["Docker", "Dockerfile"],
        ["git"] = ["Git"],
        ["github"] = ["GitHub"],
        ["gitlab"] = ["GitLab"],
        ["gradle"] = ["Gradle"],
        ["groovy"] = ["Groovy"],
        ["helm"] = ["Helm"],
        ["jcasc"] = ["JCasC", "Configuration as Code"],
        ["jenkinsfile"] = ["Jenkinsfile"],
        ["kubernetes"] = ["Kubernetes", "k8s"],
        ["maven"] = ["Maven"],
        ["nexus"] = ["Nexus"],
        ["sonarqube"] = ["SonarQube"],
        ["tekton"] = ["Tekton"],
        ["terraform"] = ["Terraform"],
    };

    private static readonly IReadOnlyList<(string Concept, Regex Pattern)> Patterns =
    [
        .. Tools.Select(t => (t.Key, new Regex(
            @"(?<![A-Za-z0-9])(?:" + string.Join("|", t.Value.Select(Regex.Escape)) + @")(?![A-Za-z0-9])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)))),
    ];

    public static IReadOnlyList<string> Tag(string? title, IEnumerable<Block> blocks, IEnumerable<string>? pluginIds = null)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var text = string.Join("\n", Texts(title, blocks));
        var concepts = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (concept, pattern) in Patterns)
        {
            if (pattern.IsMatch(text))
            {
                concepts.Add(concept);
            }
        }
        foreach (var id in pluginIds ?? [])
        {
            if (PluginId().IsMatch(id.Trim()))
            {
                concepts.Add("plugin:" + id.Trim().ToLowerInvariant());
            }
        }
        return [.. concepts];
    }

    private static IEnumerable<string> Texts(string? title, IEnumerable<Block> blocks)
    {
        if (title is not null)
        {
            yield return title;
        }
        foreach (var block in blocks)
        {
            switch (block)
            {
                case ContentBlock content:
                    if (content.Text is not null)
                    {
                        yield return content.Text;
                    }
                    foreach (var item in content.ListItems ?? [])
                    {
                        yield return item;
                    }
                    break;
                case TableBlock table:
                    if (table.Caption is not null)
                    {
                        yield return table.Caption;
                    }
                    foreach (var cell in table.Header.Concat(table.Rows.SelectMany(r => r)))
                    {
                        yield return cell;
                    }
                    break;
                default:
                    break;
            }
        }
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")]
    private static partial Regex PluginId();
}
