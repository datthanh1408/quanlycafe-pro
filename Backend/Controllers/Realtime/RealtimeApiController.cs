using System.Globalization;
using CoffeeShop.Data;
using CoffeeShop.Hubs;
using CoffeeShop.Models.Enums;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CoffeeShop.Controllers;

public class SimulateQrPaymentRequest
{
    public int? OrderId { get; set; }
    public string? OrderCode { get; set; }
}

[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
public class RealtimeApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITableService _tableService;
    private readonly ISettingService _settingService;
    private readonly IVietQrService _vietQrService;
    private readonly IOrderService _orderService;
    private readonly IHubContext<OrderHub> _hub;
    private readonly IConfiguration _config;

    public RealtimeApiController(
        AppDbContext db,
        ITableService tableService,
        ISettingService settingService,
        IVietQrService vietQrService,
        IOrderService orderService,
        IHubContext<OrderHub> hub,
        IConfiguration config)
    {
        _db = db;
        _tableService = tableService;
        _settingService = settingService;
        _vietQrService = vietQrService;
        _orderService = orderService;
        _hub = hub;
        _config = config;
    }

    [HttpGet("/api/realtime/ping")]
    [AllowAnonymous]
    public async Task<IActionResult> Ping()
    {
        var pendingCount = await _db.Orders.CountAsync(o => o.Status == OrderStatus.Pending);
        var pendingResCount = await _db.TableReservations.CountAsync(r => r.Status == ReservationStatus.Pending);
        var latestUpdate = await _db.Orders
            .OrderByDescending(o => o.UpdatedAt)
            .Select(o => (DateTime?)o.UpdatedAt)
            .FirstOrDefaultAsync();

        var marker = $"{pendingCount}_{pendingResCount}_{latestUpdate?.Ticks ?? 0}";
        return Ok(new { pendingCount, pendingResCount, marker });
    }

    [HttpGet("/api/tables/3d")]
    [AllowAnonymous]
    public async Task<IActionResult> GetTables3D([FromQuery] string? zone = null, [FromQuery] string? atLocal = null)
    {
        DateTime? targetUtc = null;
        if (!string.IsNullOrWhiteSpace(atLocal) &&
            DateTime.TryParse(atLocal, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedLocal))
        {
            targetUtc = DateTime.SpecifyKind(parsedLocal.AddHours(-7), DateTimeKind.Utc);
        }

        var list = await _tableService.GetTablesFor3DAsync(zone, targetUtc);

        bool isStaffOrAdmin = User.IsInRole("Admin") || User.IsInRole("Staff");
        if (!isStaffOrAdmin)
        {
            foreach (var t in list)
            {
                t.ActiveOrderId = null;
                t.ActiveOrderCode = null;
                t.ActiveOrderTotal = null;
                if (t.Status == TableStatus.Reserved && !string.IsNullOrWhiteSpace(t.UpcomingReservationInfo))
                {
                    // Giữ khung giờ đặt cho khách thấy trực quan nhưng ẩn tên khách khác
                    var idx = t.UpcomingReservationInfo.IndexOf('(');
                    t.UpcomingReservationInfo = idx >= 0
                        ? $"Đã có khách đặt trước {t.UpcomingReservationInfo[idx..]}"
                        : "Đã có lịch đặt trước ở khung giờ này";
                }
            }
        }

        return Ok(list);
    }

    [HttpGet("/api/payment/vietqr")]
    [AllowAnonymous]
    public async Task<IActionResult> GetVietQr([FromQuery] decimal amount = 0, [FromQuery] string? orderCode = null)
    {
        var store = await _settingService.GetStoreSettingsAsync();
        var payload = _vietQrService.GenerateOrderQr(store, amount, orderCode ?? "POS");
        return Ok(payload);
    }

    [HttpGet("/api/payment/status/{orderCode}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetOrderPaymentStatus(string orderCode)
    {
        if (string.IsNullOrWhiteSpace(orderCode))
            return BadRequest(new { found = false });

        var cleanCode = orderCode.Trim().ToUpperInvariant();
        var order = await _db.Orders
            .AsNoTracking()
            .Where(o => o.Code == cleanCode)
            .Select(o => new
            {
                o.Code,
                o.Status,
                o.PaymentStatus,
                o.PaymentMethod,
                o.PaidAt,
                o.PaymentConfirmedBy
            })
            .FirstOrDefaultAsync();

        if (order == null)
            return NotFound(new { found = false });

        return Ok(new
        {
            found = true,
            orderCode = order.Code,
            isPaid = order.PaymentStatus == PaymentStatus.Paid,
            paymentStatus = order.PaymentStatus.ToString(),
            paymentStatusText = order.PaymentStatus.GetDisplayName(),
            paymentMethod = order.PaymentMethod,
            status = order.Status.ToString(),
            statusText = order.Status.GetDisplayName(),
            paidAt = order.PaidAt,
            paymentConfirmedBy = order.PaymentConfirmedBy
        });
    }

    [HttpPost("/api/payment/simulate-qr-paid")]
    [AllowAnonymous]
    public async Task<IActionResult> SimulateQrPaid([FromBody] SimulateQrPaymentRequest? req)
    {
        if (!_config.GetValue<bool>("SePay:AllowDevSimulate"))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = "Chức năng giả lập đã tắt. Hệ thống tự động xác nhận khi nhận tiền qua SePay Webhook."
            });
        }

        if (req == null || (!req.OrderId.HasValue && string.IsNullOrWhiteSpace(req.OrderCode)))
        {
            return BadRequest(new { success = false, message = "Thiếu mã đơn hàng cần xác nhận QR." });
        }

        var order = req.OrderId.HasValue
            ? await _db.Orders.FirstOrDefaultAsync(o => o.Id == req.OrderId.Value)
            : await _db.Orders.FirstOrDefaultAsync(o => o.Code == req.OrderCode!.Trim());

        if (order == null)
        {
            return NotFound(new { success = false, message = "Không tìm thấy đơn hàng." });
        }

        if (order.PaymentStatus == PaymentStatus.Paid)
        {
            return Ok(new { success = true, orderId = order.Id, orderCode = order.Code, alreadyPaid = true, message = "Đơn hàng này đã được thanh toán." });
        }

        order.PaymentMethod = "QR";
        await _db.SaveChangesAsync();

        var (ok, err) = await _orderService.ConfirmPaymentAsync(order.Id, "VietQR Auto-Verify");
        if (!ok)
        {
            return BadRequest(new { success = false, message = err ?? "Không thể xác nhận thanh toán." });
        }

        await _hub.Clients.Group($"Order_{order.Code.ToUpperInvariant()}").SendAsync("OrderPaid", new
        {
            orderId = order.Id,
            orderCode = order.Code,
            total = order.Total,
            paidAmount = order.Total,
            gateway = "Dev Simulate",
            paidAt = DateTime.UtcNow
        });
        await _hub.Clients.Group(Hubs.OrderHub.StaffGroup).SendAsync("OrderPaid", new
        {
            orderId = order.Id,
            orderCode = order.Code,
            total = order.Total,
            paidAmount = order.Total,
            gateway = "Dev Simulate",
            paidAt = DateTime.UtcNow
        });

        return Ok(new
        {
            success = true,
            orderId = order.Id,
            orderCode = order.Code,
            message = $"Đã nhận chuyển khoản VietQR thành công cho đơn {order.Code}!"
        });
    }

    [HttpGet("/api/tables/qr-info")]
    [AllowAnonymous]
    public async Task<IActionResult> GetTableQrInfo([FromQuery] int tableId)
    {
        var table = await _db.CafeTables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tableId && !t.IsDeleted);
        if (table == null) return NotFound();

        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var orderUrl = $"{baseUrl}/qr/{Uri.EscapeDataString(table.Code)}";
        var svgDataUri = _vietQrService.GenerateTableQrSvgDataUri(orderUrl, table.Code);
        var externalQrUrl = $"https://api.qrserver.com/v1/create-qr-code/?size=260x260&margin=8&data={Uri.EscapeDataString(orderUrl)}";

        return Ok(new
        {
            tableId = table.Id,
            tableCode = table.Code,
            zone = table.Zone,
            capacity = table.Capacity,
            orderUrl,
            qrImageUrl = externalQrUrl,
            fallbackSvgDataUri = svgDataUri
        });
    }
}
