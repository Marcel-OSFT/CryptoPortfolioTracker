using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CryptoPortfolioTracker.Infrastructure;

public class PortfolioContextDesignTimeFactory : IDesignTimeDbContextFactory<PortfolioContext>
{
    public PortfolioContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<PortfolioContext>();

        optionsBuilder.UseSqlite("Data Source=DesignTime.db");

        return new PortfolioContext(optionsBuilder.Options);
    }
}