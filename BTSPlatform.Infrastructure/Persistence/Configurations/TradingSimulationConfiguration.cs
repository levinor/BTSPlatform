using BTSPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTSPlatform.Infrastructure.Persistence.Configurations;

public sealed class TradingSimulationConfiguration : IEntityTypeConfiguration<TradingSimulation>
{
    public void Configure(EntityTypeBuilder<TradingSimulation> builder)
    {
        builder.ToTable("trading_simulations", "bts");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.InitialCapital).HasPrecision(18, 8).IsRequired();
        builder.Property(x => x.CashBalance).HasPrecision(18, 8).IsRequired();
        builder.Property(x => x.FeesPaid).HasPrecision(18, 8).IsRequired();
        builder.Property(x => x.LastBuyUtc);
        builder.Property<int>(BTSPlatformDbContext.VersionProperty)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Ignore(x => x.OpenPositions);
        builder.Ignore(x => x.OpenQuantity);
        builder.Ignore(x => x.AverageEntryPrice);
        builder.Property(x => x.PreferredExchange).HasMaxLength(32);
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.CreatedUtc).IsRequired();
        builder.Property(x => x.StartedUtc);

        builder.ComplexProperty(x => x.Pair, pair =>
        {
            pair.Property(p => p.BaseAsset)
                .HasColumnName("base_asset")
                .HasMaxLength(16)
                .IsRequired();

            pair.Property(p => p.QuoteAsset)
                .HasColumnName("quote_asset")
                .HasMaxLength(16)
                .IsRequired();
        });

        builder.Metadata.FindNavigation(nameof(TradingSimulation.Trades))!
            .SetField("_trades");
        builder.Metadata.FindNavigation(nameof(TradingSimulation.Trades))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.Metadata.FindNavigation(nameof(TradingSimulation.Positions))!
            .SetField("_positions");
        builder.Metadata.FindNavigation(nameof(TradingSimulation.Positions))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.Metadata.FindNavigation(nameof(TradingSimulation.Predictions))!
            .SetField("_predictions");
        builder.Metadata.FindNavigation(nameof(TradingSimulation.Predictions))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.Metadata.FindNavigation(nameof(TradingSimulation.Signals))!
            .SetField("_signals");
        builder.Metadata.FindNavigation(nameof(TradingSimulation.Signals))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.Metadata.FindNavigation(nameof(TradingSimulation.MarketDataPoints))!
            .SetField("_marketData");
        builder.Metadata.FindNavigation(nameof(TradingSimulation.MarketDataPoints))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(x => x.Trades)
            .WithOne(x => x.TradingSimulation)
            .HasForeignKey(x => x.TradingSimulationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Positions)
            .WithOne(x => x.TradingSimulation)
            .HasForeignKey(x => x.TradingSimulationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Predictions)
            .WithOne(x => x.TradingSimulation)
            .HasForeignKey(x => x.TradingSimulationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Signals)
            .WithOne(x => x.TradingSimulation)
            .HasForeignKey(x => x.TradingSimulationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.MarketDataPoints)
            .WithOne(x => x.TradingSimulation)
            .HasForeignKey(x => x.TradingSimulationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.CreatedUtc);
        builder.HasIndex(x => x.Status);
    }
}