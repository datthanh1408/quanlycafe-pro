using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CoffeeShop.Data;
using CoffeeShop.Helpers;
using CoffeeShop.Hubs;
using CoffeeShop.Models.Entities;
using CoffeeShop.Models.Enums;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CoffeeShop.Services;

public class SePayWebhookPayload
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("gateway")]
    public string? Gateway { get; set; }

    [JsonPropertyName("transactionDate")]
    public string? TransactionDate { get; set; }

    [JsonPropertyName("accountNumber")]
    public string? AccountNumber { get; set; }

    [JsonPropertyName("subAccount")]
    public string? SubAccount { get; set; }

    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("content")]
    public string? Content { get; set; }

    [JsonPropertyName("transferType")]
    public string? TransferType { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("transferAmount")]
    public decimal TransferAmount { get; set; }

    [JsonPropertyName("accumulated")]
    public decimal? Accumulated { get; set; }

    [JsonPropertyName("referenceCode")]
    public string? ReferenceCode { get; set; }
}

public class SePayProcessResult
{
    public bool Success { get; set; }
    public bool Duplicate { get; set; }
    public string MatchStatus { get; set; } = string.Empty;
    public string? OrderCode { get; set; }
    public decimal AmountReceived { get; set; }
    public decimal? OrderTotal { get; set; }
    public string Message { get; set; } = string.Empty;
}

public interface ISePayPaymentService
{
    Task<bool> ValidateApiKeyAsync(string? authorizationHeader);
    string? ExtractOrderCode(string? code, string? content, string? description);
    Task<SePayProcessResult> ProcessWebhookAsync(SePayWebhookPayload payload, string? rawJson = null);
}

public class SePayPaymentService : ISePayPaymentService
{
    private static readonly Regex OrderCodeRegex = new(@"\bCF-?(\d{6})-?(\d{4})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly AppDbContext _db;
    private readonly ISettingService _settingService;
    private readonly IAuditService _auditService;
    private readonly IHubContext<OrderHub> _hub;
    private readonly ILogger<SePayPaymentService> _logger;

    public SePayPaymentService(
        AppDbContext db,
        ISettingService settingService,
        IAuditService auditService,
        IHubContext<OrderHub> hub,
        ILogger<SePayPaymentService> logger)
    {
        _db = db;
        _settingService = settingService;
        _auditService = auditService;
        _hub = hub;
        _logger = logger;
    }

    public async Task<bool> ValidateApiKeyAsync(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return false;

        var trimmed = authorizationHeader.Trim();
        const string prefix = "Apikey ";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;

        var providedKey = trimmed[prefix.Length..].Trim();
        var configuredKey = await _settingService.GetEffectiveSePayApiKeyAsync();
        if (string.IsNullOrWhiteSpace(providedKey) || string.IsNullOrWhiteSpace(configuredKey))
            return false;

        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(providedKey));
        var configuredHash = SHA256.HashData(Encoding.UTF8.GetBytes(configuredKey));
        return CryptographicOperations.FixedTimeEquals(providedHash, configuredHash);
    }

    public string? ExtractOrderCode(string? code, string? content, string? description)
    {
        foreach (var candidate in new[] { code, content, description })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var match = OrderCodeRegex.Match(candidate);
            if (match.Success)
            {
                return $"CF-{match.Groups[1].Value}-{match.Groups[2].Value}";
            }
        }
        return null;
    }

    public async Task<SePayProcessResult> ProcessWebhookAsync(SePayWebhookPayload payload, string? rawJson = null)
    {
        if (payload.Id <= 0)
        {
            return new SePayProcessResult
            {
                Success = false,
                MatchStatus = "InvalidPayload",
                Message = "Mã giao dịch SePay không hợp lệ."
            };
        }

        // 1. Chống trùng lặp giao dịch (Idempotency)
        if (await _db.PaymentTransactions.AnyAsync(t => t.SePayTransactionId == payload.Id))
        {
            return new SePayProcessResult
            {
                Success = true,
                Duplicate = true,
                MatchStatus = "Duplicate",
                AmountReceived = payload.TransferAmount,
                Message = $"Giao dịch SePay #{payload.Id} đã được xử lý trước đó."
            };
        }

        var gateway = Truncate(payload.Gateway, 60) ?? "Bank";
        var accNumber = Truncate(payload.AccountNumber, 50) ?? string.Empty;
        var transferType = Truncate(payload.TransferType, 16)?.ToLowerInvariant() ?? "in";
        var rawContent = Truncate(payload.Content ?? payload.Description, 500) ?? string.Empty;
        var refCode = Truncate(payload.ReferenceCode, 100);
        var subAcc = Truncate(payload.SubAccount, 50);
        var txDateUtc = ParseSePayDateToUtc(payload.TransactionDate);
        var cleanRaw = Truncate(rawJson, 4000);
        var extractedCode = ExtractOrderCode(payload.Code, payload.Content, payload.Description);

        // 2. Chỉ xử lý giao dịch tiền vào
        if (!string.Equals(transferType, "in", StringComparison.OrdinalIgnoreCase))
        {
            await SaveTransactionRecordAsync(new PaymentTransaction
            {
                SePayTransactionId = payload.Id,
                Gateway = gateway,
                AccountNumber = accNumber,
                SubAccount = subAcc,
                TransferType = transferType,
                TransferAmount = payload.TransferAmount,
                Accumulated = payload.Accumulated,
                ExtractedCode = extractedCode,
                TransferContent = rawContent,
                ReferenceCode = refCode,
                TransactionDateUtc = txDateUtc,
                MatchStatus = "IgnoredOut",
                Note = "Bỏ qua giao dịch tiền ra.",
                RawPayload = cleanRaw
            });

            return new SePayProcessResult
            {
                Success = true,
                MatchStatus = "IgnoredOut",
                AmountReceived = payload.TransferAmount,
                Message = "Đã ghi nhận và bỏ qua giao dịch tiền ra."
            };
        }

        // 3. Kiểm tra khớp số tài khoản nhận tiền (nếu Admin bật kiểm tra nghiêm ngặt)
        var store = await _settingService.GetStoreSettingsAsync();
        if (store.SePayVerifyAccountNumber && !string.IsNullOrWhiteSpace(store.BankAccountNumber))
        {
            var expectedDigits = NormalizeDigits(store.BankAccountNumber);
            var actualDigits = NormalizeDigits(accNumber);
            var subDigits = NormalizeDigits(subAcc);
            if (!string.IsNullOrEmpty(expectedDigits) &&
                !string.Equals(actualDigits, expectedDigits, StringComparison.Ordinal) &&
                !string.Equals(subDigits, expectedDigits, StringComparison.Ordinal))
            {
                await SaveTransactionRecordAsync(new PaymentTransaction
                {
                    SePayTransactionId = payload.Id,
                    Gateway = gateway,
                    AccountNumber = accNumber,
                    SubAccount = subAcc,
                    TransferType = transferType,
                    TransferAmount = payload.TransferAmount,
                    Accumulated = payload.Accumulated,
                    ExtractedCode = extractedCode,
                    TransferContent = rawContent,
                    ReferenceCode = refCode,
                    TransactionDateUtc = txDateUtc,
                    MatchStatus = "AccountMismatch",
                    Note = $"Số tài khoản nhận ({accNumber}) không khớp tài khoản cấu hình ({store.BankAccountNumber}).",
                    RawPayload = cleanRaw
                });

                return new SePayProcessResult
                {
                    Success = true,
                    MatchStatus = "AccountMismatch",
                    OrderCode = extractedCode,
                    AmountReceived = payload.TransferAmount,
                    Message = "Số tài khoản không khớp cấu hình cửa hàng."
                };
            }
        }

        // 4. Đối chiếu mã đơn hàng
        Order? order = string.IsNullOrWhiteSpace(extractedCode)
            ? null
            : await _db.Orders.FirstOrDefaultAsync(o => o.Code == extractedCode);

        if (order == null)
        {
            await SaveTransactionRecordAsync(new PaymentTransaction
            {
                SePayTransactionId = payload.Id,
                Gateway = gateway,
                AccountNumber = accNumber,
                SubAccount = subAcc,
                TransferType = transferType,
                TransferAmount = payload.TransferAmount,
                Accumulated = payload.Accumulated,
                ExtractedCode = extractedCode,
                TransferContent = rawContent,
                ReferenceCode = refCode,
                TransactionDateUtc = txDateUtc,
                MatchStatus = "Unmatched",
                Note = "Không tìm thấy đơn hàng khớp nội dung chuyển khoản.",
                RawPayload = cleanRaw
            });

            return new SePayProcessResult
            {
                Success = true,
                MatchStatus = "Unmatched",
                OrderCode = extractedCode,
                AmountReceived = payload.TransferAmount,
                Message = "Không tìm thấy đơn hàng tương ứng."
            };
        }

        if (order.Status == OrderStatus.Cancelled)
        {
            await SaveTransactionRecordAsync(new PaymentTransaction
            {
                SePayTransactionId = payload.Id,
                Gateway = gateway,
                AccountNumber = accNumber,
                SubAccount = subAcc,
                TransferType = transferType,
                TransferAmount = payload.TransferAmount,
                Accumulated = payload.Accumulated,
                ExtractedCode = order.Code,
                TransferContent = rawContent,
                ReferenceCode = refCode,
                TransactionDateUtc = txDateUtc,
                OrderId = order.Id,
                MatchStatus = "OrderCancelled",
                Note = "Đơn hàng đã bị hủy trước khi tiền chuyển về.",
                RawPayload = cleanRaw
            });

            return new SePayProcessResult
            {
                Success = true,
                MatchStatus = "OrderCancelled",
                OrderCode = order.Code,
                AmountReceived = payload.TransferAmount,
                OrderTotal = order.Total,
                Message = $"Đơn {order.Code} đã hủy trước đó."
            };
        }

        if (order.PaymentStatus == PaymentStatus.Paid)
        {
            await SaveTransactionRecordAsync(new PaymentTransaction
            {
                SePayTransactionId = payload.Id,
                Gateway = gateway,
                AccountNumber = accNumber,
                SubAccount = subAcc,
                TransferType = transferType,
                TransferAmount = payload.TransferAmount,
                Accumulated = payload.Accumulated,
                ExtractedCode = order.Code,
                TransferContent = rawContent,
                ReferenceCode = refCode,
                TransactionDateUtc = txDateUtc,
                OrderId = order.Id,
                MatchStatus = "AlreadyPaid",
                Note = "Đơn hàng đã thanh toán trước khi nhận Webhook này.",
                RawPayload = cleanRaw
            });

            return new SePayProcessResult
            {
                Success = true,
                MatchStatus = "AlreadyPaid",
                OrderCode = order.Code,
                AmountReceived = payload.TransferAmount,
                OrderTotal = order.Total,
                Message = $"Đơn {order.Code} đã thanh toán trước đó."
            };
        }

        // 5. Đối chiếu số tiền chuyển khoản
        if (payload.TransferAmount < order.Total)
        {
            var shortfall = order.Total - payload.TransferAmount;
            var underNote = $"Chuyển thiếu {shortfall:N0} ₫ (nhận {payload.TransferAmount:N0} ₫ / tổng đơn {order.Total:N0} ₫).";

            await SaveTransactionRecordAsync(new PaymentTransaction
            {
                SePayTransactionId = payload.Id,
                Gateway = gateway,
                AccountNumber = accNumber,
                SubAccount = subAcc,
                TransferType = transferType,
                TransferAmount = payload.TransferAmount,
                Accumulated = payload.Accumulated,
                ExtractedCode = order.Code,
                TransferContent = rawContent,
                ReferenceCode = refCode,
                TransactionDateUtc = txDateUtc,
                OrderId = order.Id,
                MatchStatus = "Underpaid",
                Note = underNote,
                RawPayload = cleanRaw
            });

            await _auditService.LogAsync("SePayPaymentUnderpaid", "Order", order.Id.ToString(), null,
                new { order.Code, payload.Id, Received = payload.TransferAmount, Expected = order.Total, Shortfall = shortfall },
                userEmail: "sepay-webhook");

            await _hub.Clients.Group(OrderHub.StaffGroup).SendAsync("OrderPaymentWarning", new
            {
                orderId = order.Id,
                orderCode = order.Code,
                received = payload.TransferAmount,
                expected = order.Total,
                shortfall,
                message = $"Đơn {order.Code} nhận thiếu {shortfall:N0} ₫ qua {gateway} ({payload.TransferAmount:N0} / {order.Total:N0} ₫)."
            });

            return new SePayProcessResult
            {
                Success = true,
                MatchStatus = "Underpaid",
                OrderCode = order.Code,
                AmountReceived = payload.TransferAmount,
                OrderTotal = order.Total,
                Message = underNote
            };
        }

        // 6. Đủ hoặc dư tiền -> Xác nhận thanh toán tự động trong Transaction
        var overpaid = payload.TransferAmount > order.Total;
        var matchStatus = overpaid ? "Overpaid" : "Matched";
        var txNote = overpaid
            ? $"Khớp tự động (dư {payload.TransferAmount - order.Total:N0} ₫)."
            : "Khớp tự động đủ số tiền đơn hàng.";

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            _db.PaymentTransactions.Add(new PaymentTransaction
            {
                SePayTransactionId = payload.Id,
                Gateway = gateway,
                AccountNumber = accNumber,
                SubAccount = subAcc,
                TransferType = transferType,
                TransferAmount = payload.TransferAmount,
                Accumulated = payload.Accumulated,
                ExtractedCode = order.Code,
                TransferContent = rawContent,
                ReferenceCode = refCode,
                TransactionDateUtc = txDateUtc,
                OrderId = order.Id,
                MatchStatus = matchStatus,
                Note = txNote,
                RawPayload = cleanRaw
            });

            var nowUtc = DateTime.UtcNow;
            var actor = $"SePay Auto (#{payload.Id})";
            order.PaymentMethod = "QR";
            order.PaymentStatus = PaymentStatus.Paid;
            order.PaymentConfirmedBy = actor;
            order.PaidAt = nowUtc;
            order.UpdatedAt = nowUtc;

            var historyNote = $"SePay xác nhận tự động {payload.TransferAmount:N0} ₫ ({gateway} • Mã GD: {refCode ?? payload.Id.ToString()})";
            if (overpaid)
            {
                historyNote += $" [Dư {payload.TransferAmount - order.Total:N0} ₫]";
            }

            _db.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                FromStatus = order.Status,
                ToStatus = order.Status,
                ChangedBy = actor,
                ChangedAt = nowUtc,
                Note = Truncate(historyNote, 200)
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync();
            _logger.LogWarning(ex, "Xung đột lưu giao dịch SePay #{SePayId} (có thể do Webhook gửi song song).", payload.Id);
            if (await _db.PaymentTransactions.AnyAsync(t => t.SePayTransactionId == payload.Id))
            {
                return new SePayProcessResult
                {
                    Success = true,
                    Duplicate = true,
                    MatchStatus = "Duplicate",
                    OrderCode = order.Code,
                    AmountReceived = payload.TransferAmount,
                    OrderTotal = order.Total,
                    Message = $"Giao dịch SePay #{payload.Id} đã được xử lý đồng thời."
                };
            }
            throw;
        }

        await _auditService.LogAsync("SePayPaymentConfirmed", "Order", order.Id.ToString(),
            new { PaymentStatus = "Unpaid" },
            new { order.Code, SePayTransactionId = payload.Id, Gateway = gateway, Amount = payload.TransferAmount, ReferenceCode = refCode },
            userEmail: "sepay-webhook");

        var paidEventPayload = new
        {
            orderId = order.Id,
            orderCode = order.Code,
            total = order.Total,
            paidAmount = payload.TransferAmount,
            gateway,
            referenceCode = refCode ?? payload.Id.ToString(),
            paidAt = order.PaidAt
        };

        var orderGroup = $"Order_{order.Code.ToUpperInvariant()}";
        await _hub.Clients.Group(orderGroup).SendAsync("OrderPaid", paidEventPayload);
        await _hub.Clients.Group(OrderHub.StaffGroup).SendAsync("OrderPaid", paidEventPayload);

        var statusPayload = new
        {
            id = order.Id,
            code = order.Code,
            status = order.Status.ToString(),
            statusDisplay = order.Status.GetDisplayName(),
            paymentStatus = order.PaymentStatus.ToString(),
            updatedAt = order.UpdatedAt
        };
        await _hub.Clients.Group(orderGroup).SendAsync("OrderStatusChanged", statusPayload);
        await _hub.Clients.Group(OrderHub.StaffGroup).SendAsync("OrderStatusChanged", statusPayload);

        return new SePayProcessResult
        {
            Success = true,
            MatchStatus = matchStatus,
            OrderCode = order.Code,
            AmountReceived = payload.TransferAmount,
            OrderTotal = order.Total,
            Message = $"Đã xác nhận thanh toán tự động cho đơn {order.Code}."
        };
    }

    private async Task SaveTransactionRecordAsync(PaymentTransaction record)
    {
        try
        {
            _db.PaymentTransactions.Add(record);
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Bỏ qua lưu bản ghi giao dịch SePay trùng #{SePayId}.", record.SePayTransactionId);
        }
    }

    private static DateTime? ParseSePayDateToUtc(string? rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate)) return null;
        if (DateTime.TryParseExact(rawDate.Trim(),
            new[] { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm" },
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var localVn))
        {
            return DateTime.SpecifyKind(localVn.AddHours(-7), DateTimeKind.Utc);
        }
        if (DateTime.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed.ToUniversalTime();
        }
        return null;
    }

    private static string NormalizeDigits(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        return new string(s.Where(char.IsDigit).ToArray());
    }

    private static string? Truncate(string? s, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length <= maxLen ? t : t[..maxLen];
    }
}

