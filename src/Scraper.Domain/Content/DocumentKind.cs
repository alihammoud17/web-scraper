namespace Scraper.Domain.Content;

public enum DocumentKind
{
    /// <summary>A plain local test page (TestSite <c>/editable/{id}</c>), used to demonstrate versioning.</summary>
    Page,

    /// <summary>A jenkins.io documentation page (including the Pipeline steps reference).</summary>
    Documentation,

    /// <summary>A jenkins.io blog post.</summary>
    BlogPost,

    /// <summary>A Jenkins community forum topic with its posts.</summary>
    ForumTopic,

    /// <summary>An Artifact Hub package (Tekton task or pipeline, Argo template).</summary>
    Package,
}
