using CryptoPortfolioTracker.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CryptoPortfolioTracker.Infrastructure.EntityConfigurations;

class BalanceSnapshotEntityTypeConfiguration : IEntityTypeConfiguration<BalanceSnapshot>
{
    public void Configure(EntityTypeBuilder<BalanceSnapshot> configuration)
    {
        configuration.ToTable("BalanceSnapshots");

        configuration.HasKey(x => x.Id);

        configuration.Property(x => x.Id)
            .ValueGeneratedOnAdd()
            .HasColumnType("INTEGER");

        configuration.Property(x => x.SnapshotDate)
            .HasColumnType("TEXT")
            .IsRequired();

        configuration.Property(x => x.AccountId)
            .IsRequired();

        configuration.Property(x => x.CoinId)
            .IsRequired();

        configuration.Property(x => x.Balance)
            .IsRequired();

        configuration.HasIndex(x => new
        {
            x.SnapshotDate,
            x.AccountId,
            x.CoinId
        })
        .IsUnique();

        configuration.HasOne(x => x.Account)
            .WithMany()
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Cascade);

        configuration.HasOne(x => x.Coin)
            .WithMany()
            .HasForeignKey(x => x.CoinId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}