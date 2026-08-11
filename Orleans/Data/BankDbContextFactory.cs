using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace OrleansBanking.Data
{
    public class BankDbContextFactory : IDesignTimeDbContextFactory<BankDbContext>
    {
        private readonly IConfiguration _configuration;

        public BankDbContextFactory()
        {
            var configurationBuilder = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.Production.json", optional: true)
                .AddJsonFile("appsettings.json", optional: true);

            _configuration = configurationBuilder.Build();
        }

        public BankDbContext CreateDbContext(string[] args = null)
        {
            var optionsBuilder = new DbContextOptionsBuilder<BankDbContext>();
            var connectionString =
                _configuration.GetConnectionString("BankDatabase")
                ?? @"Server=(localdb)\mssqllocaldb;Database=BankDB;Trusted_Connection=True;MultipleActiveResultSets=true";

            optionsBuilder.UseSqlServer(
                connectionString,
                b => b.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
            );
            optionsBuilder.EnableSensitiveDataLogging();
            optionsBuilder.EnableDetailedErrors();

            return new BankDbContext(optionsBuilder.Options);
        }

        // Helper method for production environments
        public BankDbContext CreateProductionDbContext()
        {
            var optionsBuilder = new DbContextOptionsBuilder<BankDbContext>();
            var connectionString = _configuration.GetConnectionString("BankDatabase");

            if (string.IsNullOrEmpty(connectionString))
            {
                throw new InvalidOperationException(
                    "BankDatabase connection string is not configured in appsettings.Production.json"
                );
            }

            optionsBuilder.UseSqlServer(connectionString);
            return new BankDbContext(optionsBuilder.Options);
        }
    }
}
