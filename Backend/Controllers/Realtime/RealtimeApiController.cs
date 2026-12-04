using System.Globalization;
using CoffeeShop.Data;
using CoffeeShop.Models.Enums;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoffeeShop.Controllers;

[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
public class RealtimeApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITableService _tableService;
    private readonly ISettingService _settingService;
    private readonly IVietQrService _vietQrService;

    public RealtimeApiController(
        AppDbContext db,
        ITableService tableService,
        ISettingService settingService,
        IVietQrService vietQrService)
    {
        _db = db;
        _tableService = tableService;
        _settingService = settingService;
        _vietQrService = vietQrService;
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

        bool isStaffOrAdmin = User.IsInRole("Admin") || User.IsInRole("Staff");
        if (isStaffOrAdmin)
        {
            var internalList = await _tableService.GetTablesFor3DAsync(zone, targetUtc);
            return Ok(internalList);
        }

        var publicList = await _tableService.GetPublicTablesFor3DAsync(zone, targetUtc);
        return Ok(publicList);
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
