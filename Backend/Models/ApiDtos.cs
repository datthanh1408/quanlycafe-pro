using System.ComponentModel.DataAnnotations;
using CoffeeShop.Models.Enums;
using CoffeeShop.Models.ViewModels;

namespace CoffeeShop.Models.Api;

public record ApiLoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public record ApiLoginResponse(
    string Token,
    DateTime ExpiresAtUtc,
    string UserId,
    string Email,
    string FullName,
    List<string> Roles);

public record ApiProductSizeDto(
    [Required, MaxLength(20)] string SizeName,
    [Range(0, 10000000)] decimal Price,
    int DisplayOrder = 0);

public class ApiProductUpsertRequest
{
    [Required]
    public int CategoryId { get; set; }

    [Required, MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    [Range(0, 10000000)]
    public decimal BasePrice { get; set; }

    [MaxLength(300)]
    public string ImageUrl { get; set; } = "/images/seed/default-drink.svg";

    [MaxLength(20)]
    public string LiquidColorHex { get; set; } = "#4A2C18";

    public bool AllowTemperature { get; set; } = true;
    public bool AllowSugar { get; set; } = true;
    public bool AllowIce { get; set; } = true;
    public bool IsAvailable { get; set; } = true;
    public bool IsFeatured { get; set; } = false;

    public List<ApiProductSizeDto>? Sizes { get; set; }
}

public class ApiProductAvailabilityRequest
{
    public bool IsAvailable { get; set; }
}

public class ApiCreateOrderRequest
{
    [Required, MaxLength(120)]
    public string CustomerName { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Phone { get; set; }

    public OrderType OrderType { get; set; } = OrderType.TakeAway;
    public int? TableId { get; set; }

    [MaxLength(300)]
    public string? DeliveryAddress { get; set; }

    [MaxLength(30)]
    public string PaymentMethod { get; set; } = "CASH";

    public bool MarkPaidImmediately { get; set; } = false;

    [MaxLength(40)]
    public string? PromoCode { get; set; }

    [MaxLength(200)]
    public string? Note { get; set; }

    [MinLength(1)]
    public List<OrderRequestLineDto> Lines { get; set; } = new();
}

public record ApiChangeOrderStatusRequest(
    OrderStatus TargetStatus,
    [MaxLength(200)] string? Note);

public record ApiCancelOrderRequest(
    [Required, MaxLength(200)] string Reason);

public record ApiReservationCreateRequest(
    int TableId,
    [Required, MaxLength(120)] string CustomerName,
    [Required, MaxLength(20)] string Phone,
    DateTime ReservedAtLocal,
    [Range(1, 20)] int PartySize,
    [MaxLength(200)] string? Note);

public record ApiTableStatusRequest(TableStatus Status);

