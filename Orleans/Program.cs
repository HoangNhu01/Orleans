using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Orleans.Configuration;
using OrleansBanking.Data;
using OrleansBanking.Grains;
using Scalar.AspNetCore;

namespace Orleans
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.

            builder.Services.AddControllers();
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddOpenApi();

            // Configure DbContext Factory for SQLite
            builder.Services.AddDbContextFactory<BankDbContext>(options =>
                options.UseSqlite("Data Source=bank.db")
            );
            
            // Configure Orleans
            builder.Host.UseOrleans(siloBuilder =>
            {
                siloBuilder.Configure<GrainCollectionOptions>(options =>
                {
                    // Enable memory-based activation shedding
                    // Kích hoạt tính năng tự động dọn dẹp
                    options.EnableActivationSheddingOnMemoryPressure = true;

                    // Memory usage percentage (0-100) at which grain collection triggers
                    // Ngưỡng cảnh báo bộ nhớ (Trigger)
                    options.MemoryUsageLimitPercentage = 80; // default: 80

                    // Target memory usage percentage to reach after collection
                    // Mục tiêu bộ nhớ cần đạt được sau khi dọn dẹp
                    options.MemoryUsageTargetPercentage = 75; // default: 75

                    // How often to poll memory usage
                    // Tần suất kiểm tra bộ nhớ
                    options.MemoryUsagePollingPeriod = TimeSpan.FromSeconds(5); // default: 5s

                    // How often to run grain collection
                    // Tần suất chạy dọn dẹp grain
                    options.CollectionQuantum = TimeSpan.FromMinutes(5); // default: 5m

                    // How long to wait for a grain to deactivate before forcing it
                    // Thời gian chờ grain trước khi ép buộc hủy kích hoạt
                    options.ActivationTimeout = TimeSpan.FromMinutes(5);

                    // How long to keep a grain in memory after it has been deactivated
                    // Thời gian giữ grain trong bộ nhớ sau khi đã hủy kích hoạt
                    options.CollectionAge = TimeSpan.FromMinutes(5);

                });
                siloBuilder.UseLocalhostClustering().Configure<ClusterOptions>(options =>
                {
                    options.ClusterId = "orleans-cluster";
                    options.ServiceId = "OrleansBankingService";
                });
#pragma warning disable ORLEANSEXP002 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
                siloBuilder.AddActivationRebalancer(); // Add activation rebalancer for better load distribution
#pragma warning restore ORLEANSEXP002 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
                siloBuilder.AddAdoNetGrainStorageAsDefault();
                // Configure AdoNet Storage for Grain state (SQLite)
                siloBuilder.AddAdoNetGrainStorage("orleans-storage", options =>
                {
                    options.ConnectionString = "Data Source=orleans-persistence.db";
                    options.Invariant = "Microsoft.Data.Sqlite";
                });
            });

            var app = builder.Build();

            // Ensure EF Core database for transactions/audit logs
            using (var scope = app.Services.CreateScope())
            {
                var dbContextFactory = scope.ServiceProvider.GetRequiredService<
                    IDbContextFactory<BankDbContext>
                >();
                using var dbContext = dbContextFactory.CreateDbContext();
                dbContext.Database.EnsureCreated();
            }

            // Orleans storage will be initialized automatically by Orleans

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
                app.MapScalarApiReference();
            }

            app.UseHttpsRedirection();

            app.UseAuthorization();

            // Banking API Endpoints
            app.MapPost(
                    "/api/bank/deposit",
                    async (IClusterClient clusterClient, string accountId, decimal amount) =>
                    {
                        if (amount <= 0)
                            return Results.BadRequest("Số tiền phải lớn hơn 0");

                        var grain = clusterClient.GetGrain<IBankAccountGrain>(accountId);
                        await grain.Deposit(amount);
                        var balance = await grain.GetBalance();
                        return Results.Ok(
                            new
                            {
                                AccountId = accountId,
                                Amount = amount,
                                NewBalance = balance,
                            }
                        );
                    }
                )
                .WithName("Deposit")
                .WithSummary("Nạp tiền vào tài khoản");

            app.MapPost(
                    "/api/bank/withdraw",
                    async (IClusterClient clusterClient, string accountId, decimal amount) =>
                    {
                        if (amount <= 0)
                            return Results.BadRequest("Số tiền phải lớn hơn 0");

                        var grain = clusterClient.GetGrain<IBankAccountGrain>(accountId);
                        try
                        {
                            await grain.Withdraw(amount);
                            var balance = await grain.GetBalance();
                            return Results.Ok(
                                new
                                {
                                    AccountId = accountId,
                                    Amount = amount,
                                    NewBalance = balance,
                                }
                            );
                        }
                        catch (InvalidOperationException ex)
                        {
                            return Results.BadRequest(ex.Message);
                        }
                    }
                )
                .WithName("Withdraw")
                .WithSummary("Rút tiền từ tài khoản");

            app.MapPost(
                    "/api/bank/transfer",
                    async (
                        IClusterClient clusterClient,
                        string fromAccountId,
                        string toAccountId,
                        decimal amount
                    ) =>
                    {
                        if (amount <= 0)
                            return Results.BadRequest("Số tiền phải lớn hơn 0");

                        var fromGrain = clusterClient.GetGrain<IBankAccountGrain>(fromAccountId);

                        try
                        {
                            await fromGrain.TransferTo(toAccountId, amount);
                            var fromBalance = await fromGrain.GetBalance();
                            return Results.Ok(
                                new
                                {
                                    FromAccountId = fromAccountId,
                                    ToAccountId = toAccountId,
                                    Amount = amount,
                                    FromBalance = fromBalance,
                                }
                            );
                        }
                        catch (InvalidOperationException ex)
                        {
                            return Results.BadRequest($"Chuyển tiền thất bại: {ex.Message}");
                        }
                    }
                )
                .WithName("Transfer")
                .WithSummary("Chuyển tiền giữa các tài khoản");

            app.MapGet(
                    "/api/bank/balance/{accountId}",
                    async (IClusterClient clusterClient, string accountId) =>
                    {
                        var grain = clusterClient.GetGrain<IBankAccountGrain>(accountId);
                        var balance = await grain.GetBalance();
                        return Results.Ok(new { AccountId = accountId, Balance = balance });
                    }
                )
                .WithName("GetBalance")
                .WithSummary("Kiểm tra số dư tài khoản");

            app.MapControllers();

            app.Run();
        }
    }
}
