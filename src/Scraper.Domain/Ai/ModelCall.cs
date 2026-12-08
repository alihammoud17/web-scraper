namespace Scraper.Domain.Ai;

/// <summary>What a model call was for: embedding text, or a chat answer (ADR 0020's "ask" purpose).</summary>
public enum ModelCallKind
{
    Embed,
    Chat,
}

/// <summary>
/// One row of the cost ledger (<c>model_calls</c>, ADR 0020): every model call, paid or free, succeeded or failed.
/// The daily cost cap (P18a) and the report's cost figures sum this table.
/// </summary>
public sealed class ModelCall
{
    private ModelCall()
    {
    }

    /// <summary>Made once per call, so writing the same row twice adds one row (<c>ON CONFLICT (id) DO NOTHING</c>).</summary>
    public Guid Id { get; private set; }

    public DateTimeOffset CalledAt { get; private set; }

    public ModelCallKind Kind { get; private set; }

    public string Model { get; private set; } = string.Empty;

    /// <summary>Null when the provider reported no count.</summary>
    public long? InputTokens { get; private set; }

    public long? OutputTokens { get; private set; }

    /// <summary>US dollars; null when the price isn't known, never a made-up 0.</summary>
    public decimal? CostUsd { get; private set; }

    public int DurationMs { get; private set; }

    /// <summary>Served from the embedding cache (P16b) instead of the model.</summary>
    public bool CacheHit { get; private set; }

    public bool Succeeded { get; private set; }

    public static ModelCall Record(
        ModelCallKind kind, string model, DateTimeOffset calledAt, TimeSpan duration,
        long? inputTokens, long? outputTokens, decimal? costUsd, bool succeeded, bool cacheHit = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        return new ModelCall
        {
            Id = Guid.CreateVersion7(calledAt),
            CalledAt = calledAt,
            Kind = kind,
            Model = model,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            CostUsd = costUsd,
            DurationMs = (int)Math.Max(0, Math.Round(duration.TotalMilliseconds)),
            CacheHit = cacheHit,
            Succeeded = succeeded,
        };
    }
}
