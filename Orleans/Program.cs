using Microsoft.Data.SqlClient;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Newtonsoft.Json.Linq;
using Orleans.Configuration;
using Orleans.Hosting;
using OrleansBanking.Data;
using OrleansBanking.Grains;
using Scalar.AspNetCore;
using Serilog;

namespace Orleans
{
    public partial class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var isProduction = builder.Environment.IsProduction();
            var isDevelopment = builder.Environment.IsDevelopment();

            // Configure Serilog
            ConfigureLogging(builder, isProduction);

            // Add core services
            builder.Services.AddControllers();
            builder.Services.AddOpenApi();

            // Configure database based on environment
            ConfigureDatabase(builder, isDevelopment);

            ConfigureProductionOrleansAsync(builder).GetAwaiter().GetResult();

            var app = builder.Build();

            // Initialize databases
            //InitializeDatabases(app, isDevelopment);

            // Configure HTTP pipeline
            ConfigurePipeline(app, isDevelopment);

            // Map API endpoints
            MapBankingEndpoints(app);

            app.MapControllers();
            app.Run();
        }

        #region Logging Configuration

        /// <summary>
        /// Cấu hình Serilog cho môi trường Production.
        /// Production: ghi log ra Console + File (rolling daily, giữ 30 file).
        /// Development: dùng logging mặc định của ASP.NET Core.
        /// </summary>
        private static void ConfigureLogging(WebApplicationBuilder builder, bool isProduction)
        {
            if (isProduction)
            {
                // Khởi tạo Serilog với các enricher và sink
                Log.Logger = new LoggerConfiguration()
                    // Đọc cấu hình logging từ appsettings.json (section "Serilog")
                    .ReadFrom.Configuration(builder.Configuration)
                    // Thêm LogContext vào mỗi log event (cho phép dùng LogContext.PushProperty)
                    .Enrich.FromLogContext()
                    // Thêm tên môi trường (Production/Staging/...)
                    .Enrich.WithEnvironmentName()
                    // Thêm ThreadId để debug các vấn đề đa luồng
                    .Enrich.WithThreadId()
                    // Ghi log ra Console với format ngắn gọn
                    .WriteTo.Console(
                        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}"
                    )
                    // Ghi log ra File, rolling theo ngày, giữ tối đa 30 file
                    .WriteTo.File(
                        // Đường dẫn file: logs/orleans-banking-YYYYMMDD.txt
                        "logs/orleans-banking-.txt",
                        // Tạo file mới mỗi ngày
                        rollingInterval: RollingInterval.Day,
                        // Số file log cũ được giữ lại (tự xóa file cũ hơn)
                        retainedFileCountLimit: 30,
                        // Format chi tiết cho file log
                        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}"
                    )
                    .CreateLogger();

                // Thay thế logger mặc định bằng Serilog
                builder.Host.UseSerilog();
            }
        }

        #endregion

        #region Database Configuration

        /// <summary>
        /// Cấu hình Entity Framework Core với SQL Server.
        /// Sử dụng DbContextFactory để tạo DbContext mới cho mỗi request
        /// (tối ưu cho môi trường multi-thread như Orleans grains).
        /// </summary>
        private static void ConfigureDatabase(WebApplicationBuilder builder, bool isDevelopment)
        {
            // Lấy connection string cho BankDatabase từ cấu hình
            var bankConnectionString =
                builder.Configuration.GetConnectionString("BankDatabase")
                ?? throw new InvalidOperationException(
                    "BankDatabase connection string not configured"
                );

            // Lấy connection string cho OrleansDatabase từ cấu hình
            var orleansConnectionString =
                builder.Configuration.GetConnectionString("OrleansDatabase")
                ?? throw new InvalidOperationException(
                    "OrleansDatabase connection string not configured"
                );

            // 1. Đăng ký DbContextFactory<BankDbContext> với DI container
            // IDbContextFactory<T> cho phép tạo nhiều DbContext instances,
            // phù hợp với Orleans grains vốn chạy đa luồng
            builder.Services.AddDbContextFactory<BankDbContext>(options =>
            {
                options.UseSqlServer(
                    bankConnectionString,
                    sqlOptions =>
                    {
                        // Bật retry on failure: tự động thử lại khi gặp lỗi transient
                        // (ví dụ: timeout, deadlock, connection drop)
                        sqlOptions.EnableRetryOnFailure(
                            maxRetryCount: 5, // Thử lại tối đa 5 lần
                            maxRetryDelay: TimeSpan.FromSeconds(30), // Đợi tối đa 30 giây giữa các lần thử
                            errorNumbersToAdd: null // Sử dụng danh sách lỗi mặc định
                        );
                        // Tách query thành nhiều query riêng biệt (tốt cho LEFT JOIN/FROM)
                        sqlOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                        // Timeout cho mỗi command SQL (60 giây)
                        sqlOptions.CommandTimeout(60);
                    }
                );

                // Chỉ bật logging chi tiết trong Development
                // KHÔNG bật trong Production vì lý do bảo mật và hiệu năng
                if (isDevelopment)
                {
                    // Log dữ liệu nhạy cảm (parameter values) - CHỈ dùng dev
                    options.EnableSensitiveDataLogging();
                    // Log chi tiết lỗi database
                    options.EnableDetailedErrors();
                }
            });

            // 2. Đăng ký DbContextFactory<OrleansDbContext> với DI container
            // Sử dụng EF Core để quản lý các bảng Orleans
            // (Membership, Storage, Reminders, QueryResults)
            builder.Services.AddDbContextFactory<OrleansDbContext>(options =>
            {
                options.UseSqlServer(
                    orleansConnectionString,
                    sqlOptions =>
                    {
                        sqlOptions.EnableRetryOnFailure(
                            maxRetryCount: 3,
                            maxRetryDelay: TimeSpan.FromSeconds(15),
                            errorNumbersToAdd: null
                        );
                        sqlOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                        sqlOptions.CommandTimeout(60);
                    }
                );

                if (isDevelopment)
                {
                    options.EnableSensitiveDataLogging();
                    options.EnableDetailedErrors();
                }
            });

            // ===========================================================
            // 3. HEALTH CHECKS - Kiểm tra kết nối SQL Server cho Orleans DB
            // ===========================================================
            // Thêm health check cho Orleans database, gắn tag "ready" và "live"
            // để các endpoint /health/ready và /health/live phản ánh trạng thái DB.
            builder.Services.AddHealthChecks()
                .AddSqlServer(
                    connectionString: orleansConnectionString,
                    healthQuery: "SELECT 1",
                    name: "OrleansDb",
                    failureStatus: HealthStatus.Unhealthy,
                    tags: new[] { "ready", "live" }
                );

            // 4. (Optional) Nếu muốn health check cho BankDatabase cũng có thể thêm tương tự
            // builder.Services.AddHealthChecks().AddSqlServer(bankConnectionString, name:"BankDb", tags:new[]{"ready","live"});

        }

        /// <summary>
        /// Khởi tạo database khi ứng dụng khởi động.
        /// Development: dùng EnsureCreated() - tự động tạo schema từ entities.
        /// Production: dùng Migrate() - áp dụng EF Core migrations.
        /// </summary>
        private static void InitializeDatabases(WebApplication app, bool isDevelopment)
        {
            // Tạo scope mới để resolve scoped services
            using var scope = app.Services.CreateScope();
            // EF Core sẽ tự tạo database Orleans nếu chưa tồn tại,
            // dựa trên các entity đã map trong OrleansDbContext.
            var orleansDbContextFactory = scope.ServiceProvider.GetRequiredService<
                IDbContextFactory<OrleansDbContext>
            >();
            using var orleansContext = orleansDbContextFactory.CreateDbContext();
            if (isDevelopment)
            {
                DropOrleansTablesIfSchemaMismatch(orleansContext);
                orleansContext.Database.EnsureCreated();
                EnsureOrleansMembershipVersionTable(orleansContext);
                Log.Information("Orleans database created/verified");
            }
            else
            {
                try
                {
                    DropOrleansTablesIfSchemaMismatch(orleansContext);
                    orleansContext.Database.Migrate();
                    EnsureOrleansMembershipVersionTable(orleansContext);
                    Log.Information("Orleans database migrated successfully");
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Failed to migrate Orleans database");
                    throw;
                }
            }

            // Seed Orleans ADO.NET query definitions (idempotent).
            // Orleans loads these from OrleansQuery at startup; missing rows
            // cause "Not all required queries found" ArgumentException.
            SeedOrleansQueries(orleansContext);
        }

        /// <summary>
        /// Inserts the canonical Orleans ADO.NET query definitions into the
        /// OrleansQuery table. Uses MERGE so the operation is idempotent and
        /// safe to run on every startup. Required by Orleans.Clustering.AdoNet
        /// and Orleans.Persistence.AdoNet at runtime.
        /// </summary>
        private static void SeedOrleansQueries(OrleansDbContext orleansContext)
        {
            // Clustering / Membership
            UpsertQuery(orleansContext, "InsertMembershipVersionKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                UPDATE OrleansMembershipVersionTable SET Timestamp = GETUTCDATE(), Version = Version + 1
                    WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;
                INSERT INTO OrleansMembershipVersionTable (DeploymentId, Timestamp, Version)
                SELECT @DeploymentId, GETUTCDATE(), 1
                    WHERE NOT EXISTS (SELECT 1 FROM OrleansMembershipVersionTable
                        WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL);
                SELECT @@ROWCOUNT;
                COMMIT TRANSACTION;");

            UpsertQuery(orleansContext, "UpdateIAmAlivetimeKey", @"
                UPDATE OrleansMembershipTable SET IAmAliveTime = @IAmAliveTime
                    WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
                      AND Address = @Address AND @Address IS NOT NULL
                      AND Port = @Port AND @Port IS NOT NULL
                      AND Generation = @Generation AND @Generation IS NOT NULL;
                SELECT @@ROWCOUNT;");

            UpsertQuery(orleansContext, "InsertMembershipKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                INSERT INTO OrleansMembershipTable (DeploymentId, Address, Port, Generation, SiloName, HostName, Role, Status, ProxyPort, SuspectTimes, StartTime, IAmAliveTime, Version)
                VALUES (@DeploymentId, @Address, @Port, @Generation, @SiloName, @HostName, @Role, @Status, @ProxyPort, @SuspectTimes, @StartTime, @IAmAliveTime, @Version);
                UPDATE OrleansMembershipVersionTable SET Timestamp = GETUTCDATE(), Version = Version + 1
                    WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
                      AND Version = @Version AND @Version IS NOT NULL
                      AND @@ROWCOUNT > 0;
                SET @ROWCOUNT = @@ROWCOUNT;
                IF @ROWCOUNT = 0 ROLLBACK TRANSACTION ELSE COMMIT TRANSACTION
                SELECT @ROWCOUNT;");

            UpsertQuery(orleansContext, "UpdateMembershipKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                UPDATE OrleansMembershipVersionTable SET Timestamp = GETUTCDATE(), Version = Version + 1
                    WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
                      AND Version = @Version AND @Version IS NOT NULL;
                UPDATE OrleansMembershipTable SET Status = @Status, SuspectTimes = @SuspectTimes, IAmAliveTime = @IAmAliveTime
                    WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
                      AND Address = @Address AND @Address IS NOT NULL
                      AND Port = @Port AND @Port IS NOT NULL
                      AND Generation = @Generation AND @Generation IS NOT NULL
                      AND @@ROWCOUNT > 0;
                SELECT @@ROWCOUNT;
                COMMIT TRANSACTION;");

            UpsertQuery(orleansContext, "GatewaysQueryKey", @"
                SELECT Address, ProxyPort, Generation
                FROM OrleansMembershipTable
                WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
                  AND Status = @Status AND @Status IS NOT NULL
                  AND ProxyPort > 0;");

            UpsertQuery(orleansContext, "MembershipReadRowKey", @"
                SELECT v.DeploymentId, m.Address, m.Port, m.Generation, m.SiloName, m.HostName, m.Status, m.ProxyPort, m.SuspectTimes, m.StartTime, m.IAmAliveTime, v.Version
                FROM OrleansMembershipVersionTable v
                LEFT OUTER JOIN OrleansMembershipTable m ON v.DeploymentId = m.DeploymentId
                    AND Address = @Address AND @Address IS NOT NULL
                    AND Port = @Port AND @Port IS NOT NULL
                    AND Generation = @Generation AND @Generation IS NOT NULL
                WHERE v.DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;");

            UpsertQuery(orleansContext, "MembershipReadAllKey", @"
                SELECT v.DeploymentId, m.Address, m.Port, m.Generation, m.SiloName, m.HostName, m.Status, m.ProxyPort, m.SuspectTimes, m.StartTime, m.IAmAliveTime, v.Version
                FROM OrleansMembershipVersionTable v
                LEFT OUTER JOIN OrleansMembershipTable m ON v.DeploymentId = m.DeploymentId
                WHERE v.DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;");

            UpsertQuery(orleansContext, "DeleteMembershipTableEntriesKey", @"
                DELETE FROM OrleansMembershipTable WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;
                DELETE FROM OrleansMembershipVersionTable WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL;");

            UpsertQuery(orleansContext, "CleanupDefunctSiloEntriesKey", @"
                DELETE FROM OrleansMembershipTable
                WHERE DeploymentId = @DeploymentId AND @DeploymentId IS NOT NULL
                  AND IAmAliveTime < @IAmAliveTime AND @IAmAliveTime IS NOT NULL;");

            // Persistence / Storage
            UpsertQuery(orleansContext, "WriteToStorageKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                INSERT INTO OrleansStorage (grainId, grainType, grainStateEtag, payload, version, insertedOn, modifiedOn)
                VALUES (@grainId, @grainType, @grainStateEtag, @payload, 0, GETUTCDATE(), GETUTCDATE());
                SELECT @@ROWCOUNT;
                COMMIT TRANSACTION;");

            UpsertQuery(orleansContext, "ReadFromStorageKey", @"
                SELECT grainId, grainType, grainStateEtag, payload, version, insertedOn, modifiedOn
                FROM OrleansStorage
                WHERE grainId = @grainId AND @grainId IS NOT NULL
                  AND grainType = @grainType AND @grainType IS NOT NULL;");

            UpsertQuery(orleansContext, "ClearStorageKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                DELETE FROM OrleansStorage
                WHERE grainId = @grainId AND @grainId IS NOT NULL
                  AND grainType = @grainType AND @grainType IS NOT NULL
                  AND grainStateEtag = @grainStateEtag AND @grainStateEtag IS NOT NULL;
                SELECT @@ROWCOUNT;
                COMMIT TRANSACTION;");

            UpsertQuery(orleansContext, "UpdateStorageKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                UPDATE OrleansStorage SET grainStateEtag = @grainStateEtag, payload = @payload, version = version + 1, modifiedOn = GETUTCDATE()
                WHERE grainId = @grainId AND @grainId IS NOT NULL
                  AND grainType = @grainType AND @grainType IS NOT NULL
                  AND grainStateEtag = @etag AND @etag IS NOT NULL;
                SELECT @@ROWCOUNT;
                COMMIT TRANSACTION;");

            // Reminders
            UpsertQuery(orleansContext, "ReadReminderRowsKey", @"
                SELECT ReminderName, StartTime, Period, GrainHash, Version
                FROM OrleansRemindersTable
                WHERE ServiceId = @ServiceId AND @ServiceId IS NOT NULL
                  AND GrainId = @GrainId AND @GrainId IS NOT NULL;");

            UpsertQuery(orleansContext, "ReadRangeRemindersKey", @"
                SELECT ReminderName, StartTime, Period, GrainHash, Version
                FROM OrleansRemindersTable
                WHERE ServiceId = @ServiceId AND @ServiceId IS NOT NULL
                  AND StartTime <= @BeginTime AND @BeginTime IS NOT NULL
                  AND StartTime > @EndTime AND @EndTime IS NOT NULL;");

            UpsertQuery(orleansContext, "ReadReminderKey", @"
                SELECT ReminderName, StartTime, Period, GrainHash, Version
                FROM OrleansRemindersTable
                WHERE ServiceId = @ServiceId AND @ServiceId IS NOT NULL
                  AND GrainId = @GrainId AND @GrainId IS NOT NULL
                  AND ReminderName = @ReminderName AND @ReminderName IS NOT NULL;");

            UpsertQuery(orleansContext, "UpsertReminderRowKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                UPDATE OrleansRemindersTable SET StartTime = @StartTime, Period = @Period, GrainHash = @GrainHash, Version = Version + 1
                WHERE ServiceId = @ServiceId AND @ServiceId IS NOT NULL
                  AND GrainId = @GrainId AND @GrainId IS NOT NULL
                  AND ReminderName = @ReminderName AND @ReminderName IS NOT NULL;
                INSERT INTO OrleansRemindersTable (ServiceId, GrainId, ReminderName, StartTime, Period, GrainHash, Version)
                SELECT @ServiceId, @GrainId, @ReminderName, @StartTime, @Period, @GrainHash, 1
                WHERE NOT EXISTS (SELECT 1 FROM OrleansRemindersTable
                    WHERE ServiceId = @ServiceId AND @ServiceId IS NOT NULL
                      AND GrainId = @GrainId AND @GrainId IS NOT NULL
                      AND ReminderName = @ReminderName AND @ReminderName IS NOT NULL);
                SELECT @@ROWCOUNT;
                COMMIT TRANSACTION;");

            UpsertQuery(orleansContext, "DeleteReminderRowKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                DELETE FROM OrleansRemindersTable
                WHERE ServiceId = @ServiceId AND @ServiceId IS NOT NULL
                  AND GrainId = @GrainId AND @GrainId IS NOT NULL
                  AND ReminderName = @ReminderName AND @ReminderName IS NOT NULL;
                SELECT @@ROWCOUNT;
                COMMIT TRANSACTION;");

            UpsertQuery(orleansContext, "DeleteReminderRowsKey", @"
                SET XACT_ABORT, NOCOUNT ON;
                BEGIN TRANSACTION;
                DELETE FROM OrleansRemindersTable
                WHERE ServiceId = @ServiceId AND @ServiceId IS NOT NULL
                  AND GrainId = @GrainId AND @GrainId IS NOT NULL;
                SELECT @@ROWCOUNT;
                COMMIT TRANSACTION;");

            orleansContext.SaveChanges();
            Log.Information("OrleansQuery table seeded with required queries");
        }

        /// <summary>
        /// Idempotent upsert helper: adds or updates a row in OrleansQuery.
        /// </summary>
        private static void UpsertQuery(OrleansDbContext ctx, string key, string text)
        {
            var existing = ctx.Queries.Local.FirstOrDefault(q => q.QueryKey == key)
                           ?? ctx.Queries.FirstOrDefault(q => q.QueryKey == key);
            if (existing is null)
            {
                ctx.Queries.Add(new OrleansQuery { QueryKey = key, QueryText = text });
            }
            else
            {
                existing.QueryText = text;
            }
        }

        /// <summary>
        /// Checks if existing Orleans tables have the expected schema.
        /// If columns are missing or table names don't match, drops the tables
        /// so EnsureCreated/Migrate can recreate them with the correct schema.
        /// This handles schema drift during development (e.g., EF created tables
        /// with DbSet property names instead of explicit ToTable names).
        /// </summary>
        private static void DropOrleansTablesIfSchemaMismatch(OrleansDbContext ctx)
        {
            try
            {
                // Check if the correctly-named table exists
                var hasCorrectMembershipTable = ctx.Database.ExecuteSqlRaw(@"
                    SELECT CASE WHEN OBJECT_ID(N'[OrleansMembershipTable]', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
                var hasCorrectStorageTable = ctx.Database.ExecuteSqlRaw(@"
                    SELECT CASE WHEN OBJECT_ID(N'[OrleansStorage]', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
                var hasCorrectRemindersTable = ctx.Database.ExecuteSqlRaw(@"
                    SELECT CASE WHEN OBJECT_ID(N'[OrleansRemindersTable]', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;

                // Also check for incorrectly-named tables (created by EF via DbSet property name)
                var hasOldMembershipsTable = ctx.Database.ExecuteSqlRaw(@"
                    SELECT CASE WHEN OBJECT_ID(N'[Memberships]', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
                var hasOldStoragesTable = ctx.Database.ExecuteSqlRaw(@"
                    SELECT CASE WHEN OBJECT_ID(N'[Storages]', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
                var hasOldRemindersTable = ctx.Database.ExecuteSqlRaw(@"
                    SELECT CASE WHEN OBJECT_ID(N'[Reminders]', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;

                // If old tables exist but correct ones don't, we need to recreate
                if (hasOldMembershipsTable || hasOldStoragesTable || hasOldRemindersTable)
                {
                    Log.Warning("Detected incorrectly-named Orleans tables. Dropping and recreating...");

                    // Drop tables that reference others first (queries reference membership/storage)
                    var tablesToDrop = new List<string>();
                    if (hasOldMembershipsTable) tablesToDrop.Add("Memberships");
                    if (hasOldStoragesTable) tablesToDrop.Add("Storages");
                    if (hasOldRemindersTable) tablesToDrop.Add("Reminders");

                    // Also drop dependent tables
                    if (hasOldMembershipsTable || hasOldStoragesTable || hasOldRemindersTable)
                    {
                        // Drop OrleansQuery, OrleansQueryResults too for a clean slate
                        ctx.Database.ExecuteSqlRaw(@"
                            IF OBJECT_ID(N'[OrleansQueryResults]', 'U') IS NOT NULL DROP TABLE [OrleansQueryResults];
                            IF OBJECT_ID(N'[OrleansQuery]', 'U') IS NOT NULL DROP TABLE [OrleansQuery];");
                    }

                    foreach (var table in tablesToDrop)
                    {
                        ctx.Database.ExecuteSqlRaw($"DROP TABLE [{table}]");
                    }
                }

                // Also check if correct table exists but is missing required columns (Status, ProxyPort, SuspectTimes)
                if (hasCorrectMembershipTable)
                {
                    var hasStatusColumn = ctx.Database.ExecuteSqlRaw(@"
                        SELECT CASE WHEN COL_LENGTH('[OrleansMembershipTable]', 'Status') IS NOT NULL THEN 1 ELSE 0 END") == 1;
                    var hasProxyPortColumn = ctx.Database.ExecuteSqlRaw(@"
                        SELECT CASE WHEN COL_LENGTH('[OrleansMembershipTable]', 'ProxyPort') IS NOT NULL THEN 1 ELSE 0 END") == 1;
                    var hasSuspectTimesColumn = ctx.Database.ExecuteSqlRaw(@"
                        SELECT CASE WHEN COL_LENGTH('[OrleansMembershipTable]', 'SuspectTimes') IS NOT NULL THEN 1 ELSE 0 END") == 1;

                    if (!hasStatusColumn || !hasProxyPortColumn || !hasSuspectTimesColumn)
                    {
                        Log.Warning("OrleansMembershipTable is missing required columns. Dropping and recreating...");
                        ctx.Database.ExecuteSqlRaw(@"
                            IF OBJECT_ID(N'[OrleansQueryResults]', 'U') IS NOT NULL DROP TABLE [OrleansQueryResults];
                            IF OBJECT_ID(N'[OrleansQuery]', 'U') IS NOT NULL DROP TABLE [OrleansQuery];
                            IF OBJECT_ID(N'[OrleansRemindersTable]', 'U') IS NOT NULL DROP TABLE [OrleansRemindersTable];
                            IF OBJECT_ID(N'[OrleansStorage]', 'U') IS NOT NULL DROP TABLE [OrleansStorage];
                            IF OBJECT_ID(N'[OrleansMembershipTable]', 'U') IS NOT NULL DROP TABLE [OrleansMembershipTable];");
                        // Also drop the version table so it's recreated fresh
                        ctx.Database.ExecuteSqlRaw(@"
                            IF OBJECT_ID(N'[OrleansMembershipVersionTable]', 'U') IS NOT NULL DROP TABLE [OrleansMembershipVersionTable];");
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Error checking/dropping Orleans tables. Continuing with EnsureCreated...");
            }
        }

        /// <summary>
        /// Ensures OrleansMembershipVersionTable exists. Required by clustering
        /// queries (InsertMembershipVersionKey, UpdateMembershipKey, ...). EF Core
        /// can't manage this table because it isn't mapped as an entity.
        /// </summary>
        private static void EnsureOrleansMembershipVersionTable(OrleansDbContext ctx)
        {
            ctx.Database.ExecuteSqlRaw(@"
                IF OBJECT_ID(N'[OrleansMembershipVersionTable]', 'U') IS NULL
                CREATE TABLE OrleansMembershipVersionTable
                (
                    DeploymentId NVARCHAR(150) NOT NULL,
                    Timestamp    DATETIME2     NOT NULL,
                    Version      INT           NOT NULL,
                    CONSTRAINT PK_OrleansMembershipVersionTable PRIMARY KEY (DeploymentId)
                );");
        }

        #endregion

        #region Orleans Configuration - Production

        /// <summary>
        /// Cấu hình Orleans cho môi trường Production.
        /// Bao gồm: clustering, grain persistence, memory management, và load balancing.
        /// </summary>
        private static async Task ConfigureProductionOrleansAsync(WebApplicationBuilder builder)
        {
            // Đọc cấu hình Orleans từ appsettings.json (section "Orleans")
            var orleansConfig = builder.Configuration.GetSection("Orleans");

            // Lấy connection string cho Orleans database (clustering + storage)
            // Nếu không có sẽ throw exception ngay khi khởi động
            var connectionString =
                builder.Configuration.GetConnectionString("OrleansDatabase")
                ?? throw new InvalidOperationException(
                    "OrleansDatabase connection string not configured"
                );

            // Ensure the Orleans schema (tables) exists before the silo starts.
            // This creates all required tables (Membership, Storage, Reminders, Query, etc.)
            // using EF Core's EnsureCreated. We drop tables first if the column
            // schema doesn't match what Orleans ADO.NET expects (e.g., table name,
            // Status, ProxyPort, SuspectTimes columns).
            //
            // Kiểm tra kết nối SQL Server trước khi tạo schema.
            // Nếu không kết nối được, log lỗi chi tiết để dễ debug
            // thay vì để Orleans báo lỗi mơ hồ "failed after 17 attempts"
            // Thêm retry logic với exponential backoff để chịu lỗi mạng tạm thời.
            const int maxRetries = 5;
            const int baseDelayMs = 1000;

            bool connectionVerified = false;
            SqlException lastSqlException = null;

            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    using (var testConnection = new SqlConnection(connectionString))
                    {
                        testConnection.Open();
                        using var pingCommand = new SqlCommand("SELECT 1", testConnection);
                        pingCommand.ExecuteScalar();
                        Console.WriteLine(
                            $"[Orleans Startup] ✓ SQL Server connectivity verified (attempt {attempt}/{maxRetries}): {testConnection.ServerVersion}"
                        );
                        connectionVerified = true;
                        lastSqlException = null;
                        break;
                    }
                }
                catch (SqlException sqlEx)
                {
                    lastSqlException = sqlEx;
                    Console.Error.WriteLine(
                        $"[Orleans Startup] ✗ SQL connection attempt {attempt}/{maxRetries} failed: {sqlEx.Message}"
                    );

                    if (attempt < maxRetries)
                    {
                        int delayMs = baseDelayMs * (int)Math.Pow(2, attempt - 1);
                        Console.Error.WriteLine(
                            $"[Orleans Startup] Retrying in {delayMs}ms..."
                        );
                        await Task.Delay(delayMs);
                    }
                    else
                    {
                        Console.Error.WriteLine(
                            $"[Orleans Startup] ✗ All {maxRetries} connection attempts failed. "
                                + "Orleans silo will still try to connect but may fail to join cluster."
                        );
                    }
                }
            }

            // Log hướng dẫn nếu kết nối thất bại
            if (!connectionVerified && lastSqlException != null)
            {
                Console.Error.WriteLine(
                    $"[Orleans Startup] Connection string used (without password): "
                        + connectionString.Split(';').FirstOrDefault(s => s.StartsWith("Data Source", StringComparison.OrdinalIgnoreCase))
                );
                Console.Error.WriteLine(
                    $"[Orleans Startup] Hãy kiểm tra: (1) SQL Server đã chạy chưa? "
                        + "(2) Port có mở không? "
                        + "(3) Firewall có chặn không? "
                        + "(4) User/password đúng chưa? "
                        + "(5) Database Orleans có quyền truy cập chưa?"
                );
                Console.Error.WriteLine(
                    $"[Orleans Startup] Orleans sẽ cố gắng retry khi ghi membership, nhưng nếu vẫn lỗi "
                        + "sẽ báo 'failed to update status to Joining'."
                );
            }

            var schemaOptionsBuilder = new DbContextOptionsBuilder<OrleansDbContext>();
            schemaOptionsBuilder.UseSqlServer(connectionString);

            // Retry schema creation to handle transient SQL failures (e.g., connection drops)
            bool schemaCreated = false;
            for (int schemaAttempt = 1; schemaAttempt <= 3 && !schemaCreated; schemaAttempt++)
            {
                try
                {
                    using (var schemaContext = new OrleansDbContext(schemaOptionsBuilder.Options))
                    {
                        Console.WriteLine($"[Orleans Startup] Creating Orleans tables (attempt {schemaAttempt}/3)...");
                        DropOrleansTablesIfSchemaMismatch(schemaContext);
                        schemaContext.Database.EnsureCreated();
                        EnsureOrleansMembershipVersionTable(schemaContext);
                        SeedOrleansQueries(schemaContext);
                        Console.WriteLine($"[Orleans Startup] ✓ Orleans tables created successfully.");
                        schemaCreated = true;
                    }
                }
                catch (Exception schemaEx)
                {
                    Console.Error.WriteLine(
                        $"[Orleans Startup] ✗ Failed to create Orleans tables (attempt {schemaAttempt}/3): {schemaEx.Message}"
                    );
                    if (schemaAttempt == 3)
                    {
                        Console.Error.WriteLine(
                            "[Orleans Startup] All table‑creation attempts failed. Orleans may fail to join cluster."
                        );
                        // Don't throw – let Orleans retry when it attempts membership operations.
                    }
                    else
                    {
                        await Task.Delay(2000 * schemaAttempt);
                    }
                }
            }

            // ============================================================
            // Final startup validation: verify the membership table is queryable
            // ============================================================
            // This catches problems like missing tables, permission errors, or
            // schema mismatch BEFORE Orleans starts retrying internally.
            if (connectionVerified)
            {
                try
                {
                    using (var validateConnection = new SqlConnection(connectionString))
                    {
                        validateConnection.Open();
                        using var validateCommand = new SqlCommand(
                            "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = N'OrleansMembershipTable'",
                            validateConnection
                        );
                        var tableCount = (int)(validateCommand.ExecuteScalar() ?? 0);
                        if (tableCount > 0)
                        {
                            Console.WriteLine(
                                "[Orleans Startup] ✓ OrleansMembershipTable verified – silo can join cluster."
                            );
                        }
                        else
                        {
                            Console.Error.WriteLine(
                                "[Orleans Startup] ✗ OrleansMembershipTable not found – silo will fail to join cluster."
                            );
                        }
                    }
                }
                catch (SqlException validateEx)
                {
                    Console.Error.WriteLine(
                        $"[Orleans Startup] ✗ Cannot verify OrleansMembershipTable: {validateEx.Message}"
                    );
                }
            }

            // UseOrleans: Đăng ký Orleans silo (node) trong host
            builder.Host.UseOrleans(siloBuilder =>
            {
                // ============================================================
                // 0. LOGGING CHI TIẾT CHO ORLEANS - Debug membership
                // ============================================================
                // Bật logging chi tiết cho các thành phần Orleans để dễ debug
                // đặc biệt là MembershipAgent, MembershipTableProvider, SqlClient
                // Logging được cấu hình qua appsettings.json hoặc Serilog

                // Bật debug logging cho Orleans thông qua Microsoft.Extensions.Logging
                siloBuilder.ConfigureLogging(loggingBuilder =>
                {
                    loggingBuilder.AddFilter("Orleans.Runtime.MembershipService", LogLevel.Debug);
                    loggingBuilder.AddFilter("Orleans.Clustering.AdoNet", LogLevel.Debug);
                    loggingBuilder.AddFilter("Orleans.Persistence.AdoNet", LogLevel.Debug);
                });

                // ============================================================
                // 1. GRAIN COLLECTION OPTIONS - Quản lý bộ nhớ nâng cao
                // ============================================================
                // Tự động thu gom và hủy các grain activation không sử dụng
                // để giải phóng bộ nhớ, đặc biệt quan trọng trong production
                siloBuilder.Configure<GrainCollectionOptions>(options =>
                {
                    // Cho phép tự động hủy activation khi bộ nhớ cao
                    options.EnableActivationSheddingOnMemoryPressure = true;

                    // Ngưỡng kích hoạt: nếu RAM dùng >= 80% thì bắt đầu thu gom
                    options.MemoryUsageLimitPercentage = 80; // Trigger at 80%

                    // Mục tiêu sau khi thu gom: giảm xuống còn 65% RAM
                    options.MemoryUsageTargetPercentage = 65; // Target 65% after cleanup

                    // Tần suất kiểm tra bộ nhớ (mỗi 15 giây)
                    options.MemoryUsagePollingPeriod = TimeSpan.FromSeconds(15);

                    // Khoảng thời gian tối thiểu giữa các lần thu gom (3 phút)
                    options.CollectionQuantum = TimeSpan.FromMinutes(3);

                    // Thời gian tối đa một activation có thể "ngủ" (10 phút)
                    // Sau 10 phút không hoạt động, activation sẽ bị deactivate
                    options.ActivationTimeout = TimeSpan.FromMinutes(10);

                    // Grain không hoạt động quá 30 phút sẽ được thu gom hoàn toàn
                    options.CollectionAge = TimeSpan.FromMinutes(30);
                });

                // ============================================================
                // 2. CLUSTERING - Phát hiện thành viên trong cụm
                // ============================================================
                // Sử dụng SQL Server làm backend cho clustering
                // Cho phép mở rộng ngang (multi-node) mà không cần ZooKeeper/Consul
                siloBuilder.UseAdoNetClustering(options =>
                {
                    // ADO.NET provider cho SQL Server
                    options.Invariant = "Microsoft.Data.SqlClient";
                    // Connection string tới database Orleans
                    options.ConnectionString = connectionString;
                });

                // ============================================================
                // 2.5. MEMBERSHIP OPTIONS - Cấu hình membership retry/timeout
                // ============================================================
                // Cấu hình thời gian retry cho việc ghi membership table
                // Để tránh lỗi "failed after 17 attempts" do timeout quá ngắn
                // hoặc SQL Server tạm thời không phản hồi
                // Lưu ý: ClusterMembershipOptions chỉ có một số property nhất định
                // ProbeTimeout: thời gian probe silo khác
                siloBuilder.Configure<ClusterMembershipOptions>(options =>
                {
                    // Probe timeout - Thời gian probe sức khỏe của silo khác
                    options.ProbeTimeout = TimeSpan.FromSeconds(30);
                });

                // ============================================================
                // 3. CLUSTER OPTIONS - Định danh cụm
                // ============================================================
                // Cấu hình ClusterId và ServiceId cho silo
                siloBuilder.Configure<ClusterOptions>(options =>
                {
                    // ClusterId: Tên cụm Orleans (tất cả các silo cùng cụm phải có ClusterId giống nhau)
                    // Mặc định: "orleans-banking-prod"
                    options.ClusterId =
                        orleansConfig.GetValue<string>("ClusterId") ?? "orleans-banking-prod";

                    // ServiceId: Tên dịch vụ, dùng để bảo vệ dữ liệu khi migrate
                    // giữa các phiên bản Orleans khác nhau
                    options.ServiceId =
                        orleansConfig.GetValue<string>("ServiceId") ?? "OrleansBankingService";
                });

                // ============================================================
                // 4. ENDPOINTS - Cổng giao tiếp
                // ============================================================
                // Cấu hình các cổng mạng cho silo.
                // Nếu không có trong cấu hình thì dùng giá trị mặc định để tránh exception
                // "No listening port specified" khi khởi động silo.
                var siloPort = orleansConfig.GetValue<int?>("Endpoints:SiloPort") ?? 11111;
                var gatewayPort = orleansConfig.GetValue<int?>("Endpoints:GatewayPort") ?? 30000;
                siloBuilder.ConfigureEndpoints(
                    // SiloPort: Cổng giao tiếp nội bộ giữa các silo (silo-to-silo)
                    siloPort: siloPort,
                    // GatewayPort: Cổng cho client kết nối vào cụm Orleans
                    gatewayPort: gatewayPort,
                    // Lắng nghe trên mọi địa chỉ IP (hữu ích cho Docker/Kubernetes)
                    listenOnAnyHostAddress: true
                );

                // ============================================================
                // 5. GRAIN PERSISTENCE - Lưu trữ trạng thái grain
                // ============================================================
                // Sử dụng SQL Server làm storage mặc định cho các grain
                // Khi grain có [PersistentState], dữ liệu sẽ được lưu vào bảng OrleansStorage
                siloBuilder.AddAdoNetGrainStorageAsDefault(options =>
                {
                    // ADO.NET provider cho SQL Server
                    options.Invariant = "Microsoft.Data.SqlClient";
                    // Connection string tới database Orleans
                    options.ConnectionString = connectionString;
                });

                // ============================================================
                // 6. ACTIVATION REBALANCER - Cân bằng tải
                // ============================================================
                // Tự động phân phối lại các activation giữa các silo
                // khi có sự thay đổi về số lượng node hoặc tải không đều
                // (ORLEANSEXP002: experimental API, cần suppress warning)
#pragma warning disable ORLEANSEXP002
                siloBuilder.AddActivationRebalancer();
#pragma warning restore ORLEANSEXP002
            });
        }

        #endregion


        #region Pipeline Configuration

        /// <summary>
        /// Cấu hình HTTP request pipeline (middleware).
        /// Development: bật OpenAPI/Scalar UI để test API.
        /// Production: bật Authentication, Rate Limiting, Health Checks.
        /// </summary>
        private static void ConfigurePipeline(WebApplication app, bool isDevelopment)
        {
            if (isDevelopment)
            {
                // Map OpenAPI endpoint (swagger.json) cho môi trường dev
                app.MapOpenApi();
                // Map Scalar UI - giao diện test API đẹp mắt thay cho Swagger UI
                app.MapScalarApiReference();
            }
            else
            {
                // Production pipeline: bật các middleware bảo mật và giám sát
                // Xác thực người dùng (JWT Bearer token)
                app.UseAuthentication();
                // Phân quyền truy cập dựa trên claims/roles
                app.UseAuthorization();
                // Giới hạn tốc độ request để chống DDoS/brute-force
                app.UseRateLimiter();

                // ============================================================
                // Health check endpoints - Giám sát sức khỏe ứng dụng
                // ============================================================
                // /health: tổng quan sức khỏe (mọi check)
                app.MapHealthChecks(
                    "/health",
                    new HealthCheckOptions { ResponseWriter = WriteHealthCheckResponse }
                );

                // /health/ready: chỉ các check có tag "ready" (readiness probe cho K8s)
                app.MapHealthChecks(
                    "/health/ready",
                    new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }
                );

                // /health/live: chỉ các check có tag "live" (liveness probe cho K8s)
                app.MapHealthChecks(
                    "/health/live",
                    new HealthCheckOptions { Predicate = check => check.Tags.Contains("live") }
                );

                // Health Checks UI Dashboard tại /health-ui
                app.MapHealthChecksUI(options => options.UIPath = "/health-ui");
            }

            // Luôn redirect HTTP -> HTTPS (bảo mật dữ liệu truyền tải)
            app.UseHttpsRedirection();
        }

        /// <summary>
        /// Format response JSON cho health check endpoint.
        /// Trả về status, thời gian xử lý, và chi tiết từng check.
        /// </summary>
        private static async Task WriteHealthCheckResponse(HttpContext context, HealthReport report)
        {
            context.Response.ContentType = "application/json";

            // Tạo JSON object chứa thông tin health check
            var response = new JObject(
                new JProperty("status", report.Status.ToString()), // Healthy/Unhealthy/Degraded
                new JProperty("totalDurationMs", report.TotalDuration.TotalMilliseconds),
                new JProperty(
                    "checks",
                    new JObject(
                        report.Entries.Select(entry => new JProperty(
                            entry.Key, // Tên check (DB, Orleans, etc.)
                            new JObject(
                                new JProperty("status", entry.Value.Status.ToString()),
                                new JProperty("durationMs", entry.Value.Duration.TotalMilliseconds),
                                new JProperty("description", entry.Value.Description),
                                new JProperty("data", JObject.FromObject(entry.Value.Data))
                            )
                        ))
                    )
                )
            );

            await context.Response.WriteAsync(
                response.ToString(Newtonsoft.Json.Formatting.Indented)
            );
        }

        #endregion

        #region API Endpoints

        private static void MapBankingEndpoints(WebApplication app)
        {
            // Deposit endpoint
            app.MapPost("/api/bank/deposit", DepositHandler)
                .WithName("Deposit")
                .WithSummary("Nạp tiền vào tài khoản")
                .RequireAuthorization();

            // Withdraw endpoint - Rút tiền từ tài khoản
            app.MapPost("/api/bank/withdraw", WithdrawHandler)
                .WithName("Withdraw")
                .WithSummary("Rút tiền từ tài khoản")
                .RequireAuthorization();

            // Transfer endpoint - Chuyển tiền giữa các tài khoản
            app.MapPost("/api/bank/transfer", TransferHandler)
                .WithName("Transfer")
                .WithSummary("Chuyển tiền giữa các tài khoản")
                .RequireAuthorization();

            // Balance endpoint - Kiểm tra số dư tài khoản
            app.MapGet("/api/bank/balance/{accountId}", GetBalanceHandler)
                .WithName("GetBalance")
                .WithSummary("Kiểm tra số dư tài khoản")
                .RequireAuthorization();
        }

        private static async Task<IResult> DepositHandler(
            IClusterClient clusterClient,
            string accountId,
            decimal amount
        )
        {
            if (string.IsNullOrWhiteSpace(accountId))
                return Results.BadRequest("Mã tài khoản không được để trống");

            if (amount <= 0)
                return Results.BadRequest("Số tiền phải lớn hơn 0");

            try
            {
                var grain = clusterClient.GetGrain<IBankAccountGrain>(accountId);
                await grain.Deposit(amount);
                var balance = await grain.GetBalance();

                Log.Information(
                    "Deposit successful: Account={AccountId}, Amount={Amount}, Balance={Balance}",
                    accountId,
                    amount,
                    balance
                );

                return Results.Ok(
                    new
                    {
                        AccountId = accountId,
                        Amount = amount,
                        NewBalance = balance,
                        Timestamp = DateTime.UtcNow,
                    }
                );
            }
            catch (Exception ex)
            {
                Log.Error(
                    ex,
                    "Deposit failed: Account={AccountId}, Amount={Amount}",
                    accountId,
                    amount
                );
                return Results.Problem("Giao dịch không thành công. Vui lòng thử lại sau.");
            }
        }

        private static async Task<IResult> WithdrawHandler(
            IClusterClient clusterClient,
            string accountId,
            decimal amount
        )
        {
            if (string.IsNullOrWhiteSpace(accountId))
                return Results.BadRequest("Mã tài khoản không được để trống");

            if (amount <= 0)
                return Results.BadRequest("Số tiền phải lớn hơn 0");

            try
            {
                var grain = clusterClient.GetGrain<IBankAccountGrain>(accountId);
                await grain.Withdraw(amount);
                var balance = await grain.GetBalance();

                Log.Information(
                    "Withdraw successful: Account={AccountId}, Amount={Amount}, Balance={Balance}",
                    accountId,
                    amount,
                    balance
                );

                return Results.Ok(
                    new
                    {
                        AccountId = accountId,
                        Amount = amount,
                        NewBalance = balance,
                        Timestamp = DateTime.UtcNow,
                    }
                );
            }
            catch (InvalidOperationException ex)
            {
                Log.Warning(
                    "Withdraw failed (business rule): Account={AccountId}, Error={Error}",
                    accountId,
                    ex.Message
                );
                return Results.BadRequest(ex.Message);
            }
            catch (Exception ex)
            {
                Log.Error(
                    ex,
                    "Withdraw failed: Account={AccountId}, Amount={Amount}",
                    accountId,
                    amount
                );
                return Results.Problem("Giao dịch không thành công. Vui lòng thử lại sau.");
            }
        }

        private static async Task<IResult> TransferHandler(
            IClusterClient clusterClient,
            string fromAccountId,
            string toAccountId,
            decimal amount
        )
        {
            if (string.IsNullOrWhiteSpace(fromAccountId) || string.IsNullOrWhiteSpace(toAccountId))
                return Results.BadRequest("Mã tài khoản không được để trống");

            if (fromAccountId == toAccountId)
                return Results.BadRequest("Không thể chuyển tiền cho cùng một tài khoản");

            if (amount <= 0)
                return Results.BadRequest("Số tiền phải lớn hơn 0");

            try
            {
                var fromGrain = clusterClient.GetGrain<IBankAccountGrain>(fromAccountId);
                await fromGrain.TransferTo(toAccountId, amount);
                var fromBalance = await fromGrain.GetBalance();

                Log.Information(
                    "Transfer successful: From={FromAccount}, To={ToAccount}, Amount={Amount}",
                    fromAccountId,
                    toAccountId,
                    amount
                );

                return Results.Ok(
                    new
                    {
                        FromAccountId = fromAccountId,
                        ToAccountId = toAccountId,
                        Amount = amount,
                        FromBalance = fromBalance,
                        Timestamp = DateTime.UtcNow,
                    }
                );
            }
            catch (InvalidOperationException ex)
            {
                Log.Warning(
                    "Transfer failed (business rule): From={FromAccount}, Error={Error}",
                    fromAccountId,
                    ex.Message
                );
                return Results.BadRequest($"Chuyển tiền thất bại: {ex.Message}");
            }
            catch (Exception ex)
            {
                Log.Error(
                    ex,
                    "Transfer failed: From={FromAccount}, To={ToAccount}, Amount={Amount}",
                    fromAccountId,
                    toAccountId,
                    amount
                );
                return Results.Problem("Giao dịch không thành công. Vui lòng thử lại sau.");
            }
        }

        private static async Task<IResult> GetBalanceHandler(
            IClusterClient clusterClient,
            string accountId
        )
        {
            if (string.IsNullOrWhiteSpace(accountId))
                return Results.BadRequest("Mã tài khoản không được để trống");

            try
            {
                var grain = clusterClient.GetGrain<IBankAccountGrain>(accountId);
                var balance = await grain.GetBalance();

                return Results.Ok(
                    new
                    {
                        AccountId = accountId,
                        Balance = balance,
                        Timestamp = DateTime.UtcNow,
                    }
                );
            }
            catch (Exception ex)
            {
                Log.Error(ex, "GetBalance failed: Account={AccountId}", accountId);
                return Results.Problem("Không thể lấy thông tin số dư. Vui lòng thử lại sau.");
            }
        }

        #endregion
    }
}
