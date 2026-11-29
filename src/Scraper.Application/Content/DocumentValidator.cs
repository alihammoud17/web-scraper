using Scraper.Domain.Content;

namespace Scraper.Application.Content;

/// <summary>
/// The required fields of a document, as rules. Every document needs a site, URL, title (at most 300 characters), at least
/// one block, a crawl time and site fields for its own site; each site adds its own required fields (GTA BOOM: vehicle name,
/// class and a spec table; the manufacturer is optional, since most aircraft show "-"). A rejected candidate lists every
/// problem, so a broken selector is easy to spot in the rejection reasons.
/// </summary>
public sealed class DocumentValidator : IDocumentValidator
{
    public const int MaxTitleLength = 300;

    public ValidationResult Validate(DocumentCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var reasons = new List<string>();

        if (string.IsNullOrWhiteSpace(candidate.SiteId))
        {
            reasons.Add("missing site");
        }
        if (candidate.Url is null)
        {
            reasons.Add("missing url");
        }
        if (string.IsNullOrWhiteSpace(candidate.Title))
        {
            reasons.Add("missing title");
        }
        else if (candidate.Title.Length > MaxTitleLength)
        {
            reasons.Add($"title longer than {MaxTitleLength} characters");
        }
        if (candidate.Blocks is not { Count: > 0 })
        {
            reasons.Add("no content blocks");
        }
        if (candidate.CapturedAt is null)
        {
            reasons.Add("missing crawl time");
        }
        if (candidate.SiteFields is null)
        {
            reasons.Add("missing site fields");
        }
        else if (candidate.SiteFields.Site != candidate.SiteId
            && !(candidate.SiteFields is TestSiteFields && TestSiteFields.IsLocalTestSite(candidate.SiteId)))
        {
            reasons.Add($"site fields are for '{candidate.SiteFields.Site}', not '{candidate.SiteId}'");
        }
        else
        {
            reasons.AddRange(SiteRules(candidate, candidate.SiteFields));
        }

        if (reasons.Count > 0)
        {
            return new ValidationResult.Invalid(reasons);
        }

        var content = new DocumentContent(candidate.Title!, candidate.VehicleName, candidate.PublishedAt, candidate.SiteFields!, candidate.Blocks);
        return new ValidationResult.Valid(new ValidDocument(
            candidate.SiteId, candidate.Url!, candidate.Kind, content, content.ComputeHash(), candidate.CapturedAt!.Value, candidate.Metrics,
            ConceptTagger.Tag(candidate.Title, candidate.Blocks, candidate.PluginIds)));
    }

    private static IEnumerable<string> SiteRules(DocumentCandidate candidate, SiteFields fields)
    {
        switch (fields)
        {
            case GtaBoomFields boom:
                if (string.IsNullOrWhiteSpace(candidate.VehicleName))
                {
                    yield return "missing vehicle name";
                }
                if (string.IsNullOrWhiteSpace(boom.VehicleClass))
                {
                    yield return "missing vehicle class";
                }
                if (candidate.Blocks is { } blocks && !blocks.OfType<TableBlock>().Any())
                {
                    yield return "no table block (spec lists)";
                }
                break;
            case Gta5ModsFields mods:
                if (string.IsNullOrWhiteSpace(mods.Author))
                {
                    yield return "missing author";
                }
                if (candidate.PublishedAt is null)
                {
                    yield return "missing publish date";
                }
                break;
            case JenkinsDocFields doc:
                if (doc.PageKind == JenkinsPageKind.BlogPost && candidate.PublishedAt is null)
                {
                    yield return "missing publish date (blog post)";
                }
                break;
            case ForumTopicFields topic:
                if (string.IsNullOrWhiteSpace(topic.Category))
                {
                    yield return "missing category";
                }
                if (string.IsNullOrWhiteSpace(topic.AuthorHandle))
                {
                    yield return "missing author handle";
                }
                if (topic.CreatedAt is null)
                {
                    yield return "missing creation date";
                }
                if (candidate.Blocks is { } posts && !posts.OfType<ContentBlock>().Any(b => b.Kind == ContentBlockKind.Heading && b.Text?.StartsWith('#') == true))
                {
                    yield return "no post blocks";
                }
                break;
            case ArtifactHubPackageFields package:
                if (string.IsNullOrWhiteSpace(package.Kind))
                {
                    yield return "missing package kind";
                }
                if (string.IsNullOrWhiteSpace(package.Repository))
                {
                    yield return "missing repository";
                }
                if (string.IsNullOrWhiteSpace(package.Version))
                {
                    yield return "missing version";
                }
                break;
            default:
                break; // TestSite (and Newswire until it's replaced) have no extra required fields
        }
    }
}
