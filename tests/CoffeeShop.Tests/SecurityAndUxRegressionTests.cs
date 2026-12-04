using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CoffeeShop.Authorization;
using CoffeeShop.Controllers;
using CoffeeShop.Data;
using CoffeeShop.Helpers;
using CoffeeShop.Hubs;
using CoffeeShop.Models.Entities;
using CoffeeShop.Models.Enums;
using CoffeeShop.Models.ViewModels;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CoffeeShop.Tests;

public class SecurityAndUxRegressionTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly SettingService _settingService;
    private readonly AuditService _auditService;
    private readonly RecordingHubContext _hub;
    private readonly TableService _tableService;
    private readonly PromotionService _promotionService;
    private readonly PricingService _pricingService;
    private readonly OrderService _orderService;

    public SecurityAndUxRegressionTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_conn)
            .Options;

        _db = new AppDbContext(opts);
        _db.Database.EnsureCreated();

        _cache = new MemoryCache(new MemoryCacheOptions());
        _settingService = new SettingService(_db, _cache);
        _auditService = new AuditService(_db, new HttpContextAccessor());
        _hub = new RecordingHubContext();
        _tableService = new TableService(_db, _settingService, _hub);
        _promotionService = new PromotionService(_db);
        _pricingService = new PricingService(_db, _settingService);
        _orderService = new OrderService(
            _db,
            _pricingService,
            _promotionService,
            new InventoryService(_db, _auditService),
            _settingService,
            _auditService,
            _hub,
            NullLogger<OrderService>.Instance);

        SeedFixture();
    }

    private void SeedFixture()
    {
        _db.SystemSettings.AddRange(
            new SystemSetting { Key = "ShopName", Value = "Đạt Mộc Coffee" },
            new SystemSetting { Key = "OpeningHours", Value = "07:00 - 22:00" },
            new SystemSetting { Key = "ReservationHoldMinutes", Value = "90" },
            new SystemSetting { Key = "ShippingFee", Value = "0" },
            new SystemSetting { Key = "FreeShippingThreshold", Value = "200000" });

        _db.PaymentMethods.Add(new PaymentMethodConfig
        {
            Code = "CASH",
            Name = "Tiền mặt",
            IsActive = true,
            DisplayOrder = 1
        });

        var cat = new Category { Id = 1, Name = "Cà phê", Slug = "ca-phe", IsActive = true };
        var top1 = new Topping { Id = 1, Name = "Trân châu trắng", Price = 8000, IsActive = true };
        var prod = new Product
        {
            Id = 1,
            CategoryId = 1,
            Name = "Bạc Xỉu",
            BasePrice = 39000,
            IsAvailable = true
        };
        prod.Sizes.Add(new ProductSize { SizeName = "S", Price = 39000, DisplayOrder = 1 });
        prod.Sizes.Add(new ProductSize { SizeName = "M", Price = 45000, DisplayOrder = 2 });
        prod.ProductToppings.Add(new ProductTopping { ProductId = 1, ToppingId = 1 });

        var table1 = new CafeTable { Id = 1, Code = "T1-01", Zone = "Tầng 1", Capacity = 4, Status = TableStatus.Available, IsActive = true, PosX = -2, PosY = 1 };
        var table2 = new CafeTable { Id = 2, Code = "T2-01", Zone = "Tầng 2", Capacity = 2, Status = TableStatus.Available, IsActive = true, PosX = 2, PosY = -1 };

        _db.Categories.Add(cat);
        _db.Toppings.Add(top1);
        _db.Products.Add(prod);
        _db.CafeTables.AddRange(table1, table2);
        _db.SaveChanges();
    }

    [Fact]
    public async Task PublicTables3D_ExcludesCustomerNamesReservationCodesAndActiveOrderIds_ForGuests_WhileStaffGetsFullInfo()
    {
        var openOrder = new Order
        {
            Id = 777,
            Code = "CF-INTERNAL-777",
            CustomerName = "Khách Nội Bộ",
            OrderType = OrderType.DineIn,
            Source = OrderSource.POS,
            Status = OrderStatus.Confirmed,
            PaymentMethod = "CASH",
            PaymentStatus = PaymentStatus.Unpaid,
            TableId = 1,
            Subtotal = 39000,
            Total = 39000,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var res = new TableReservation
        {
            TableId = 2,
            CustomerName = "Nguyễn Thị Bí Mật",
            Phone = "0987654321",
            PartySize = 2,
            ReservedAt = DateTime.UtcNow.AddMinutes(20),
            Status = ReservationStatus.Confirmed
        };
        _db.Orders.Add(openOrder);
        _db.TableReservations.Add(res);
        await _db.SaveChangesAsync();

        var publicTables = await _tableService.GetPublicTablesFor3DAsync();
        var jsonOpts = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        var publicJson = JsonSerializer.Serialize(publicTables, jsonOpts);

        Assert.Equal(2, publicTables.Count);
        Assert.DoesNotContain("Nguyễn Thị Bí Mật", publicJson);
        Assert.DoesNotContain("0987654321", publicJson);
        Assert.DoesNotContain("CF-INTERNAL-777", publicJson);
        Assert.DoesNotContain("777", publicJson);
        Assert.DoesNotContain("activeOrderId", publicJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("upcomingReservationInfo", publicJson, StringComparison.OrdinalIgnoreCase);

        var apiCtrl = new RealtimeApiController(
            _db,
            _tableService,
            _settingService,
            new VietQrService(),
            _orderService,
            _hub,
            new ConfigurationBuilder().Build());

        // Guest request
        apiCtrl.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };
        var guestOk = Assert.IsType<OkObjectResult>(await apiCtrl.GetTables3D());
        var guestPayload = Assert.IsAssignableFrom<List<PublicTable3DDto>>(guestOk.Value);
        Assert.Equal(2, guestPayload.Count);

        // Staff request keeps operational details
        apiCtrl.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.Role, AppRoles.Staff)
                }, "TestAuth"))
            }
        };
        var staffOk = Assert.IsType<OkObjectResult>(await apiCtrl.GetTables3D());
        var staffPayload = Assert.IsAssignableFrom<List<Table3DDto>>(staffOk.Value);
        Assert.Contains(staffPayload, t => t.ActiveOrderId == 777 && t.ActiveOrderCode == "CF-INTERNAL-777");
        Assert.Contains(staffPayload, t => t.UpcomingReservationInfo != null && t.UpcomingReservationInfo.Contains("Nguyễn Thị Bí Mật"));
    }

    [Fact]
    public async Task ForwardedHeadersConfigurator_PreservesHttpsBehindTrustedRenderProxy_AndIgnoresUntrustedPublicIp()
    {
        var opts = new ForwardedHeadersOptions();
        ForwardedHeadersConfigurator.Configure(opts);

        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask,
            NullLoggerFactory.Instance,
            Options.Create(opts));

        // Trusted Render proxy IP (100.64.0.0/10 CGNAT / internal proxy)
        var trustedCtx = new DefaultHttpContext();
        trustedCtx.Connection.RemoteIpAddress = IPAddress.Parse("100.64.0.12");
        trustedCtx.Request.Scheme = "http";
        trustedCtx.Request.Host = new HostString("datmoccoffee.onrender.com");
        trustedCtx.Request.Headers["X-Forwarded-Proto"] = "https";
        trustedCtx.Request.Headers["X-Forwarded-For"] = "203.113.10.5";

        await middleware.Invoke(trustedCtx);
        Assert.Equal("https", trustedCtx.Request.Scheme);

        // Untrusted arbitrary internet IP must NOT spoof HTTPS or client IP
        var untrustedCtx = new DefaultHttpContext();
        untrustedCtx.Connection.RemoteIpAddress = IPAddress.Parse("8.8.8.8");
        untrustedCtx.Request.Scheme = "http";
        untrustedCtx.Request.Host = new HostString("datmoccoffee.onrender.com");
        untrustedCtx.Request.Headers["X-Forwarded-Proto"] = "https";

        await middleware.Invoke(untrustedCtx);
        Assert.Equal("http", untrustedCtx.Request.Scheme);
    }

    [Fact]
    public async Task PromotionService_EvaluatesMinOrderThresholdExpiredAndQtyChangeAccurately()
    {
        _db.Promotions.AddRange(
            new Promotion
            {
                Code = "GIAM20K",
                Name = "Giảm 20.000 đ cho đơn từ 100.000 đ",
                Type = PromotionType.FixedAmount,
                Value = 20000m,
                MinOrderValue = 100000m,
                IsActive = true,
                StartAt = DateTime.UtcNow.AddDays(-1),
                EndAt = DateTime.UtcNow.AddDays(7)
            },
            new Promotion
            {
                Code = "HETHAN20",
                Name = "Mã hết hạn",
                Type = PromotionType.FixedAmount,
                Value = 20000m,
                MinOrderValue = 50000m,
                IsActive = true,
                StartAt = DateTime.UtcNow.AddDays(-10),
                EndAt = DateTime.UtcNow.AddDays(-1)
            });
        await _db.SaveChangesAsync();

        // Below threshold (99,000 đ)
        var below = await _promotionService.ValidateAndCalculateAsync("GIAM20K", 99000m, null);
        Assert.False(below.IsValid);
        Assert.Equal(0m, below.DiscountAmount);

        // Exact threshold (100,000 đ)
        var exact = await _promotionService.ValidateAndCalculateAsync("GIAM20K", 100000m, null);
        Assert.True(exact.IsValid);
        Assert.Equal(20000m, exact.DiscountAmount);

        // Expired promo
        var expired = await _promotionService.ValidateAndCalculateAsync("HETHAN20", 120000m, null);
        Assert.False(expired.IsValid);

        // Recalculation after qty change: 1 x 50k -> invalid; 2 x 50k -> valid 20k discount
        var qty1 = await _promotionService.ValidateAndCalculateAsync("GIAM20K", 50000m, null);
        var qty2 = await _promotionService.ValidateAndCalculateAsync("GIAM20K", 100000m, null);
        Assert.False(qty1.IsValid);
        Assert.True(qty2.IsValid);
        Assert.Equal(20000m, qty2.DiscountAmount);
    }

    [Fact]
    public async Task ReservationPost_ValidatesOpeningHoursCapacityConflictsIdempotency_AndSanitizesSignalR()
    {
        var userMgr = CreateStubUserManager();
        var controller = new HomeController(_db, _settingService, _tableService, userMgr, _hub);
        var session = new FakeSession();
        var httpContext = new DefaultHttpContext { Session = session };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new FakeTempDataProvider());
        controller.Url = new FakeUrlHelper();

        var tomorrow = DateTime.UtcNow.AddHours(7).Date.AddDays(1);

        // 1. Outside opening hours (23:30) -> rejected
        var outsideRes = await controller.Reservation(new ReservationCreateVm
        {
            TableId = 1,
            CustomerName = "Khách Đêm",
            Phone = "0912345678",
            PartySize = 2,
            ReservedAtLocal = tomorrow.AddHours(23).AddMinutes(30)
        });
        Assert.IsType<ViewResult>(outsideRes);
        Assert.False(controller.ModelState.IsValid);

        // 2. Over capacity (8 guests for 4-seat table) -> rejected
        controller.ModelState.Clear();
        var overCapRes = await controller.Reservation(new ReservationCreateVm
        {
            TableId = 1,
            CustomerName = "Đoàn Đông",
            Phone = "0912345678",
            PartySize = 8,
            ReservedAtLocal = tomorrow.AddHours(19)
        });
        Assert.IsType<ViewResult>(overCapRes);
        Assert.False(controller.ModelState.IsValid);

        // 3. Valid reservation at 19:00 tomorrow + Idempotency resubmit
        controller.ModelState.Clear();
        var token = "res-token-unique-1";
        var validVm = new ReservationCreateVm
        {
            TableId = 1,
            CustomerName = "Trần Minh Tuấn",
            Phone = "0912345678",
            PartySize = 3,
            ReservedAtLocal = tomorrow.AddHours(19),
            IdempotencyToken = token
        };
        var okRes = await controller.Reservation(validVm);
        Assert.IsType<RedirectToActionResult>(okRes);
        Assert.Equal(1, await _db.TableReservations.CountAsync());

        // Check SignalR: Clients.All must NOT contain CustomerName, while StaffGroup gets StaffReservationCreated
        var publicBroadcast = Assert.Single(_hub.AllCalls);
        Assert.Equal("TableStatusChanged", publicBroadcast.Method);
        var signalrJsonOpts = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        var publicJson = JsonSerializer.Serialize(publicBroadcast.Args[0], signalrJsonOpts);
        Assert.DoesNotContain("Trần Minh Tuấn", publicJson);
        Assert.DoesNotContain("RES-", publicJson);

        var staffBroadcast = Assert.Single(_hub.GroupCalls, c => c.GroupName == OrderHub.StaffGroup && c.Method == "StaffReservationCreated");
        var staffJson = JsonSerializer.Serialize(staffBroadcast.Args[0], signalrJsonOpts);
        Assert.Contains("Trần Minh Tuấn", staffJson);

        // Resubmit same IdempotencyToken -> still only 1 reservation
        var dupTokenRes = await controller.Reservation(validVm);
        Assert.IsType<RedirectToActionResult>(dupTokenRes);
        Assert.Equal(1, await _db.TableReservations.CountAsync());

        // 4. Different customer / new token trying conflicting slot on Table 1 -> rejected
        controller.ModelState.Clear();
        var conflictRes = await controller.Reservation(new ReservationCreateVm
        {
            TableId = 1,
            CustomerName = "Khách Khác",
            Phone = "0988111222",
            PartySize = 2,
            ReservedAtLocal = tomorrow.AddHours(19).AddMinutes(15),
            IdempotencyToken = "res-token-different-2"
        });
        Assert.IsType<ViewResult>(conflictRes);
        Assert.False(controller.ModelState.IsValid);
        Assert.Equal(1, await _db.TableReservations.CountAsync());
    }

    [Fact]
    public async Task CheckoutIdempotency_And_CustomerOrderIsolation_EnforcedCleanly()
    {
        var userA = new ApplicationUser { Id = "cust-a", UserName = "a@local", Email = "a@local", FullName = "Khách A" };
        var userB = new ApplicationUser { Id = "cust-b", UserName = "b@local", Email = "b@local", FullName = "Khách B" };
        _db.Users.AddRange(userA, userB);
        await _db.SaveChangesAsync();

        var httpA = new DefaultHttpContext
        {
            Session = new FakeSession(),
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userA.Id),
                new Claim(ClaimTypes.Role, AppRoles.Customer)
            }, "TestAuth"))
        };
        var cartServiceA = new CartService(new FixedHttpContextAccessor(httpA), _pricingService, _promotionService);
        cartServiceA.AddItem(new OrderRequestLineDto { ProductId = 1, SizeName = "S", ToppingIds = new List<int> { 1 }, Quantity = 1 });

        var checkoutCtrl = new CartCheckoutController(
            _db,
            cartServiceA,
            _orderService,
            _settingService,
            _tableService,
            CreateStubUserManager(userA));
        checkoutCtrl.ControllerContext = new ControllerContext { HttpContext = httpA };
        checkoutCtrl.TempData = new TempDataDictionary(httpA, new FakeTempDataProvider());
        checkoutCtrl.Url = new FakeUrlHelper();

        var form = new CheckoutFormVm
        {
            CustomerName = "Khách A",
            Phone = "0912345678",
            OrderType = OrderType.TakeAway,
            PaymentMethod = "CASH",
            IdempotencyToken = "chk-idemp-123"
        };

        var firstPost = await checkoutCtrl.PlaceOrder(form);
        var redirect1 = Assert.IsType<RedirectToActionResult>(firstPost);
        Assert.Equal("Success", redirect1.ActionName);
        var createdCode = Assert.IsType<string>(redirect1.RouteValues!["code"]);
        Assert.Equal(1, await _db.Orders.CountAsync());

        // Second submission with same IdempotencyToken (even after cart cleared) redirects to the same order Success view
        var secondPost = await checkoutCtrl.PlaceOrder(form);
        var redirect2 = Assert.IsType<RedirectToActionResult>(secondPost);
        Assert.Equal("Success", redirect2.ActionName);
        Assert.Equal(createdCode, redirect2.RouteValues!["code"]);
        Assert.Equal(1, await _db.Orders.CountAsync());

        // Customer B cannot view Customer A's order detail
        var httpB = new DefaultHttpContext
        {
            Session = new FakeSession(),
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userB.Id),
                new Claim(ClaimTypes.Role, AppRoles.Customer)
            }, "TestAuth"))
        };
        var portalB = new CustomerPortalController(
            _db,
            _orderService,
            new CartService(new FixedHttpContextAccessor(httpB), _pricingService, _promotionService),
            _settingService,
            CreateStubUserManager(userB),
            new FakeWebHostEnv());
        portalB.ControllerContext = new ControllerContext { HttpContext = httpB };

        var detailResB = await portalB.OrderDetail(createdCode);
        var denyRedirect = Assert.IsType<RedirectResult>(detailResB);
        Assert.Equal("/menu", denyRedirect.Url);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
        _cache.Dispose();
    }

    private static StubUserManager CreateStubUserManager(ApplicationUser? currentUser = null)
        => new(currentUser);

    private sealed class StubUserManager : UserManager<ApplicationUser>
    {
        private readonly ApplicationUser? _current;

        public StubUserManager(ApplicationUser? current = null)
            : base(new StubUserStore(), Microsoft.Extensions.Options.Options.Create(new IdentityOptions()), new PasswordHasher<ApplicationUser>(),
                Array.Empty<IUserValidator<ApplicationUser>>(), Array.Empty<IPasswordValidator<ApplicationUser>>(),
                new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!, NullLogger<UserManager<ApplicationUser>>.Instance)
        {
            _current = current;
        }

        public override Task<ApplicationUser?> GetUserAsync(ClaimsPrincipal principal) => Task.FromResult(_current);
        public override string? GetUserId(ClaimsPrincipal principal) => _current?.Id ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    private sealed class StubUserStore : IUserStore<ApplicationUser>
    {
        public Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
        public void Dispose() { }
        public Task<ApplicationUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) => Task.FromResult<ApplicationUser?>(null);
        public Task<ApplicationUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => Task.FromResult<ApplicationUser?>(null);
        public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.NormalizedUserName);
        public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id);
        public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.UserName);
        public Task SetNormalizedUserNameAsync(ApplicationUser user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetUserNameAsync(ApplicationUser user, string? userName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
    }

    private sealed class FakeSession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new();
        public IEnumerable<string> Keys => _store.Keys;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public bool IsAvailable => true;
        public void Clear() => _store.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
    }

    private sealed class FakeTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private sealed class FakeUrlHelper : IUrlHelper
    {
        public ActionContext ActionContext { get; } = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        public string? Action(UrlActionContext actionContext) => "/";
        public string? Content(string? contentPath) => contentPath;
        public bool IsLocalUrl(string? url) => !string.IsNullOrEmpty(url) && url.StartsWith('/');
        public string? Link(string? routeName, object? values) => "/";
        public string? RouteUrl(UrlRouteContext routeContext) => "/";
    }

    private sealed class FixedHttpContextAccessor : IHttpContextAccessor
    {
        public FixedHttpContextAccessor(HttpContext ctx) => HttpContext = ctx;
        public HttpContext? HttpContext { get; set; }
    }

    private sealed class FakeWebHostEnv : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
        public string ApplicationName { get; set; } = "CoffeeShop";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
        public string ContentRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
    }

    private sealed class RecordingHubContext : IHubContext<OrderHub>
    {
        public List<(string? GroupName, string Method, object?[] Args)> Calls { get; } = new();
        public List<(string Method, object?[] Args)> AllCalls => Calls.Where(c => c.GroupName == null).Select(c => (c.Method, c.Args)).ToList();
        public List<(string? GroupName, string Method, object?[] Args)> GroupCalls => Calls.Where(c => c.GroupName != null).ToList();

        public IHubClients Clients { get; }
        public IGroupManager Groups => throw new NotImplementedException();

        public RecordingHubContext()
        {
            Clients = new RecordingClients(Calls);
        }

        private sealed class RecordingClients : IHubClients
        {
            private readonly List<(string? GroupName, string Method, object?[] Args)> _calls;
            public RecordingClients(List<(string? GroupName, string Method, object?[] Args)> calls) => _calls = calls;
            public IClientProxy All => new RecordingProxy(null, _calls);
            public IClientProxy Group(string groupName) => new RecordingProxy(groupName, _calls);
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => All;
            public IClientProxy Client(string connectionId) => All;
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => All;
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => All;
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => All;
            public IClientProxy User(string userId) => All;
            public IClientProxy Users(IReadOnlyList<string> userIds) => All;
        }

        private sealed class RecordingProxy : IClientProxy
        {
            private readonly string? _group;
            private readonly List<(string? GroupName, string Method, object?[] Args)> _calls;
            public RecordingProxy(string? group, List<(string? GroupName, string Method, object?[] Args)> calls)
            {
                _group = group;
                _calls = calls;
            }
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            {
                _calls.Add((_group, method, args));
                return Task.CompletedTask;
            }
        }
    }
}
