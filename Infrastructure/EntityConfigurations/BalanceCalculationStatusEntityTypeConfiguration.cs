using CryptoPortfolioTracker.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CryptoPortfolioTracker.Infrastructure.EntityConfigurations;

class BalanceCalculationStatusEntityTypeConfiguration : IEntityTypeConfiguration<BalanceCalculationStatus>
{
    public void Configure(EntityTypeBuilder<BalanceCalculationStatus> configuration)
    {
        configuration.ToTable("BalanceCalculationStatus");

        configuration.HasKey(x => x.CoinId);

        configuration.Property(x => x.CoinId)
            .HasColumnType("INTEGER");

        configuration.Property(x => x.IsDirty)
            .IsRequired();

        configuration.Property(x => x.DirtyFromDate)
            .HasColumnType("TEXT")
            .IsRequired(false);

        configuration.HasOne(x => x.Coin)
            .WithOne()
            .HasForeignKey<BalanceCalculationStatus>(x => x.CoinId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}