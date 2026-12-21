using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTSPlatform.Infrastructure.Persistence.Configurations;

public sealed class PositionConfiguration : IEntityTypeConfiguration<Position>
{
    public void Configure(EntityTypeBuilder<Position> builder)
    {
        builder.ToTable("positions", "bts");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.OpenPrice)
            .HasConversion(x => x.Value, x => new Price(x))
            .HasPrecision(18, 8)
            .IsRequired();

        builder.Property(x => x.ClosePrice)
            .HasConversion(
                x => x.HasValue ? x.Value.Value : (decimal?)null,
                x => x.HasValue ? new Price(x.Value) : (Price?)null)
            .HasPrecision(18, 8);

        builder.Property(x => x.Amount)
            .HasConversion(x => x.Value, x => new TradeAmount(x))
            .HasPrecision(18, 8)
            .IsRequired();

        builder.Property(x => x.ProfitLoss).HasPrecision(18, 8).IsRequired();
        builder.Property(x => x.EntryFee).HasPrecision(18, 8).IsRequired();
        builder.Property(x => x.ExitFee).HasPrecision(18, 8).IsRequired();
        builder.Ignore(x => x.CostBasis);
        builder.Ignore(x => x.EntryNotional);
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.TradingSimulationId).IsRequired();

        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.TradingSimulationId);
    }
}