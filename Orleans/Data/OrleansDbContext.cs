using Microsoft.EntityFrameworkCore;

namespace OrleansBanking.Data;

/// <summary>
/// DbContext chứa các bảng Orleans dùng cho clustering, storage và reminders.
/// Được tạo bằng EF Core để có thể dùng EnsureCreated / migrations thay vì raw SQL.
/// </summary>
public class OrleansDbContext : DbContext
{
    public OrleansDbContext(DbContextOptions<OrleansDbContext> options) : base(options) { }

    // Membership table – dùng cho clustering
    public DbSet<OrleansMembershipTable> Memberships => Set<OrleansMembershipTable>();
    // Storage table – lưu trạng thái grain
    public DbSet<OrleansStorage> Storages => Set<OrleansStorage>();
    // Reminders table – lưu reminder của grain
    public DbSet<OrleansRemindersTable> Reminders => Set<OrleansRemindersTable>();
    // OrleansQuery table – Orleans ADO.NET lưu trữ các câu SQL query
    // (clustering/storage/reminders) dưới dạng cặp key/text để thực thi.
    public DbSet<OrleansQuery> Queries => Set<OrleansQuery>();
    // QueryResults table – kết quả query phân tán (Orleans ADO.NET dùng tên OrleansQueryResults)
    public DbSet<OrleansQueryResult> QueryResults => Set<OrleansQueryResult>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // OrleansMembershipTable configuration
        modelBuilder.Entity<OrleansMembershipTable>(entity =>
        {
            entity.ToTable("OrleansMembershipTable"); // Orleans ADO.NET cần tên này
            entity.HasKey(e => new { e.DeploymentId, e.Address, e.Port, e.Generation });
            entity.Property(e => e.DeploymentId).HasMaxLength(150).IsRequired();
            entity.Property(e => e.Address).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Port).IsRequired();
            entity.Property(e => e.Generation).IsRequired();
            entity.Property(e => e.SiloName).HasMaxLength(150).IsRequired();
            entity.Property(e => e.HostName).HasMaxLength(150).IsRequired();
            entity.Property(e => e.Role).HasMaxLength(150);
            entity.Property(e => e.Status).HasMaxLength(20).HasDefaultValue(3);
            entity.Property(e => e.ProxyPort).HasDefaultValue(0);
            entity.Property(e => e.SuspectTimes).HasDefaultValue(0);
            entity.Property(e => e.IAmAliveTime).IsRequired();
            entity.Property(e => e.StartTime).IsRequired();
            entity.Property(e => e.Version).IsRequired();
            entity.Property(e => e.LastUpdateTime).HasDefaultValueSql("GETDATE()");

            entity.HasIndex(e => e.DeploymentId);
            entity.HasIndex(e => e.IAmAliveTime);
        });

        // OrleansStorage configuration
        modelBuilder.Entity<OrleansStorage>(entity =>
        {
            entity.ToTable("OrleansStorage"); // Orleans ADO.NET cần tên này
            entity.HasKey(e => new { e.GrainId, e.GrainType });
            entity.Property(e => e.GrainId).HasMaxLength(150).IsRequired();
            entity.Property(e => e.GrainType).HasMaxLength(150).IsRequired();
            entity.Property(e => e.GrainStateEtag).IsRequired();
            entity.Property(e => e.Payload).IsRequired();
            entity.Property(e => e.Version).HasDefaultValue(0);
            entity.Property(e => e.InsertedOn).HasDefaultValueSql("GETDATE()");
            entity.Property(e => e.ModifiedOn).HasDefaultValueSql("GETDATE()");
            entity.HasIndex(e => e.GrainType);
        });

        // OrleansRemindersTable configuration
        modelBuilder.Entity<OrleansRemindersTable>(entity =>
        {
            entity.ToTable("OrleansRemindersTable"); // Orleans ADO.NET cần tên này
            entity.HasKey(e => new { e.ServiceId, e.GrainId, e.ReminderName });
            entity.Property(e => e.ServiceId).HasMaxLength(150).IsRequired();
            entity.Property(e => e.GrainId).HasMaxLength(150).IsRequired();
            entity.Property(e => e.ReminderName).HasMaxLength(150).IsRequired();
            entity.Property(e => e.StartTime).IsRequired();
            entity.Property(e => e.Period).IsRequired();
            entity.Property(e => e.GrainHash).IsRequired();
            entity.Property(e => e.Version).HasDefaultValue(0);
            entity.HasIndex(e => e.StartTime);
        });

        // OrleansQuery configuration - Orleans ADO.NET yêu cầu tên bảng OrleansQuery
        // với cột QueryKey (PK) và QueryText để lưu trữ các câu SQL query
        modelBuilder.Entity<OrleansQuery>(entity =>
        {
            entity.ToTable("OrleansQuery");
            entity.HasKey(e => e.QueryKey);
            entity.Property(e => e.QueryKey).HasMaxLength(64).IsRequired();
            entity.Property(e => e.QueryText).HasMaxLength(8000).IsRequired();
        });

        // OrleansQueryResult configuration - Orleans ADO.NET dùng tên bảng OrleansQueryResults
        modelBuilder.Entity<OrleansQueryResult>(entity =>
        {
            entity.ToTable("OrleansQueryResults"); // Orleans ADO.NET cần tên này
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).IsRequired();
            entity.Property(e => e.QueryId).IsRequired();
            entity.Property(e => e.ResultXml).IsRequired();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("GETDATE()");
            entity.HasIndex(e => e.QueryId);
            entity.HasIndex(e => e.CreatedAt);
        });
    }
}

public class OrleansMembershipTable
{
    public string DeploymentId { get; set; } = null!;
    public string Address { get; set; } = null!;
    public int Port { get; set; }
    public int Generation { get; set; }
    public string SiloName { get; set; } = null!;
    public string HostName { get; set; } = null!;
    public string? Role { get; set; }
    public int Status { get; set; }
    public int ProxyPort { get; set; }
    public string SuspectTimes { get; set; } = null!;
    public DateTime IAmAliveTime { get; set; }
    public DateTime StartTime { get; set; }
    public int Version { get; set; }
    public DateTime LastUpdateTime { get; set; }
}

public class OrleansStorage
{
    public string GrainId { get; set; } = null!;
    public string GrainType { get; set; } = null!;
    public int GrainStateEtag { get; set; }
    public byte[] Payload { get; set; } = null!;
    public long Version { get; set; }
    public DateTime InsertedOn { get; set; }
    public DateTime ModifiedOn { get; set; }
}

public class OrleansRemindersTable
{
    public string ServiceId { get; set; } = null!;
    public string GrainId { get; set; } = null!;
    public string ReminderName { get; set; } = null!;
    public DateTime StartTime { get; set; }
    public int Period { get; set; }
    public int GrainHash { get; set; }
    public long Version { get; set; }
}

public class OrleansQueryResult
{
    public Guid Id { get; set; }
    public Guid QueryId { get; set; }
    public string ResultXml { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Orleans ADO.NET internal table that stores the SQL query text for each operation.
/// Each row maps a QueryKey (e.g. "Orleans.Membership.ReadMembership") to the actual SQL statement.
/// This table MUST exist before Orleans can perform clustering/storage/reminder operations.
/// </summary>
public class OrleansQuery
{
    public string QueryKey { get; set; } = null!;
    public string QueryText { get; set; } = null!;
}
