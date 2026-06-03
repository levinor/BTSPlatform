using BTSPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTSPlatform.Infrastructure.Persistence.Configurations;

public sealed class SignalConfiguration : IEntityTypeConfiguration<Signal>
{
    public void Configure(EntityTypeBuilder<Signal> builder)
    {
        builder.ToTable("signals", "bts");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Type).HasConversion<int>().IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(512).IsRequired();
        builder.Property(x => x.Timestamp).IsRequired();
        builder.Property(x => x.TradingSimulationId).IsRequired();

        builder.HasIndex(x => x.Timestamp);
        builder.HasIndex(x => new { x.TradingSimulationId, x.Timestamp });
    }
}