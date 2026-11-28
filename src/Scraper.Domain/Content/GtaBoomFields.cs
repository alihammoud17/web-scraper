namespace Scraper.Domain.Content;

/// <summary>
/// GTA BOOM vehicle facts (the "Technical Specifications" and "Tested Performance" values). The full spec lists are
/// also stored as <see cref="TableBlock"/>s; these are the values worth querying and joining on.
/// </summary>
public sealed record GtaBoomFields(
    string? Manufacturer,
    string? VehicleClass,
    string? VehicleType,
    long? PriceGtaDollars,
    decimal? TopSpeedKmh,
    TimeSpan? LapTime,
    int? Seats,
    string? DriveTrain,
    string? Release) : SiteFields
{
    public const string SiteKey = "gtaboom";

    public override string Site => SiteKey;

    public override IEnumerable<KeyValuePair<string, string?>> CanonicalFields() =>
    [
        Field("manufacturer", Manufacturer),
        Field("class", VehicleClass),
        Field("type", VehicleType),
        Field("price", Format(PriceGtaDollars)),
        Field("top_speed_kmh", Format(TopSpeedKmh)),
        Field("lap_time", Format(LapTime)),
        Field("seats", Format((long?)Seats)),
        Field("drive_train", DriveTrain),
        Field("release", Release),
    ];
}
