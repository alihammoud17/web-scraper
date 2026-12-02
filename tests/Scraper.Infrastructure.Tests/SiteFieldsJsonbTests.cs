using Microsoft.EntityFrameworkCore;
using Scraper.Domain.Content;
using Scraper.Domain.Pages;

namespace Scraper.Infrastructure.Tests;

/// <summary>
/// Site fields survive a trip through a real jsonb value. jsonb reorders keys, so the "site" discriminator is not always
/// the first property when a row is read back (it broke reading Artifact Hub versions).
/// </summary>
public sealed class SiteFieldsJsonbTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [PostgresFact]
    public async Task Every_site_fields_record_is_read_back_from_jsonb()
    {
        await using var db = database.CreateContext();
        var converter = db.Model.FindEntityType(typeof(DocumentVersion))!
            .FindProperty(nameof(DocumentVersion.SiteFields))!.GetValueConverter()!;

        foreach (SiteFields fields in ModelTests.SiteFieldsSamples())
        {
            var json = (string)converter.ConvertToProvider(fields)!;
            var stored = (await db.Database.SqlQuery<string>($"SELECT CAST({json} AS jsonb)::text AS \"Value\"").ToListAsync()).Single();

            var restored = (SiteFields)converter.ConvertFromProvider(stored)!;

            Assert.Equal(fields.GetType(), restored.GetType());
            Assert.Equal(fields.CanonicalFields(), restored.CanonicalFields());
        }
    }
}
