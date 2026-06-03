using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTSPlatform.Infrastructure.Persistence.Configurations;

public sealed class PredictionConfiguration : IEntityTypeConfiguration<Prediction>
{
    public void Configure(EntityTypeBuilder<Prediction> builder)
    {
        builder.ToTable("predictions", "bts");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Timestamp).IsRequired();
        builder.Property(x => x.PredictedDirection).HasConversion<int>().IsRequired();
        builder.Property(x => x.Confidence)
            .HasConversion(x => x.Value, x => new ConfidenceScore(x))
            .HasPrecision(5, 4)
            .IsRequired();

        builder.Property(x => x.TradingSimulationId).IsRequired();

        builder.HasIndex(x => x.Timestamp);
        builder.HasIndex(x => new { x.TradingSimulationId, x.Timestamp });
    }
}