using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scraper.Domain.Ai;

namespace Scraper.Infrastructure.Persistence.Configurations;

/// <summary>The cost ledger (ADR 0020): one row per model call, no foreign keys (a call may belong to no document).</summary>
internal sealed class ModelCallConfiguration : IEntityTypeConfiguration<ModelCall>
{
    public void Configure(EntityTypeBuilder<ModelCall> builder)
    {
        builder.ToTable("model_calls");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Kind).HasConversion<string>();
        builder.Property(c => c.CostUsd).HasPrecision(12, 8);
    }
}
