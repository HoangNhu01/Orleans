namespace OrleansBanking.DTOs;

/// <summary>
/// Request DTO cho việc tạo tài khoản mới
/// </summary>
public record CreateAccountRequest(
    string AccountId,
    decimal InitialBalance = 0
);

/// <summary>
/// Request DTO cho nạp/rút tiền
/// </summary>
public record TransactionRequest(
    decimal Amount
);

/// <summary>
/// Request DTO cho chuyển tiền
/// </summary>
public record TransferRequest(
    string TargetAccountId,
    decimal Amount
);

/// <summary>
/// Response DTO cho thông tin tài khoản
/// </summary>
public record AccountResponse(
    string AccountId,
    decimal Balance,
    string Status,
    DateTime CreatedAt,
    DateTime LastUpdatedAt,
    long Version
);

/// <summary>
/// Response DTO cho lịch sử giao dịch
/// </summary>
public record TransactionResponse(
    long Id,
    string? TransactionId,
    string AccountId,
    string? TargetAccountId,
    decimal Amount,
    string Type,
    DateTime CreatedAt,
    decimal BalanceAfter,
    string Status,
    string? ErrorMessage
);

/// <summary>
/// Response DTO cho balance
/// </summary>
public record BalanceResponse(
    string AccountId,
    decimal Balance,
    long Version,
    DateTime LastUpdatedAt
);

/// <summary>
/// Generic API response wrapper
/// </summary>
public record ApiResponse<T>(
    bool Success,
    T? Data,
    string? Message = null,
    string? ErrorCode = null
)
{
    public static ApiResponse<T> Ok(T data, string? message = null) 
        => new(true, data, message);
    
    public static ApiResponse<T> Fail(string message, string? errorCode = null) 
        => new(false, default, message, errorCode);
}