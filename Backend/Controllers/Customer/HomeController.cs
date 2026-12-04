using System.Text.RegularExpressions;
using CoffeeShop.Data;
using CoffeeShop.Helpers;
using CoffeeShop.Hubs;
using CoffeeShop.Models.Entities;
using CoffeeShop.Models.Enums;
using CoffeeShop.Models.ViewModels;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CoffeeShop.Controllers;

[AllowAnonymous]
public class HomeController : Controller
{
    private const string ResTokenSessionKey = "LastReservationIdempotencyToken";
    private static readonly SemaphoreSlim ReservationLock = new(1, 1);

    private readonly AppDbContext _db;
    private readonly ISettingService _settingService;
    private readonly ITableService _tableService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IHubContext<OrderHub> _hub;

    public HomeController(
        AppDbContext db,
        ISettingService settingService,
        ITableService tableService,
        UserManager<ApplicationUser> userManager,
        IHubContext<OrderHub> hub)
    {
        _db = db;
        _settingService = settingService;
        _tableService = tableService;
        _userManager = userManager;
        _hub = hub;
    }

    [HttpGet("/")]
    public async Task<IActionResult> Index()
    {
        var store = await _settingService.GetStoreSettingsAsync();
        var categories = await _db.Categories
            .AsNoTracking()
            .Where(c => !c.IsDeleted && c.IsActive)
            .OrderBy(c => c.DisplayOrder)
            .ToListAsync();

        var featuredRaw = await _db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Sizes)
            .Where(p => !p.IsDeleted && p.Category.IsActive && !p.Category.IsDeleted)
            .OrderByDescending(p => p.IsFeatured)
            .ThenByDescending(p => p.SoldCount)
            .Take(8)
            .ToListAsync();

        var featured = featuredRaw.Select(p =>
        {
            var firstSize = p.Sizes.OrderBy(s => s.DisplayOrder).FirstOrDefault();
            return new ProductCardVm
            {
                Id = p.Id,
                Name = p.Name,
                CategoryName = p.Category.Name,
                Description = p.Description,
                ImageUrl = p.ImageUrl,
                DisplayPrice = firstSize?.Price ?? p.BasePrice,
                DefaultSizeName = firstSize?.SizeName,
                IsAvailable = p.IsAvailable,
                IsFeatured = p.IsFeatured,
                SoldCount = p.SoldCount,
                LiquidColorHex = p.LiquidColorHex
            };
        }).ToList();

        var now = DateTime.UtcNow;
        var promos = await _db.Promotions
            .AsNoTracking()
            .Where(p => !p.IsDeleted && p.IsActive && p.StartAt <= now && p.EndAt >= now && (p.UsageLimit == 0 || p.UsedCount < p.UsageLimit))
            .OrderBy(p => p.EndAt)
            .Take(4)
            .ToListAsync();

        var tables3D = await _tableService.GetPublicTablesFor3DAsync();

        return View(new HomeIndexVm
        {
            Store = store,
            Categories = categories,
            FeaturedProducts = featured,
            ActivePromotions = promos,
            Tables3D = tables3D
        });
    }

    [HttpGet("/about")]
    public async Task<IActionResult> About()
    {
        var store = await _settingService.GetStoreSettingsAsync();
        ViewBag.Tables3D = await _tableService.GetPublicTablesFor3DAsync();
        return View(store);
    }

    [HttpGet("/contact")]
    public async Task<IActionResult> Contact()
    {
        var store = await _settingService.GetStoreSettingsAsync();
        return View(store);
    }

    [HttpGet("/reservation")]
    public async Task<IActionResult> Reservation(string? lookupPhone = null, int? resId = null, int? tableId = null)
    {
        var defaultLocal = FormatHelper.VnNow().AddHours(1);
        defaultLocal = new DateTime(defaultLocal.Year, defaultLocal.Month, defaultLocal.Day, defaultLocal.Hour, 0, 0);
        var defaultUtc = DateTime.SpecifyKind(defaultLocal.AddHours(-7), DateTimeKind.Utc);

        var tables = await _tableService.GetPublicTablesFor3DAsync(null, defaultUtc);
        ViewBag.Tables3D = tables;

        var vm = new ReservationCreateVm
        {
            ReservedAtLocal = defaultLocal,
            PartySize = 2,
            TableId = (tableId.HasValue && tables.Any(t => t.Id == tableId.Value && t.Status == TableStatus.Available))
                ? tableId.Value
                : 0
        };

        if (User.Identity?.IsAuthenticated == true)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user != null)
            {
                vm.CustomerName = user.FullName;
                vm.Phone = user.Phone ?? "";
                if (string.IsNullOrWhiteSpace(lookupPhone))
                    lookupPhone = user.Phone;
            }
        }

        if (string.IsNullOrWhiteSpace(lookupPhone))
        {
            lookupPhone = HttpContext.Session.GetString("LastReservationPhone");
        }
        resId ??= HttpContext.Session.GetInt32("LastReservationId");

        if (!string.IsNullOrWhiteSpace(lookupPhone) || resId.HasValue)
        {
            var cleanLookup = lookupPhone?.Trim();
            var myReservations = await _db.TableReservations
                .AsNoTracking()
                .Include(r => r.Table)
                .Where(r => (!string.IsNullOrWhiteSpace(cleanLookup) && r.Phone == cleanLookup) ||
                            (resId.HasValue && r.Id == resId.Value))
                .OrderByDescending(r => r.ReservedAt)
                .Take(5)
                .ToListAsync();

            ViewBag.MyReservations = myReservations;
            ViewBag.LookupPhone = cleanLookup;
            ViewBag.HighlightResId = resId;
        }

        return View(vm);
    }

    [HttpPost("/reservation")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reservation(ReservationCreateVm model)
    {
        var lastToken = HttpContext.Session.GetString(ResTokenSessionKey);
        if (!string.IsNullOrWhiteSpace(model.IdempotencyToken) && lastToken == model.IdempotencyToken)
        {
            var savedResId = HttpContext.Session.GetInt32("LastReservationId");
            var savedPhone = HttpContext.Session.GetString("LastReservationPhone");
            return RedirectToAction(nameof(Reservation), new { resId = savedResId, lookupPhone = savedPhone });
        }

        var reservedUtc = DateTime.SpecifyKind(model.ReservedAtLocal.AddHours(-7), DateTimeKind.Utc);
        var tables = await _tableService.GetPublicTablesFor3DAsync(null, reservedUtc);
        ViewBag.Tables3D = tables;

        if (!ModelState.IsValid)
            return View(model);

        var store = await _settingService.GetStoreSettingsAsync();
        var (openTime, closeTime) = ParseOpeningHours(store.OpeningHours);
        var arrivalTime = model.ReservedAtLocal.TimeOfDay;
        if (arrivalTime < openTime || arrivalTime > closeTime)
        {
            ModelState.AddModelError(
                nameof(model.ReservedAtLocal),
                $"Quán chỉ nhận đặt bàn trong khung giờ mở cửa ({openTime:hh\\:mm} – {closeTime:hh\\:mm}).");
            return View(model);
        }

        var table = await _db.CafeTables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == model.TableId && !t.IsDeleted && t.IsActive);
        if (table == null)
        {
            ModelState.AddModelError(nameof(model.TableId), "Bàn bạn chọn không hợp lệ.");
            return View(model);
        }

        if (reservedUtc < DateTime.UtcNow.AddMinutes(10))
        {
            ModelState.AddModelError(nameof(model.ReservedAtLocal), "Vui lòng chọn thời gian đến từ 10 phút tới trở đi.");
            return View(model);
        }

        if (model.PartySize > table.Capacity + 2)
        {
            ModelState.AddModelError(nameof(model.PartySize), $"Bàn {table.Code} có sức chứa chuẩn {table.Capacity} khách (tối đa ghép thêm 2 ghế). Với đoàn {model.PartySize} khách, vui lòng chọn bàn lớn hơn.");
            return View(model);
        }

        TableReservation newRes;
        await ReservationLock.WaitAsync();
        try
        {
            var (hasConflict, conflictMsg) = await _tableService.CheckReservationConflictAsync(table.Id, reservedUtc);
            if (hasConflict)
            {
                ModelState.AddModelError(nameof(model.TableId), conflictMsg ?? "Bàn này đã có lịch đặt trong khung giờ bạn chọn.");
                return View(model);
            }

            newRes = new TableReservation
            {
                TableId = table.Id,
                CustomerName = FormatHelper.SanitizeNote(model.CustomerName, 120),
                Phone = model.Phone.Trim(),
                PartySize = model.PartySize,
                ReservedAt = reservedUtc,
                Status = ReservationStatus.Confirmed, // Tự động xác nhận giữ chỗ trên sơ đồ thực tế nếu khung giờ hợp lệ
                Note = FormatHelper.SanitizeNote(model.Note, 200),
                CreatedAt = DateTime.UtcNow
            };

            _db.TableReservations.Add(newRes);
            await _db.SaveChangesAsync();
        }
        finally
        {
            ReservationLock.Release();
        }

        if (!string.IsNullOrWhiteSpace(model.IdempotencyToken))
        {
            HttpContext.Session.SetString(ResTokenSessionKey, model.IdempotencyToken);
        }
        HttpContext.Session.SetInt32("LastReservationId", newRes.Id);
        HttpContext.Session.SetString("LastReservationPhone", newRes.Phone);

        await _hub.Clients.All.SendAsync("TableStatusChanged", new
        {
            tableId = table.Id,
            reservationCreated = true,
            tableCode = table.Code
        });

        await _hub.Clients.Group(OrderHub.StaffGroup).SendAsync("StaffReservationCreated", new
        {
            tableId = table.Id,
            reservationCreated = true,
            reservationCode = $"RES-{newRes.Id:D4}",
            customerName = newRes.CustomerName,
            tableCode = table.Code,
            reservedAt = model.ReservedAtLocal.ToString("HH:mm dd/MM")
        });

        TempData["ToastSuccess"] = $"Đặt bàn thành công! Mã vé: RES-{newRes.Id:D4} • Bàn {table.Code} ({table.Zone}) lúc {model.ReservedAtLocal:HH:mm dd/MM/yyyy}.";
        return RedirectToAction(nameof(Reservation), new { resId = newRes.Id, lookupPhone = newRes.Phone });
    }

    private static (TimeSpan Open, TimeSpan Close) ParseOpeningHours(string? openingHours)
    {
        if (!string.IsNullOrWhiteSpace(openingHours))
        {
            var match = Regex.Match(openingHours, @"(\d{1,2}):(\d{2})\s*[-–]\s*(\d{1,2}):(\d{2})");
            if (match.Success &&
                int.TryParse(match.Groups[1].Value, out int openH) &&
                int.TryParse(match.Groups[2].Value, out int openM) &&
                int.TryParse(match.Groups[3].Value, out int closeH) &&
                int.TryParse(match.Groups[4].Value, out int closeM))
            {
                return (new TimeSpan(Math.Clamp(openH, 0, 23), Math.Clamp(openM, 0, 59), 0),
                        new TimeSpan(Math.Clamp(closeH, 0, 23), Math.Clamp(closeM, 0, 59), 0));
            }
        }
        return (new TimeSpan(7, 0, 0), new TimeSpan(22, 0, 0));
    }
}
