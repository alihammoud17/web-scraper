using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Scraper.Domain.Content;

namespace Scraper.Infrastructure.Persistence.Converters;

/// <summary>
/// JSON options for the polymorphic <see cref="SiteFields"/> jsonb column. A <c>"site"</c>
/// discriminator ("jenkins-io", "jenkins-community", "artifacthub", "testsite", …) picks the record type. It is configured here,
/// not with attributes, so the Domain stays free of serialization concerns.
/// </summary>
internal static class SiteFieldsJsonConverter
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        // jsonb does not keep key order (it sorts keys by length, then bytewise), so "site" is not always the first
        // property when a row is read back, e.g. {"kind": …, "site": "artifacthub", …}.
        AllowOutOfOrderMetadataProperties = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ConfigurePolymorphism } },
    };

    private static void ConfigurePolymorphism(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type == typeof(SiteFields))
        {
            typeInfo.PolymorphismOptions = new JsonPolymorphismOptions
            {
                TypeDiscriminatorPropertyName = "site",
                UnknownDerivedTypeHandling = System.Text.Json.Serialization.JsonUnknownDerivedTypeHandling.FailSerialization,
                DerivedTypes =
                {
                    new JsonDerivedType(typeof(TestSiteFields), TestSiteFields.SiteKey),
                    new JsonDerivedType(typeof(JenkinsDocFields), JenkinsDocFields.SiteKey),
                    new JsonDerivedType(typeof(ForumTopicFields), ForumTopicFields.SiteKey),
                    new JsonDerivedType(typeof(ArtifactHubPackageFields), ArtifactHubPackageFields.SiteKey),
                },
            };
        }
        else if (typeInfo.Type.IsAssignableTo(typeof(SiteFields)) && typeInfo.Kind == JsonTypeInfoKind.Object)
        {
            // The computed Site property would clash with the "site" discriminator; the discriminator carries it.
            var site = typeInfo.Properties.FirstOrDefault(p => p.Name == "site");
            if (site is not null)
            {
                typeInfo.Properties.Remove(site);
            }
        }
    }
}
