using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTSPlatform.Infrastructure.Persistence.Configurations;

public sealed class TradeConfiguration : IEntityTypeConfiguration<Trade>
{
    public void Configure(EntityTypeBuilder<Trade> builder)
    {
        builder.ToTable("trades", "bts");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Type).HasConversion<int>().IsRequired();
        builder.Property(x => x.Amount)
            .HasConversion(x => x.Value, x => new TradeAmount(x))
            .HasPrecision(18, 8)
            .IsRequired();

        builder.Property(x => x.Price)
            .HasConversion(x => x.Value, x => new Price(x))
            .HasPrecision(18, 8)
            .IsRequired();

        builder.Property(x => x.Fee).HasPrecision(18, 8).IsRequired();
        builder.Property(x => x.Timestamp).IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.TradingSimulationId).IsRequired();

        builder.HasIndex(x => x.Timestamp);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => new { x.TradingSimulationId, x.Timestamp });
    }
}