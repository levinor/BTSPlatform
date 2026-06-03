using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTSPlatform.Infrastructure.Persistence.Configurations;

public sealed class MarketDataConfiguration : IEntityTypeConfiguration<MarketData>
{
    public void Configure(EntityTypeBuilder<MarketData> builder)
    {
        builder.ToTable("market_data", "bts");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Timestamp).IsRequired();
        builder.Property(x => x.Open)
            .HasConversion(x => x.Value, x => new Price(x))
            .HasPrecision(18, 8)
            .IsRequired();

        builder.Property(x => x.Close)
            .HasConversion(x => x.Value, x => new Price(x))
            .HasPrecision(18, 8)
            .IsRequired();

        builder.Property(x => x.High)
            .HasConversion(x => x.Value, x => new Price(x))
            .HasPrecision(18, 8)
            .IsRequired();

        builder.Property(x => x.Low)
            .HasConversion(x => x.Value, x => new Price(x))
            .HasPrecision(18, 8)
            .IsRequired();

        builder.Property(x => x.Volume).HasPrecision(24, 8).IsRequired();
        builder.Property(x => x.TradingSimulationId).IsRequired();

        builder.HasIndex(x => x.Timestamp);
        builder.HasIndex(x => new { x.TradingSimulationId, x.Timestamp }).IsUnique();
    }
}