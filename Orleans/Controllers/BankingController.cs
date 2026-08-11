using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Orleans;
using OrleansBanking.DTOs;
using OrleansBanking.Grains;

namespace OrleansBanking.Controllers;

/// <summary>
/// Banking API Controller - Production Ready
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize] // Yêu cầu authentication
public class BankingController : ControllerBase
{
    private readonly IClusterClient _clusterClient;
    private readonly ILogger<BankingController> _logger;

    public BankingController(
        IClusterClient clusterClient,
        ILogger<BankingController> logger)
    {
        _clusterClient = clusterClient;
        _logger = logger;
    }

    /// <summary>
    /// Tạo tài khoản mới
    /// </summary>
    [HttpPost("accounts")]
    [AllowAnonymous] // Không yêu cầu auth cho tạo tài khoản
    public async Task<ActionResult<ApiResponse<AccountResponse>>> CreateAccount(
        [FromBody] CreateAccountRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.AccountId))
            {
                return BadRequest(ApiResponse<AccountResponse>.Fail(
                    "Account ID không hợp lệ", "INVALID_ACCOUNT_ID"));
            }

            var grain = _clusterClient.GetGrain<IBankAccountGrain>(request.AccountId);
            
            // Deposit initial balance nếu > 0
            if (request.InitialBalance > 0)
            {
                await grain.Deposit(request.InitialBalance);
            }

            // Get account info
            var balance = await grain.GetBalance();
            
            var response = new AccountResponse(
                AccountId: request.AccountId,
                Balance: balance,
                Status: "Active",
                CreatedAt: DateTime.UtcNow,
                LastUpdatedAt: DateTime.UtcNow,
                Version: 1
            );

            _logger.LogInformation(
                "Account created: AccountId={AccountId}, InitialBalance={InitialBalance}",
                request.AccountId, request.InitialBalance);

            return Ok(ApiResponse<AccountResponse>.Ok(response, "Tạo tài khoản thành công"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating account: {AccountId}", request.AccountId);
            return StatusCode(500, ApiResponse<AccountResponse>.Fail(
                "Đã xảy ra lỗi khi tạo tài khoản", "CREATE_ACCOUNT_ERROR"));
        }
    }

    /// <summary>
    /// Lấy thông tin tài khoản
    /// </summary>
    [HttpGet("accounts/{accountId}")]
    public async Task<ActionResult<ApiResponse<AccountResponse>>> GetAccount(
        string accountId)
    {
        try
        {
            var grain = _clusterClient.GetGrain<IBankAccountGrain>(accountId);
            var balance = await grain.GetBalance();
            
            var response = new AccountResponse(
                AccountId: accountId,
                Balance: balance,
                Status: "Active",
                CreatedAt: DateTime.UtcNow,
                LastUpdatedAt: DateTime.UtcNow,
                Version: 1
            );

            return Ok(ApiResponse<AccountResponse>.Ok(response));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting account: {AccountId}", accountId);
            return StatusCode(500, ApiResponse<AccountResponse>.Fail(
                "Đã xảy ra lỗi khi lấy thông tin tài khoản", "GET_ACCOUNT_ERROR"));
        }
    }

    /// <summary>
    /// Lấy số dư tài khoản
    /// </summary>
    [HttpGet("accounts/{accountId}/balance")]
    public async Task<ActionResult<ApiResponse<BalanceResponse>>> GetBalance(
        string accountId)
    {
        try
        {
            var grain = _clusterClient.GetGrain<IBankAccountGrain>(accountId);
            var balance = await grain.GetBalance();
            
            var response = new BalanceResponse(
                AccountId: accountId,
                Balance: balance,
                Version: 1,
                LastUpdatedAt: DateTime.UtcNow
            );

            return Ok(ApiResponse<BalanceResponse>.Ok(response));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting balance: {AccountId}", accountId);
            return StatusCode(500, ApiResponse<BalanceResponse>.Fail(
                "Đã xảy ra lỗi khi lấy số dư", "GET_BALANCE_ERROR"));
        }
    }

    /// <summary>
    /// Nạp tiền vào tài khoản
    /// </summary>
    [HttpPost("accounts/{accountId}/deposit")]
    public async Task<ActionResult<ApiResponse<BalanceResponse>>> Deposit(
        string accountId,
        [FromBody] TransactionRequest request)
    {
        try
        {
            if (request.Amount <= 0)
            {
                return BadRequest(ApiResponse<BalanceResponse>.Fail(
                    "Số tiền nạp phải lớn hơn 0", "INVALID_AMOUNT"));
            }

            var grain = _clusterClient.GetGrain<IBankAccountGrain>(accountId);
            await grain.Deposit(request.Amount);
            
            var balance = await grain.GetBalance();
            
            var response = new BalanceResponse(
                AccountId: accountId,
                Balance: balance,
                Version: 1,
                LastUpdatedAt: DateTime.UtcNow
            );

            _logger.LogInformation(
                "Deposit successful: AccountId={AccountId}, Amount={Amount}, NewBalance={Balance}",
                accountId, request.Amount, balance);

            return Ok(ApiResponse<BalanceResponse>.Ok(response, "Nạp tiền thành công"));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<BalanceResponse>.Fail(ex.Message, "INVALID_AMOUNT"));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<BalanceResponse>.Fail(ex.Message, "OPERATION_FAILED"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error depositing to account: {AccountId}", accountId);
            return StatusCode(500, ApiResponse<BalanceResponse>.Fail(
                "Đã xảy ra lỗi khi nạp tiền", "DEPOSIT_ERROR"));
        }
    }

    /// <summary>
    /// Rút tiền từ tài khoản
    /// </summary>
    [HttpPost("accounts/{accountId}/withdraw")]
    public async Task<ActionResult<ApiResponse<BalanceResponse>>> Withdraw(
        string accountId,
        [FromBody] TransactionRequest request)
    {
        try
        {
            if (request.Amount <= 0)
            {
                return BadRequest(ApiResponse<BalanceResponse>.Fail(
                    "Số tiền rút phải lớn hơn 0", "INVALID_AMOUNT"));
            }

            var grain = _clusterClient.GetGrain<IBankAccountGrain>(accountId);
            await grain.Withdraw(request.Amount);
            
            var balance = await grain.GetBalance();
            
            var response = new BalanceResponse(
                AccountId: accountId,
                Balance: balance,
                Version: 1,
                LastUpdatedAt: DateTime.UtcNow
            );

            _logger.LogInformation(
                "Withdraw successful: AccountId={AccountId}, Amount={Amount}, NewBalance={Balance}",
                accountId, request.Amount, balance);

            return Ok(ApiResponse<BalanceResponse>.Ok(response, "Rút tiền thành công"));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<BalanceResponse>.Fail(ex.Message, "INVALID_AMOUNT"));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<BalanceResponse>.Fail(ex.Message, "INSUFFICIENT_BALANCE"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error withdrawing from account: {AccountId}", accountId);
            return StatusCode(500, ApiResponse<BalanceResponse>.Fail(
                "Đã xảy ra lỗi khi rút tiền", "WITHDRAW_ERROR"));
        }
    }

    /// <summary>
    /// Chuyển tiền giữa các tài khoản
    /// </summary>
    [HttpPost("accounts/{accountId}/transfer")]
    public async Task<ActionResult<ApiResponse<BalanceResponse>>> Transfer(
        string accountId,
        [FromBody] TransferRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.TargetAccountId))
            {
                return BadRequest(ApiResponse<BalanceResponse>.Fail(
                    "Target account ID không hợp lệ", "INVALID_TARGET_ACCOUNT"));
            }

            if (request.Amount <= 0)
            {
                return BadRequest(ApiResponse<BalanceResponse>.Fail(
                    "Số tiền chuyển phải lớn hơn 0", "INVALID_AMOUNT"));
            }

            if (accountId == request.TargetAccountId)
            {
                return BadRequest(ApiResponse<BalanceResponse>.Fail(
                    "Không thể chuyển tiền cho chính mình", "SAME_ACCOUNT"));
            }

            var grain = _clusterClient.GetGrain<IBankAccountGrain>(accountId);
            await grain.TransferTo(request.TargetAccountId, request.Amount);
            
            var balance = await grain.GetBalance();
            
            var response = new BalanceResponse(
                AccountId: accountId,
                Balance: balance,
                Version: 1,
                LastUpdatedAt: DateTime.UtcNow
            );

            _logger.LogInformation(
                "Transfer successful: From={FromAccountId}, To={ToAccountId}, Amount={Amount}",
                accountId, request.TargetAccountId, request.Amount);

            return Ok(ApiResponse<BalanceResponse>.Ok(response, "Chuyển tiền thành công"));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<BalanceResponse>.Fail(ex.Message, "INVALID_AMOUNT"));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<BalanceResponse>.Fail(ex.Message, "TRANSFER_FAILED"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error transferring from account: {AccountId}", accountId);
            return StatusCode(500, ApiResponse<BalanceResponse>.Fail(
                "Đã xảy ra lỗi khi chuyển tiền", "TRANSFER_ERROR"));
        }
    }
}