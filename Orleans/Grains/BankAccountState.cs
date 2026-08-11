namespace OrleansBanking.Grains;

/// <summary>
/// State của tài khoản ngân hàng với versioning & optimistic locking
/// đảm bảo tính consistency trong môi trường distributed
/// </summary>
[GenerateSerializer]
public class BankAccountState
{
    /// <summary>Version cho optimistic locking - tăng mỗi lần write</summary>
    [Id(0)]
    public long Version { get; set; }

    /// <summary>Số dư tài khoản</summary>
    [Id(1)]
    public decimal Balance { get; set; }

    /// <summary>Timestamp lần cập nhật cuối</summary>
    [Id(2)]
    public DateTime LastUpdatedUtc { get; set; }

    /// <summary>Trạng thái tài khoản: Active, Frozen, Closed</summary>
    [Id(3)]
    public string Status { get; set; } = "Active";

    /// <summary>Số lượng pending transactions để detect concurrent issues</summary>
    [Id(4)]
    public int PendingTransactionCount { get; set; }

    /// <summary>ID của lần thay đổi cuối cùng (trace audit)</summary>
    [Id(5)]
    public string? LastTransactionId { get; set; }

    /// <summary>Thời điểm tạo tài khoản</summary>
    [Id(6)]
    public DateTime CreatedUtc { get; set; }

    public BankAccountState()
    {
        Version = 0;
        Balance = 0;
        Status = "Active";
        PendingTransactionCount = 0;
        LastUpdatedUtc = DateTime.UtcNow;
        CreatedUtc = DateTime.UtcNow;
    }
}