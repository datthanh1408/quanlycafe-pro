using CoffeeShop.Authorization;
using CoffeeShop.Data;
using CoffeeShop.Helpers;
using CoffeeShop.Models.Api;
using CoffeeShop.Models.Entities;
using CoffeeShop.Models.Enums;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoffeeShop.Controllers.Api;

[ApiController]
[Route("api/v1/tables")]
[Produces("application/json")]
public class TablesApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITableService _tableService;

    public TablesApiController(AppDbContext db, ITableService tableService)
    {
        _db = db;
        _tableService = tableService;
    }

    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTables([FromQuery] string? zone = null)
    {
        var list = await _tableService.GetTablesFor3DAsync(zone);
        bool isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);
        if (!isStaffOrAdmin)
        {
            foreach (var t in list)
            {
                t.ActiveOrderId = null;
                t.ActiveOrderCode = null;
                t.ActiveOrderTotal = null;
                t.UpcomingReservationInfo = t.Status == TableStatus.Reserved ? "Đã có lịch đặt trước" : null;
            }
        }

        return Ok(list);
    }

    [HttpPost("reservations")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateReservation([FromBody] ApiReservationCreateRequest request)
    {
        var table = await _db.CafeTables
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TableId && !t.IsDeleted && t.IsActive);

        if (table == null)
        {
            return BadRequest(new { message = "Bàn được chọn không tồn tại hoặc đang ngừng phục vụ." });
        }

        var vnOffset = TimeSpan.FromHours(7);
        var reservedAtUtc = request.ReservedAtLocal.Kind == DateTimeKind.Utc
            ? request.ReservedAtLocal
            : DateTime.SpecifyKind(request.ReservedAtLocal - vnOffset, DateTimeKind.Utc);

        var reservation = new TableReservation
        {
            TableId = table.Id,
            CustomerName = FormatHelper.SanitizeNote(request.CustomerName, 120),
            Phone = FormatHelper.SanitizeNote(request.Phone, 20),
            PartySize = request.PartySize,
            ReservedAt = reservedAtUtc,
            Status = ReservationStatus.Pending,
            Note = FormatHelper.SanitizeNote(request.Note, 200),
            CreatedAt = DateTime.UtcNow
        };

        _db.TableReservations.Add(reservation);
        await _db.SaveChangesAsync();

        return Created($"/api/v1/tables/reservations/{reservation.Id}", new
        {
            id = reservation.Id,
            tableId = table.Id,
            tableCode = table.Code,
            customerName = reservation.CustomerName,
            partySize = reservation.PartySize,
            reservedAtUtc = reservation.ReservedAt,
            status = reservation.Status.ToString()
        });
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = $"{AppRoles.Admin},{AppRoles.Staff}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangeStatus(int id, [FromBody] ApiTableStatusRequest request)
    {
        var actor = User.Identity?.Name ?? "Staff API";
        var (ok, err) = await _tableService.ChangeTableStatusAsync(id, request.Status, actor);
        if (!ok)
        {
            return BadRequest(new { message = err ?? "Không thể cập nhật trạng thái bàn." });
        }

        return Ok(new { tableId = id, status = request.Status.ToString(), statusText = request.Status.GetDisplayName() });
    }
}

