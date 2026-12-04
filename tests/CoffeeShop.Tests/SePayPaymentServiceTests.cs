using CoffeeShop.Data;
using CoffeeShop.Hubs;
using CoffeeShop.Models.Entities;
using CoffeeShop.Models.Enums;
using CoffeeShop.Models.ViewModels;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CoffeeShop.Tests;

public class SePayPaymentServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly IConfiguration _config;
    private readonly SettingService _settingService;
    private readonly AuditService _auditService;
    private readonly SePayPaymentService _sePayService;

    public SePayPaymentServiceTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_conn)
            .Options;

        _db = new AppDbContext(opts);
        _db.Database.EnsureCreated();

        _cache = new MemoryCache(new MemoryCacheOptions());
        _config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SePay:Enabled"] = "true",
                ["SePay:UseSePayQr"] = "true",
                ["SePay:ApiKey"] = "config-fallback-secret",
                ["SePay:VerifyAccountNumber"] = "true",
                ["StoreSettings:BankCode"] = "ICB",
                ["StoreSettings:BankAccountNumber"] = "104878263950",
                ["StoreSettings:BankAccountHolder"] = "VO VAN THANH DAT"
            })
            .Build();

        _settingService = new SettingService(_db, _cache, _config);
        _auditService = new AuditService(_db, new HttpContextAccessor());
        _sePayService = new SePayPaymentService(
            _db,
            _settingService,
            _auditService,
            new FakeHubContext(),
            NullLogger<SePayPaymentService>.Instance);
    }

    private Order SeedOrder(string code = "CF-261204-0001", decimal total = 65000m, PaymentStatus paymentStatus = PaymentStatus.Unpaid)
    {
        var order = new Order
        {
            Code = code,
            CustomerName = "Nguyễn Văn A",
            Phone = "0901234567",
            OrderType = OrderType.TakeAway,
            Source = OrderSource.Online,
            Status = OrderStatus.Pending,
            PaymentMethod = "QR_BANK",
            PaymentStatus = paymentStatus,
            Subtotal = total,
            Total = total,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _db.Orders.Add(order);
        _db.SaveChanges();
        return order;
    }

    [Fact]
    public async Task ValidateApiKeyAsync_ChecksApikeyHeaderAndDbOverride()
    {
        Assert.False(await _sePayService.ValidateApiKeyAsync(null));
        Assert.False(await _sePayService.ValidateApiKeyAsync("Bearer config-fallback-secret"));
        Assert.False(await _sePayService.ValidateApiKeyAsync("Apikey wrong-secret"));
        Assert.True(await _sePayService.ValidateApiKeyAsync("Apikey config-fallback-secret"));
        Assert.True(await _sePayService.ValidateApiKeyAsync("apikey config-fallback-secret"));

        _db.SystemSettings.Add(new SystemSetting { Key = "SePayApiKey", Value = "db-override-secret" });
        await _db.SaveChangesAsync();

        Assert.False(await _sePayService.ValidateApiKeyAsync("Apikey config-fallback-secret"));
        Assert.True(await _sePayService.ValidateApiKeyAsync("Apikey db-override-secret"));
    }

    [Fact]
    public async Task ProcessWebhookAsync_MatchesCompactOrderCode_MarksPaidAndCreatesHistory()
    {
        var order = SeedOrder("CF-261204-0001", 65000m);

        var result = await _sePayService.ProcessWebhookAsync(new SePayWebhookPayload
        {
            Id = 900001,
            Gateway = "VietinBank",
            TransactionDate = "2026-12-04 14:30:00",
            AccountNumber = "104878263950",
            Code = null,
            Content = "SEVQR CF2612040001",
            TransferType = "in",
            Description = "SePay webhook",
            TransferAmount = 65000m,
            ReferenceCode = "FT263380001"
        });

        Assert.True(result.Success);
        Assert.False(result.Duplicate);
        Assert.Equal("Matched", result.MatchStatus);
        Assert.Equal("CF-261204-0001", result.OrderCode);

        var updatedOrder = await _db.Orders.AsNoTracking().FirstAsync(o => o.Id == order.Id);
        Assert.Equal(PaymentStatus.Paid, updatedOrder.PaymentStatus);
        Assert.NotNull(updatedOrder.PaidAt);

        Assert.Equal("SePay Auto (#900001)", updatedOrder.PaymentConfirmedBy);

        var tx = await _db.PaymentTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.SePayTransactionId == 900001);
        Assert.NotNull(tx);
        Assert.Equal(order.Id, tx!.OrderId);
        Assert.Equal("Matched", tx.MatchStatus);
        Assert.Equal("CF-261204-0001", tx.ExtractedCode);

        var histories = await _db.OrderStatusHistories.AsNoTracking().Where(h => h.OrderId == order.Id).ToListAsync();
        Assert.Single(histories);
        Assert.Equal("SePay Auto (#900001)", histories[0].ChangedBy);
        Assert.Contains("SePay xác nhận tự động", histories[0].Note);
    }

    [Fact]
    public async Task ProcessWebhookAsync_DuplicateSePayTransactionId_IsIdempotent()
    {
        var order = SeedOrder("CF-261204-0002", 45000m);
        var payload = new SePayWebhookPayload
        {
            Id = 900002,
            Gateway = "VietinBank",
            TransactionDate = "2026-12-04 14:35:00",
            AccountNumber = "104878263950",
            Content = "TT CF2612040002",
            TransferType = "in",
            TransferAmount = 45000m
        };

        var first = await _sePayService.ProcessWebhookAsync(payload);
        var second = await _sePayService.ProcessWebhookAsync(payload);

        Assert.True(first.Success);
        Assert.False(first.Duplicate);
        Assert.True(second.Success);
        Assert.True(second.Duplicate);
        Assert.Equal("Duplicate", second.MatchStatus);

        Assert.Equal(1, await _db.PaymentTransactions.CountAsync(t => t.SePayTransactionId == 900002));
        Assert.Equal(1, await _db.OrderStatusHistories.CountAsync(h => h.OrderId == order.Id));
    }

    [Fact]
    public async Task ProcessWebhookAsync_UnderpaidTransfer_KeepsOrderUnpaidAndRecordsWarning()
    {
        var order = SeedOrder("CF-261204-0003", 80000m);

        var result = await _sePayService.ProcessWebhookAsync(new SePayWebhookPayload
        {
            Id = 900003,
            Gateway = "VietinBank",
            TransactionDate = "2026-12-04 14:40:00",
            AccountNumber = "104878263950",
            Content = "TT CF2612040003",
            TransferType = "in",
            TransferAmount = 50000m
        });

        Assert.True(result.Success);
        Assert.Equal("Underpaid", result.MatchStatus);
        Assert.Equal("CF-261204-0003", result.OrderCode);

        var refreshed = await _db.Orders.AsNoTracking().FirstAsync(o => o.Id == order.Id);
        Assert.Equal(PaymentStatus.Unpaid, refreshed.PaymentStatus);
        Assert.Null(refreshed.PaidAt);

        var tx = await _db.PaymentTransactions.AsNoTracking().FirstAsync(t => t.SePayTransactionId == 900003);
        Assert.Equal("Underpaid", tx.MatchStatus);
        Assert.Equal(order.Id, tx.OrderId);
    }

    [Fact]
    public async Task ProcessWebhookAsync_OutgoingTransfer_IgnoredOut()
    {
        var order = SeedOrder("CF-261204-0004", 55000m);

        var result = await _sePayService.ProcessWebhookAsync(new SePayWebhookPayload
        {
            Id = 900004,
            Gateway = "VietinBank",
            TransactionDate = "2026-12-04 14:45:00",
            AccountNumber = "104878263950",
            Content = "TT CF2612040004",
            TransferType = "out",
            TransferAmount = 55000m
        });

        Assert.True(result.Success);
        Assert.Equal("IgnoredOut", result.MatchStatus);

        var refreshed = await _db.Orders.AsNoTracking().FirstAsync(o => o.Id == order.Id);
        Assert.Equal(PaymentStatus.Unpaid, refreshed.PaymentStatus);

        var tx = await _db.PaymentTransactions.AsNoTracking().FirstAsync(t => t.SePayTransactionId == 900004);
        Assert.Equal("IgnoredOut", tx.MatchStatus);
        Assert.Null(tx.OrderId);
    }

    [Fact]
    public void VietQrService_WhenUseSePayQrEnabled_GeneratesSePayUrlAndCompactReference()
    {
        var service = new VietQrService();
        var store = new StoreSettingsDto
        {
            BankName = "ICB - VietinBank",
            BankAccountNumber = "104878263950",
            BankAccountHolder = "VO VAN THANH DAT",
            UseSePayQr = true
        };

        var payload = service.GenerateOrderQr(store, 65000m, "CF-261204-0001");

        Assert.Equal("SEVQR CF2612040001", payload.TransferContent);
        Assert.StartsWith("https://qr.sepay.vn/img?acc=104878263950&bank=ICB", payload.QrImageUrl);
        Assert.Contains("amount=65000", payload.QrImageUrl);
        Assert.Contains("des=SEVQR%20CF2612040001", payload.QrImageUrl);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
        _cache.Dispose();
    }

    private sealed class FakeHubContext : IHubContext<OrderHub>
    {
        public IHubClients Clients { get; } = new FakeHubClients();
        public IGroupManager Groups => throw new NotImplementedException();
    }

    private sealed class FakeHubClients : IHubClients
    {
        private readonly IClientProxy _proxy = new FakeClientProxy();
        public IClientProxy All => _proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Client(string connectionId) => _proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => _proxy;
        public IClientProxy Group(string groupName) => _proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => _proxy;
        public IClientProxy User(string userId) => _proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => _proxy;
    }

    private sealed class FakeClientProxy : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}

