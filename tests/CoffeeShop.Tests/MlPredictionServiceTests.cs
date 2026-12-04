using CoffeeShop.Data;
using CoffeeShop.Models.Entities;
using CoffeeShop.Models.Enums;
using CoffeeShop.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CoffeeShop.Tests;

public class MlPredictionServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly ServiceProvider _provider;
    private readonly MlPredictionService _mlService;

    public MlPredictionServiceTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(opt => opt.UseSqlite(_conn));
        _provider = services.BuildServiceProvider();

        using (var scope = _provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.EnsureCreated();
            SeedTestSales(db);
        }

        _mlService = new MlPredictionService(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<MlPredictionService>.Instance);
    }

    private static void SeedTestSales(AppDbContext db)
    {
        var cat1 = new Category { Id = 1, Name = "Cà phê", Slug = "ca-phe" };
        var cat2 = new Category { Id = 2, Name = "Bánh ngọt", Slug = "banh-ngot" };
        db.Categories.AddRange(cat1, cat2);

        var p1 = new Product { Id = 1, CategoryId = 1, Name = "Cà phê Sữa", BasePrice = 35000, SoldCount = 40 };
        var p2 = new Product { Id = 2, CategoryId = 1, Name = "Bạc Xỉu", BasePrice = 39000, SoldCount = 30 };
        var p3 = new Product { Id = 3, CategoryId = 2, Name = "Croissant Bơ", BasePrice = 42000, SoldCount = 28 };
        var p4 = new Product { Id = 4, CategoryId = 2, Name = "Tiramisu", BasePrice = 49000, SoldCount = 25 };
        var p5 = new Product { Id = 5, CategoryId = 1, Name = "Trà Đào Cam Sả", BasePrice = 45000, SoldCount = 20 };
        db.Products.AddRange(p1, p2, p3, p4, p5);

        db.ProductSizes.AddRange(
            new ProductSize { ProductId = 1, SizeName = "M", Price = 35000 },
            new ProductSize { ProductId = 2, SizeName = "M", Price = 39000 },
            new ProductSize { ProductId = 3, SizeName = "Phần", Price = 42000 },
            new ProductSize { ProductId = 4, SizeName = "Phần", Price = 49000 },
            new ProductSize { ProductId = 5, SizeName = "M", Price = 45000 }
        );

        var baseDay = new DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);
        int orderIdx = 1;

        // Seed 22 ngày liên tục + các đơn mua kèm để huấn luyện cả SSA & Matrix Factorization
        for (int d = 0; d < 22; d++)
        {
            var created = baseDay.AddDays(d);
            decimal total = 200000m + (d % 5) * 35000m;
            var ord = new Order
            {
                Code = $"CF-ML-{orderIdx++:0000}",
                OrderType = OrderType.TakeAway,
                Source = OrderSource.POS,
                Status = OrderStatus.Completed,
                PaymentStatus = PaymentStatus.Paid,
                Subtotal = total,
                Total = total,
                CreatedAt = created,
                UpdatedAt = created
            };

            // Kết hợp đa dạng cặp sản phẩm
            if (d % 2 == 0)
            {
                ord.Items.Add(new OrderItem { ProductId = 1, ProductName = p1.Name, UnitPrice = 35000, Quantity = 2, LineTotal = 70000 });
                ord.Items.Add(new OrderItem { ProductId = 3, ProductName = p3.Name, UnitPrice = 42000, Quantity = 1, LineTotal = 42000 });
                ord.Items.Add(new OrderItem { ProductId = 4, ProductName = p4.Name, UnitPrice = 49000, Quantity = 1, LineTotal = 49000 });
            }
            else
            {
                ord.Items.Add(new OrderItem { ProductId = 2, ProductName = p2.Name, UnitPrice = 39000, Quantity = 2, LineTotal = 78000 });
                ord.Items.Add(new OrderItem { ProductId = 4, ProductName = p4.Name, UnitPrice = 49000, Quantity = 1, LineTotal = 49000 });
                ord.Items.Add(new OrderItem { ProductId = 5, ProductName = p5.Name, UnitPrice = 45000, Quantity = 1, LineTotal = 45000 });
            }

            db.Orders.Add(ord);
        }

        db.CafeTables.AddRange(
            new CafeTable { Id = 1, Code = "T1-01", Zone = "Tầng 1", Capacity = 2, Status = TableStatus.Available, IsActive = true },
            new CafeTable { Id = 2, Code = "T1-02", Zone = "Tầng 1", Capacity = 4, Status = TableStatus.Occupied, IsActive = true },
            new CafeTable { Id = 3, Code = "T2-01", Zone = "Tầng 2", Capacity = 4, Status = TableStatus.Available, IsActive = true }
        );

        db.SaveChanges();
    }

    [Fact]
    public async Task ForecastRevenue_TrainsSsaAndReturnsHorizonPoints()
    {
        var forecast = await _mlService.ForecastRevenueAsync(7);

        Assert.Contains("SSA", forecast.Algorithm, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(22, forecast.TrainingDays);
        Assert.Equal(7, forecast.Forecast.Count);
        Assert.All(forecast.Forecast, pt =>
        {
            Assert.True(pt.PredictedRevenue >= 0m);
            Assert.True(pt.UpperBound >= pt.PredictedRevenue);
        });
        Assert.True(forecast.PredictedTotal > 0m);
    }

    [Fact]
    public async Task RecommendProducts_TrainsMatrixFactorizationAndExcludesSeedProduct()
    {
        var rec = await _mlService.RecommendProductsAsync(productId: 1, topN: 3);

        Assert.Contains("Matrix", rec.Algorithm, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, rec.Items.Count);
        Assert.DoesNotContain(rec.Items, x => x.ProductId == 1);
        Assert.All(rec.Items, item => Assert.True(item.Score > 0));
    }

    [Fact]
    public async Task Retrain_ReturnsSuccessDiagnostics()
    {
        var res = await _mlService.RetrainAsync();

        Assert.True(res.Success);
        Assert.Equal(22, res.OrdersAnalyzed);
        Assert.Equal(22, res.TrainingDays);
        Assert.True(res.CoPurchasePairs > 0);
    }

    [Fact]
    public async Task ChatAsync_ClassifiesBestSellerIntent_AndReturnsLiveProducts()
    {
        var reply = await _mlService.ChatAsync("Món nào bán chạy nhất quán?");

        Assert.Equal("BestSeller", reply.Intent);
        Assert.True(reply.Confidence > 0.3);
        Assert.NotEmpty(reply.Suggestions);
        Assert.Contains("Cà phê Sữa", reply.Reply);
    }

    [Fact]
    public async Task ChatAsync_ClassifiesTableAvailabilityIntent_AndReturnsTableInfo()
    {
        var reply = await _mlService.ChatAsync("Còn bàn trống tầng 1 không?");

        Assert.Equal("TableAvailability", reply.Intent);
        Assert.True(reply.Confidence > 0.3);
        Assert.Contains("2/3 bàn trống", reply.Reply);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _conn.Dispose();
    }
}
