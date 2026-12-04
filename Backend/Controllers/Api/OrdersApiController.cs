using System.Security.Claims;
using CoffeeShop.Authorization;
using CoffeeShop.Data;
using CoffeeShop.Models.Api;
using CoffeeShop.Models.Enums;
using CoffeeShop.Models.ViewModels;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoffeeShop.Controllers.Api;

[ApiController]
[Route("api/v1/orders")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie)]
public class OrdersApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IOrderService _orderService;

    public OrdersApiController(AppDbContext db, IOrderService orderService)
    {
        _db = db;
        _orderService = orderService;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrders(
        [FromQuery] OrderStatus? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        bool isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);

        var query = _db.Orders
            .AsNoTracking()
            .Include(o => o.Table)
            .Include(o => o.Items)
            .AsQueryable();

        if (!isStaffOrAdmin)
        {
            query = query.Where(o => o.CustomerId == currentUserId);
        }

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            query = query.Where(o =>
                o.Code.Contains(q) ||
                o.CustomerName.Contains(q) ||
                (o.Phone != null && o.Phone.Contains(q)));
        }

        var totalItems = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));

        var raw = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var items = raw.Select(o => new
        {
            id = o.Id,
            code = o.Code,
            customerName = o.CustomerName,
            phone = o.Phone,
            orderType = o.OrderType.ToString(),
            orderTypeText = o.OrderType.GetDisplayName(),
            source = o.Source.ToString(),
            status = o.Status.ToString(),
            statusText = o.Status.GetDisplayName(),
            paymentMethod = o.PaymentMethod,
            paymentStatus = o.PaymentStatus.ToString(),
            paymentStatusText = o.PaymentStatus.GetDisplayName(),
            tableCode = o.Table?.Code,
            itemCount = o.Items.Sum(i => i.Quantity),
            subtotal = o.Subtotal,
            discountAmount = o.DiscountAmount,
            shippingFee = o.ShippingFee,
            total = o.Total,
            createdAt = o.CreatedAt
        });

        return Ok(new { totalItems, page, pageSize, totalPages, items });
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrderById(int id)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Table)
            .Include(o => o.Items)
                .ThenInclude(i => i.Toppings)
            .Include(o => o.StatusHistories)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order == null)
        {
            return NotFound(new { message = $"Không tìm thấy đơn hàng #{id}." });
        }

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        bool isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);
        if (!isStaffOrAdmin && order.CustomerId != currentUserId)
        {
            return Forbid();
        }

        return Ok(new
        {
            id = order.Id,
            code = order.Code,
            customerId = order.CustomerId,
            customerName = order.CustomerName,
            phone = order.Phone,
            deliveryAddress = order.DeliveryAddress,
            orderType = order.OrderType.ToString(),
            orderTypeText = order.OrderType.GetDisplayName(),
            source = order.Source.ToString(),
            status = order.Status.ToString(),
            statusText = order.Status.GetDisplayName(),
            paymentMethod = order.PaymentMethod,
            paymentStatus = order.PaymentStatus.ToString(),
            paymentStatusText = order.PaymentStatus.GetDisplayName(),
            tableCode = order.Table?.Code,
            subtotal = order.Subtotal,
            discountAmount = order.DiscountAmount,
            shippingFee = order.ShippingFee,
            total = order.Total,
            note = order.Note,
            createdAt = order.CreatedAt,
            updatedAt = order.UpdatedAt,
            items = order.Items.Select(i => new
            {
                i.Id,
                i.ProductId,
                i.ProductName,
                i.SizeName,
                i.UnitPrice,
                i.Quantity,
                i.Temperature,
                i.SugarLevel,
                i.IceLevel,
                i.Note,
                i.LineTotal,
                toppings = i.Toppings.Select(t => new { t.ToppingName, t.Price })
            }),
            statusHistories = order.StatusHistories
                .OrderBy(h => h.ChangedAt)
                .Select(h => new
                {
                    fromStatus = h.FromStatus.ToString(),
                    toStatus = h.ToStatus.ToString(),
                    h.ChangedBy,
                    h.ChangedAt,
                    h.Note
                })
        });
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateOrder([FromBody] ApiCreateOrderRequest request)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actorName = User.FindFirst("FullName")?.Value ?? User.Identity?.Name ?? request.CustomerName;
        bool isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);

        var serviceReq = new CreateOrderRequestDto
        {
            CustomerId = isStaffOrAdmin ? null : currentUserId,
            StaffId = isStaffOrAdmin ? currentUserId : null,
            ActorDisplayName = actorName,
            TableId = request.TableId,
            OrderType = request.OrderType,
            Source = isStaffOrAdmin ? OrderSource.POS : OrderSource.Online,
            PaymentMethod = request.PaymentMethod,
            MarkPaidImmediately = isStaffOrAdmin && request.MarkPaidImmediately,
            CustomerName = request.CustomerName,
            Phone = request.Phone,
            DeliveryAddress = request.DeliveryAddress,
            PromoCode = request.PromoCode,
            Note = request.Note,
            Lines = request.Lines
        };

        var (ok, order, err) = await _orderService.CreateOrderAsync(serviceReq);
        if (!ok || order == null)
        {
            return BadRequest(new { message = err ?? "Không thể tạo đơn hàng." });
        }

        return CreatedAtAction(nameof(GetOrderById), new { id = order.Id }, new
        {
            id = order.Id,
            code = order.Code,
            status = order.Status.ToString(),
            paymentStatus = order.PaymentStatus.ToString(),
            total = order.Total
        });
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = $"{AppRoles.Admin},{AppRoles.Staff}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangeStatus(int id, [FromBody] ApiChangeOrderStatusRequest request)
    {
        var actor = User.FindFirst("FullName")?.Value ?? User.Identity?.Name ?? "Staff API";
        bool isAdmin = User.IsInRole(AppRoles.Admin);

        var (ok, err) = await _orderService.ChangeStatusAsync(id, request.TargetStatus, actor, isAdmin, request.Note);
        if (!ok)
        {
            return BadRequest(new { message = err ?? "Không thể cập nhật trạng thái đơn." });
        }

        return Ok(new { orderId = id, status = request.TargetStatus.ToString(), statusText = request.TargetStatus.GetDisplayName() });
    }

    [HttpPost("{id:int}/confirm-payment")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = $"{AppRoles.Admin},{AppRoles.Staff}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ConfirmPayment(int id)
    {
        var actor = User.FindFirst("FullName")?.Value ?? User.Identity?.Name ?? "Staff API";
        var (ok, err) = await _orderService.ConfirmPaymentAsync(id, actor);
        if (!ok)
        {
            return BadRequest(new { message = err ?? "Không thể xác nhận thanh toán." });
        }

        return Ok(new { orderId = id, paymentStatus = PaymentStatus.Paid.ToString() });
    }

    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CancelOrder(int id, [FromBody] ApiCancelOrderRequest request)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actor = User.FindFirst("FullName")?.Value ?? User.Identity?.Name ?? "API User";
        bool isAdmin = User.IsInRole(AppRoles.Admin);
        bool isStaff = User.IsInRole(AppRoles.Staff);

        var (ok, err) = await _orderService.CancelOrderAsync(
            id,
            request.Reason,
            actor,
            currentUserId,
            isAdmin,
            hasStaffCancelClaim: isAdmin || isStaff);

        if (!ok)
        {
            return BadRequest(new { message = err ?? "Không thể hủy đơn hàng." });
        }

        return Ok(new { orderId = id, status = OrderStatus.Cancelled.ToString() });
    }
}

