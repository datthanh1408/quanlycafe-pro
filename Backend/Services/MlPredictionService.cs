using System.Diagnostics;
using CoffeeShop.Data;
using CoffeeShop.Helpers;
using CoffeeShop.Models.Api;
using CoffeeShop.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using Microsoft.ML.Transforms.TimeSeries;

namespace CoffeeShop.Services;

public interface IMlPredictionService
{
    Task<RevenueForecastResponseDto> ForecastRevenueAsync(int horizonDays = 7);
    Task<RecommendationResponseDto> RecommendProductsAsync(int? productId = null, IReadOnlyCollection<int>? cartProductIds = null, int topN = 4);
    Task<ApiChatResponseDto> ChatAsync(string message);
    Task<MlRetrainResponseDto> RetrainAsync();
}

public class MlPredictionService : IMlPredictionService
{
    private const int MaxForecastHorizon = 14;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MlPredictionService> _logger;
    private readonly SemaphoreSlim _trainLock = new(1, 1);
    private readonly object _predictLock = new();

    private MLContext _ml = new(seed: 42);
    private bool _isTrained = false;
    private DateTime _trainedAtUtc;
    private int _ordersAnalyzed;
    private int _trainingDays;
    private int _coPurchasePairs;

    // Cached SSA Time-Series state
    private string _ssaAlgorithm = "ML.NET SSA Time-Series (ForecastBySsa)";
    private string _lastObservedDate = string.Empty;
    private List<HistoricalRevenuePointDto> _historicalRevenue = new();
    private List<RevenueForecastPointDto> _cachedForecast14 = new();

    // Cached Matrix Factorization state
    private string _mfAlgorithm = "ML.NET Matrix Factorization Recommender";
    private PredictionEngine<CoPurchaseInput, CoPurchasePrediction>? _mfEngine;
    private HashSet<int> _trainedProductIds = new();
    private Dictionary<(int, int), int> _pairCounts = new();

    // Cached Chat Intent Multiclass Classifier state
    private PredictionEngine<ChatIntentInput, ChatIntentPrediction>? _chatEngine;

    public MlPredictionService(IServiceScopeFactory scopeFactory, ILogger<MlPredictionService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<RevenueForecastResponseDto> ForecastRevenueAsync(int horizonDays = 7)
    {
        await EnsureTrainedAsync();
        int takeDays = Math.Clamp(horizonDays, 1, MaxForecastHorizon);

        List<HistoricalRevenuePointDto> historicalCopy;
        List<RevenueForecastPointDto> forecastSlice;
        DateTime trainedAt;
        int trainingDays;
        string lastDate;
        string algo;

        lock (_predictLock)
        {
            historicalCopy = _historicalRevenue.ToList();
            forecastSlice = _cachedForecast14.Take(takeDays).ToList();
            trainedAt = _trainedAtUtc;
            trainingDays = _trainingDays;
            lastDate = _lastObservedDate;
            algo = _ssaAlgorithm;
        }

        decimal totalPredicted = forecastSlice.Sum(f => f.PredictedRevenue);
        decimal avgDaily = forecastSlice.Count > 0
            ? Math.Round(totalPredicted / forecastSlice.Count, 0, MidpointRounding.AwayFromZero)
            : 0m;

        return new RevenueForecastResponseDto
        {
            Algorithm = algo,
            TrainedAtUtc = trainedAt,
            TrainingDays = trainingDays,
            LastObservedDate = lastDate,
            PredictedTotal = totalPredicted,
            AvgDailyForecast = avgDaily,
            Historical = historicalCopy,
            Forecast = forecastSlice
        };
    }

    public async Task<RecommendationResponseDto> RecommendProductsAsync(
        int? productId = null,
        IReadOnlyCollection<int>? cartProductIds = null,
        int topN = 4)
    {
        await EnsureTrainedAsync();
        topN = Math.Clamp(topN, 1, 12);

        var seedIds = new List<int>();
        if (productId.HasValue && productId.Value > 0)
        {
            seedIds.Add(productId.Value);
        }
        if (cartProductIds != null)
        {
            foreach (var id in cartProductIds)
            {
                if (id > 0 && !seedIds.Contains(id))
                {
                    seedIds.Add(id);
                }
            }
        }

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var activeProducts = await db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Sizes)
            .Where(p => !p.IsDeleted && p.IsAvailable)
            .OrderByDescending(p => p.IsFeatured)
            .ThenByDescending(p => p.SoldCount)
            .ToListAsync();

        var candidates = activeProducts
            .Where(p => !seedIds.Contains(p.Id))
            .ToList();

        var scored = new List<ProductRecommendationDto>();

        foreach (var cand in candidates)
        {
            double mlScore = 0;
            bool usedMl = false;
            int coCount = 0;

            lock (_predictLock)
            {
                if (_mfEngine != null && seedIds.Count > 0)
                {
                    var validSeeds = seedIds.Where(s => _trainedProductIds.Contains(s)).ToList();
                    if (validSeeds.Count > 0 && _trainedProductIds.Contains(cand.Id))
                    {
                        double sum = 0;
                        foreach (var seed in validSeeds)
                        {
                            var pred = _mfEngine.Predict(new CoPurchaseInput
                            {
                                ProductId = seed,
                                CoProductId = cand.Id
                            });
                            if (!float.IsNaN(pred.Score) && !float.IsInfinity(pred.Score))
                            {
                                sum += Math.Max(0, pred.Score);
                            }
                            if (_pairCounts.TryGetValue((seed, cand.Id), out var cnt))
                            {
                                coCount += cnt;
                            }
                        }
                        mlScore = sum / validSeeds.Count;
                        usedMl = true;
                    }
                }
            }

            var orderedSizes = cand.Sizes.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Price).ToList();
            var displayPrice = orderedSizes.Count > 0 ? orderedSizes[0].Price : cand.BasePrice;
            var defaultSize = orderedSizes.Count > 0 ? orderedSizes[0].SizeName : string.Empty;

            // Kết hợp điểm ML Matrix Factorization + độ phổ biến nhẹ để phá thế cân bằng
            double finalScore = usedMl
                ? Math.Round(mlScore + Math.Min(0.15, cand.SoldCount * 0.002), 3)
                : Math.Round(0.1 + Math.Min(0.8, cand.SoldCount * 0.01) + (cand.IsFeatured ? 0.15 : 0), 3);

            string reason = coCount > 0
                ? $"Thường được gọi kèm ({coCount} đơn gần đây)"
                : (usedMl ? "Gợi ý tương đồng từ Matrix Factorization" : "Món nổi bật được yêu thích");

            scored.Add(new ProductRecommendationDto
            {
                ProductId = cand.Id,
                Name = cand.Name,
                CategoryName = cand.Category?.Name ?? string.Empty,
                ImageUrl = cand.ImageUrl,
                DisplayPrice = displayPrice,
                DefaultSizeName = defaultSize,
                Score = finalScore,
                Source = usedMl ? "ML.NET MatrixFactorization" : "PopularityFallback",
                Reason = reason
            });
        }

        var topItems = scored
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.ProductId)
            .Take(topN)
            .ToList();

        DateTime trainedAt;
        string algo;
        lock (_predictLock)
        {
            trainedAt = _trainedAtUtc;
            algo = _mfAlgorithm;
        }

        return new RecommendationResponseDto
        {
            Algorithm = algo,
            TrainedAtUtc = trainedAt,
            SeedProductIds = seedIds,
            Items = topItems
        };
    }

    public async Task<MlRetrainResponseDto> RetrainAsync()
    {
        return await TrainModelsCoreAsync();
    }

    public async Task<ApiChatResponseDto> ChatAsync(string message)
    {
        await EnsureTrainedAsync();

        var normalized = NormalizeChatText(message);
        string intent = "Greeting";
        double confidence = 0.85;

        lock (_predictLock)
        {
            if (_chatEngine != null && !string.IsNullOrWhiteSpace(normalized))
            {
                var pred = _chatEngine.Predict(new ChatIntentInput { NormalizedText = normalized });
                if (!string.IsNullOrWhiteSpace(pred.PredictedIntent))
                {
                    intent = pred.PredictedIntent;
                }
                if (pred.Scores != null && pred.Scores.Length > 0)
                {
                    confidence = Math.Round(pred.Scores.Max(), 3);
                }
            }
        }

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var defaultQuick = new List<string>
        {
            "Món nào bán chạy nhất?",
            "Còn bàn trống không?",
            "Có mã giảm giá gì?",
            "Giờ mở cửa & địa chỉ?"
        };

        var resp = new ApiChatResponseDto
        {
            Intent = intent,
            Confidence = confidence,
            Algorithm = "ML.NET SdcaMaximumEntropy Intent Classifier",
            QuickReplies = defaultQuick
        };

        // 1. Kiểm tra nếu khách nhắc đích danh tên một sản phẩm đang có
        var allProducts = await db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Sizes)
            .Where(p => !p.IsDeleted && p.IsAvailable)
            .ToListAsync();

        var mentionedProduct = allProducts
            .OrderByDescending(p => p.Name.Length)
            .FirstOrDefault(p =>
            {
                var pNorm = NormalizeChatText(p.Name);
                return pNorm.Length >= 4 && normalized.Contains(pNorm, StringComparison.Ordinal);
            });

        if (mentionedProduct != null && intent is "Greeting" or "BestSeller" or "MenuByCategory")
        {
            var price = mentionedProduct.Sizes.OrderBy(s => s.Price).FirstOrDefault()?.Price ?? mentionedProduct.BasePrice;
            resp.Reply = $"Món **{mentionedProduct.Name}** hiện đang phục vụ với giá từ **{FormatHelper.Vnd(price)}**. Dưới đây là món này cùng các gợi ý gọi kèm từ mô hình Matrix Factorization:";
            resp.Suggestions.Add(new ChatSuggestionItemDto(
                mentionedProduct.Name,
                $"{FormatHelper.Vnd(price)} • Tùy chỉnh ly 3D",
                $"/product/{mentionedProduct.Id}"));

            var rec = await RecommendProductsAsync(mentionedProduct.Id, null, 3);
            foreach (var r in rec.Items)
            {
                resp.Suggestions.Add(new ChatSuggestionItemDto(
                    r.Name,
                    $"{FormatHelper.Vnd(r.DisplayPrice)} • {r.Reason}",
                    $"/product/{r.ProductId}"));
            }
            return resp;
        }

        switch (intent)
        {
            case "BestSeller":
            {
                var top = allProducts
                    .OrderByDescending(p => p.IsFeatured)
                    .ThenByDescending(p => p.SoldCount)
                    .Take(4)
                    .ToList();

                resp.Reply = top.Count > 0
                    ? $"Top {top.Count} món được yêu thích nhất tại quán hiện nay gồm: {string.Join(", ", top.Select(x => x.Name))}. Anh bấm vào từng món để xem ly 3D và đặt ngay nhé!"
                    : "Thực đơn đang được cập nhật thêm món mới.";

                resp.Suggestions = top.Select(p =>
                {
                    var price = p.Sizes.OrderBy(s => s.Price).FirstOrDefault()?.Price ?? p.BasePrice;
                    return new ChatSuggestionItemDto(
                        p.Name,
                        $"{FormatHelper.Vnd(price)} • Đã bán {p.SoldCount}",
                        $"/product/{p.Id}");
                }).ToList();
                break;
            }

            case "MenuByCategory":
            {
                var categories = await db.Categories
                    .AsNoTracking()
                    .Where(c => !c.IsDeleted && c.IsActive)
                    .OrderBy(c => c.DisplayOrder)
                    .ToListAsync();

                var matchedCat = categories.FirstOrDefault(c => normalized.Contains(NormalizeChatText(c.Name), StringComparison.Ordinal))
                    ?? categories.FirstOrDefault(c =>
                        (normalized.Contains("banh") && NormalizeChatText(c.Name).Contains("banh")) ||
                        (normalized.Contains("ca phe") && NormalizeChatText(c.Name).Contains("ca phe")) ||
                        (normalized.Contains("tra sua") && NormalizeChatText(c.Name).Contains("tra sua")) ||
                        (normalized.Contains("tra") && NormalizeChatText(c.Name).Contains("tra")));

                if (matchedCat != null)
                {
                    var items = allProducts
                        .Where(p => p.CategoryId == matchedCat.Id)
                        .OrderByDescending(p => p.SoldCount)
                        .Take(4)
                        .ToList();

                    resp.Reply = $"Nhóm **{matchedCat.Name}** hiện có {allProducts.Count(p => p.CategoryId == matchedCat.Id)} món đang phục vụ. Đây là những món nổi bật nhất:";
                    resp.Suggestions = items.Select(p =>
                    {
                        var price = p.Sizes.OrderBy(s => s.Price).FirstOrDefault()?.Price ?? p.BasePrice;
                        return new ChatSuggestionItemDto(p.Name, FormatHelper.Vnd(price), $"/product/{p.Id}");
                    }).ToList();
                }
                else
                {
                    resp.Reply = $"Quán hiện có {allProducts.Count} món thuộc {categories.Count} danh mục: {string.Join(", ", categories.Select(c => c.Name))}.";
                    resp.Suggestions = categories.Take(4).Select(c =>
                        new ChatSuggestionItemDto(c.Name, "Xem thực đơn nhóm này", $"/menu?categoryId={c.Id}")).ToList();
                }
                break;
            }

            case "TableAvailability":
            {
                var tables = await db.CafeTables
                    .AsNoTracking()
                    .Where(t => !t.IsDeleted && t.IsActive)
                    .ToListAsync();

                var avail = tables.Where(t => t.Status == TableStatus.Available).ToList();
                var byZone = avail
                    .GroupBy(t => t.Zone)
                    .Select(g => $"{g.Key}: {g.Count()} bàn")
                    .ToList();

                resp.Reply = avail.Count > 0
                    ? $"Hiện tại quán đang còn **{avail.Count}/{tables.Count} bàn trống** ({string.Join(" • ", byZone)}). Anh có thể mở sơ đồ 3D để chọn góc ngồi và giữ bàn ngay!"
                    : "Hiện tại các bàn đang kín chỗ, anh có thể đặt mang đi hoặc gọi món trước nhé.";

                resp.Suggestions.Add(new ChatSuggestionItemDto(
                    "Đặt bàn trên Sơ đồ 3D",
                    $"{avail.Count} bàn đang trống sẵn sàng",
                    "/reservation"));
                break;
            }

            case "Promotions":
            {
                var nowUtc = DateTime.UtcNow;
                var promos = await db.Promotions
                    .AsNoTracking()
                    .Where(p => !p.IsDeleted && p.IsActive && p.StartAt <= nowUtc && p.EndAt >= nowUtc)
                    .ToListAsync();

                if (promos.Count > 0)
                {
                    resp.Reply = $"Hôm nay quán đang có **{promos.Count} mã ưu đãi** đang áp dụng. Anh nhập mã ở bước Giỏ hàng nhé:";
                    resp.Suggestions = promos.Take(4).Select(p =>
                        new ChatSuggestionItemDto(
                            $"Mã {p.Code} – {p.Name}",
                            $"Đơn từ {FormatHelper.Vnd(p.MinOrderValue)}",
                            "/menu")).ToList();
                }
                else
                {
                    resp.Reply = "Hiện tại chưa có chương trình khuyến mãi mới, anh theo dõi trang chủ để nhận ưu đãi sớm nhất nhé!";
                    resp.Suggestions.Add(new ChatSuggestionItemDto("Xem thực đơn", "Đặt món ngay", "/menu"));
                }
                break;
            }

            case "StoreInfo":
            {
                var settings = await db.SystemSettings
                    .AsNoTracking()
                    .ToDictionaryAsync(s => s.Key, s => s.Value);

                var shopName = settings.GetValueOrDefault("ShopName", "Đạt Mộc Coffee");
                var hours = settings.GetValueOrDefault("OpeningHours", "07:00 – 22:00 hằng ngày");
                var addr = settings.GetValueOrDefault("Address", "Quận 1, TP. Hồ Chí Minh");
                var phone = settings.GetValueOrDefault("Phone", "0900 000 000");

                resp.Reply = $"{shopName} mở cửa khung giờ **{hours}** tại địa chỉ **{addr}**. Hotline hỗ trợ: **{phone}**.";
                resp.Suggestions.Add(new ChatSuggestionItemDto("Xem bản đồ & Liên hệ", addr, "/contact"));
                resp.Suggestions.Add(new ChatSuggestionItemDto("Giới thiệu quán 3D", shopName, "/about"));
                break;
            }

            case "OrderHelp":
            {
                var settings = await db.SystemSettings
                    .AsNoTracking()
                    .ToDictionaryAsync(s => s.Key, s => s.Value);

                decimal.TryParse(settings.GetValueOrDefault("ShippingFee", "15000"), out var shipFee);
                decimal.TryParse(settings.GetValueOrDefault("FreeShippingThreshold", "150000"), out var freeShip);

                resp.Reply = $"Anh có thể chọn món ở Thực đơn (tùy chỉnh Size, Đường, Đá trên ly 3D), sau đó đặt **Tại quán / Mang đi / Giao hàng**. Phí giao hàng là **{FormatHelper.Vnd(shipFee)}** (miễn phí đơn từ **{FormatHelper.Vnd(freeShip)}**).";
                resp.Suggestions.Add(new ChatSuggestionItemDto("Mở Thực đơn đặt món", "Hỗ trợ lọc nhanh RESTful API", "/menu"));
                resp.Suggestions.Add(new ChatSuggestionItemDto("Theo dõi đơn hàng", "Cập nhật 3 bước Real-time", "/orders"));
                break;
            }

            default:
            {
                resp.Reply = "Xin chào! Em là Trợ lý AI Đạt Mộc (dùng mô hình ML.NET). Em có thể giúp anh tìm món bán chạy, kiểm tra bàn trống 3D, tra mã giảm giá hoặc xem giờ mở cửa quán ạ!";
                resp.Suggestions.Add(new ChatSuggestionItemDto("Khám phá Thực đơn", $"{allProducts.Count} món đang sẵn sàng", "/menu"));
                resp.Suggestions.Add(new ChatSuggestionItemDto("Xem Sơ đồ Bàn 3D", "Chọn chỗ ngồi trực quan", "/reservation"));
                break;
            }
        }

        return resp;
    }

    private async Task EnsureTrainedAsync()
    {
        if (_isTrained) return;
        await TrainModelsCoreAsync();
    }

    private async Task<MlRetrainResponseDto> TrainModelsCoreAsync()
    {
        await _trainLock.WaitAsync();
        try
        {
            var sw = Stopwatch.StartNew();
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var ml = new MLContext(seed: 42);

            // 1. Tải đơn hàng Hoàn thành & Đã thanh toán để huấn luyện SSA ForecastBySsa
            var completedOrders = await db.Orders
                .AsNoTracking()
                .Where(o => o.Status == OrderStatus.Completed && o.PaymentStatus == PaymentStatus.Paid)
                .Select(o => new { o.CreatedAt, o.Total })
                .ToListAsync();

            var dailyMap = completedOrders
                .GroupBy(o => FormatHelper.ToVnTime(o.CreatedAt).Date)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Total));

            var historical = new List<HistoricalRevenuePointDto>();
            var forecast14 = new List<RevenueForecastPointDto>();
            string lastObservedDateStr = FormatHelper.VnNow().Date.ToString("yyyy-MM-dd");
            string ssaAlgo = "ML.NET SSA Time-Series (ForecastBySsa)";

            if (dailyMap.Count > 0)
            {
                var minDate = dailyMap.Keys.Min();
                var maxDate = dailyMap.Keys.Max();
                lastObservedDateStr = maxDate.ToString("yyyy-MM-dd");

                var seriesInputs = new List<DailyRevenueInput>();
                for (var dt = minDate; dt <= maxDate; dt = dt.AddDays(1))
                {
                    var rev = dailyMap.TryGetValue(dt, out var val) ? val : 0m;
                    seriesInputs.Add(new DailyRevenueInput { Revenue = (float)rev });
                    historical.Add(new HistoricalRevenuePointDto(
                        dt.ToString("yyyy-MM-dd"),
                        dt.ToString("dd/MM"),
                        Math.Round(rev, 0, MidpointRounding.AwayFromZero)));
                }

                if (seriesInputs.Count >= 8)
                {
                    try
                    {
                        int windowSize = Math.Clamp(seriesInputs.Count / 4, 2, 7);
                        var dataView = ml.Data.LoadFromEnumerable(seriesInputs);
                        var ssaPipeline = ml.Forecasting.ForecastBySsa(
                            outputColumnName: nameof(SsaForecastOutput.ForecastedRevenue),
                            inputColumnName: nameof(DailyRevenueInput.Revenue),
                            windowSize: windowSize,
                            seriesLength: seriesInputs.Count,
                            trainSize: seriesInputs.Count,
                            horizon: MaxForecastHorizon,
                            confidenceLevel: 0.95f,
                            confidenceLowerBoundColumn: nameof(SsaForecastOutput.LowerBound),
                            confidenceUpperBoundColumn: nameof(SsaForecastOutput.UpperBound));

                        var ssaModel = ssaPipeline.Fit(dataView);
                        using var tsEngine = ssaModel.CreateTimeSeriesEngine<DailyRevenueInput, SsaForecastOutput>(ml);
                        var prediction = tsEngine.Predict();

                        for (int i = 0; i < MaxForecastHorizon && i < prediction.ForecastedRevenue.Length; i++)
                        {
                            var fDate = maxDate.AddDays(i + 1);
                            decimal predVal = ClampMoney(prediction.ForecastedRevenue[i]);
                            decimal lowerVal = prediction.LowerBound != null && i < prediction.LowerBound.Length
                                ? ClampMoney(prediction.LowerBound[i])
                                : Math.Round(predVal * 0.8m, 0);
                            decimal upperVal = prediction.UpperBound != null && i < prediction.UpperBound.Length
                                ? Math.Max(predVal, ClampMoney(prediction.UpperBound[i]))
                                : Math.Round(predVal * 1.2m, 0);

                            forecast14.Add(new RevenueForecastPointDto(
                                fDate.ToString("yyyy-MM-dd"),
                                fDate.ToString("dd/MM"),
                                predVal,
                                lowerVal,
                                upperVal));
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "SSA ForecastBySsa fallback sang MovingAverage do dữ liệu ngắn.");
                        BuildMovingAverageFallback(seriesInputs, maxDate, forecast14);
                        ssaAlgo = "MovingAverage Fallback";
                    }
                }
                else
                {
                    BuildMovingAverageFallback(seriesInputs, maxDate, forecast14);
                    ssaAlgo = "MovingAverage Baseline (< 8 ngày dữ liệu)";
                }
            }
            else
            {
                var todayVn = FormatHelper.VnNow().Date;
                for (int i = 1; i <= MaxForecastHorizon; i++)
                {
                    var d = todayVn.AddDays(i);
                    forecast14.Add(new RevenueForecastPointDto(d.ToString("yyyy-MM-dd"), d.ToString("dd/MM"), 0m, 0m, 0m));
                }
                ssaAlgo = "Empty Baseline";
            }

            // 2. Tải OrderItems để huấn luyện Matrix Factorization Recommender
            var orderLines = await db.OrderItems
                .AsNoTracking()
                .Select(oi => new { oi.OrderId, oi.ProductId })
                .ToListAsync();

            var pairDict = new Dictionary<(int ProductId, int CoProductId), int>();
            var trainedProducts = new HashSet<int>();

            foreach (var grp in orderLines.GroupBy(x => x.OrderId))
            {
                var distinctIds = grp.Select(x => x.ProductId).Distinct().ToList();
                if (distinctIds.Count < 2) continue;

                for (int i = 0; i < distinctIds.Count; i++)
                {
                    for (int j = 0; j < distinctIds.Count; j++)
                    {
                        if (i == j) continue;
                        var key = (distinctIds[i], distinctIds[j]);
                        pairDict[key] = pairDict.TryGetValue(key, out var c) ? c + 1 : 1;
                        trainedProducts.Add(distinctIds[i]);
                        trainedProducts.Add(distinctIds[j]);
                    }
                }
            }

            PredictionEngine<CoPurchaseInput, CoPurchasePrediction>? newMfEngine = null;
            string mfAlgo = "ML.NET Matrix Factorization Recommender";

            if (pairDict.Count >= 4)
            {
                try
                {
                    var mfInputs = pairDict
                        .Select(kv => new CoPurchaseInput
                        {
                            ProductId = kv.Key.ProductId,
                            CoProductId = kv.Key.CoProductId,
                            Score = (float)kv.Value
                        })
                        .ToList();

                    var mfData = ml.Data.LoadFromEnumerable(mfInputs);
                    var mfPipeline = ml.Transforms.Conversion
                        .MapValueToKey(outputColumnName: "ProductIdKey", inputColumnName: nameof(CoPurchaseInput.ProductId))
                        .Append(ml.Transforms.Conversion.MapValueToKey(outputColumnName: "CoProductIdKey", inputColumnName: nameof(CoPurchaseInput.CoProductId)))
                        .Append(ml.Recommendation().Trainers.MatrixFactorization(new MatrixFactorizationTrainer.Options
                        {
                            MatrixColumnIndexColumnName = "ProductIdKey",
                            MatrixRowIndexColumnName = "CoProductIdKey",
                            LabelColumnName = nameof(CoPurchaseInput.Score),
                            LossFunction = MatrixFactorizationTrainer.LossFunctionType.SquareLossOneClass,
                            Alpha = 0.01,
                            Lambda = 0.025,
                            NumberOfIterations = 25,
                            ApproximationRank = Math.Clamp(trainedProducts.Count / 2, 4, 12)
                        }));

                    var mfModel = mfPipeline.Fit(mfData);
                    newMfEngine = ml.Model.CreatePredictionEngine<CoPurchaseInput, CoPurchasePrediction>(mfModel);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "MatrixFactorization fallback sang Popularity.");
                    mfAlgo = "Popularity Fallback";
                }
            }
            else
            {
                mfAlgo = "Popularity Fallback (chưa đủ cặp mua kèm)";
            }

            var newChatEngine = TrainChatIntentEngine(ml);

            sw.Stop();
            var nowUtc = DateTime.UtcNow;

            lock (_predictLock)
            {
                _ml = ml;
                _historicalRevenue = historical;
                _cachedForecast14 = forecast14;
                _lastObservedDate = lastObservedDateStr;
                _ssaAlgorithm = ssaAlgo;
                _mfEngine?.Dispose();
                _mfEngine = newMfEngine;
                _mfAlgorithm = mfAlgo;
                _chatEngine?.Dispose();
                _chatEngine = newChatEngine;
                _trainedProductIds = trainedProducts;
                _pairCounts = pairDict;
                _trainedAtUtc = nowUtc;
                _ordersAnalyzed = completedOrders.Count;
                _trainingDays = historical.Count;
                _coPurchasePairs = pairDict.Count;
                _isTrained = true;
            }

            return new MlRetrainResponseDto
            {
                Success = true,
                TrainedAtUtc = nowUtc,
                DurationMs = sw.ElapsedMilliseconds,
                OrdersAnalyzed = completedOrders.Count,
                TrainingDays = historical.Count,
                CoPurchasePairs = pairDict.Count,
                Message = $"Đã huấn luyện xong 2 mô hình ML.NET trong {sw.ElapsedMilliseconds} ms."
            };
        }
        finally
        {
            _trainLock.Release();
        }
    }

    private static decimal ClampMoney(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            return 0m;
        return Math.Round((decimal)value, 0, MidpointRounding.AwayFromZero);
    }

    private static void BuildMovingAverageFallback(
        List<DailyRevenueInput> series,
        DateTime maxDate,
        List<RevenueForecastPointDto> target)
    {
        var tail = series.TakeLast(Math.Min(7, series.Count)).Select(x => (decimal)x.Revenue).ToList();
        decimal avg = tail.Count > 0 ? Math.Round(tail.Average(), 0, MidpointRounding.AwayFromZero) : 0m;
        for (int i = 0; i < MaxForecastHorizon; i++)
        {
            var d = maxDate.AddDays(i + 1);
            target.Add(new RevenueForecastPointDto(
                d.ToString("yyyy-MM-dd"),
                d.ToString("dd/MM"),
                avg,
                Math.Round(avg * 0.8m, 0),
                Math.Round(avg * 1.2m, 0)));
        }
    }

    private static PredictionEngine<ChatIntentInput, ChatIntentPrediction> TrainChatIntentEngine(MLContext ml)
    {
        var samples = new (string Text, string Intent)[]
        {
            ("xin chao", "Greeting"), ("hello", "Greeting"), ("hi shop", "Greeting"), ("ban giup gi duoc", "Greeting"),
            ("chao ban", "Greeting"), ("tu van giup minh", "Greeting"), ("menu co gi ngon", "Greeting"), ("quan co gi", "Greeting"),

            ("mon nao ban chay nhat", "BestSeller"), ("mon ngon nhat quan", "BestSeller"), ("best seller la gi", "BestSeller"),
            ("goi y mon noi bat", "BestSeller"), ("hom nay uong gi ngon", "BestSeller"), ("mon duoc yeu thich nhat", "BestSeller"),
            ("nen goi mon gi", "BestSeller"), ("top mon ban chay", "BestSeller"), ("do uong signature", "BestSeller"),

            ("quan co ca phe gi", "MenuByCategory"), ("co tra sua khong", "MenuByCategory"), ("cho xem menu banh ngot", "MenuByCategory"),
            ("tra trai cay co nhung mon nao", "MenuByCategory"), ("co nuoc ep hay sinh to khong", "MenuByCategory"),
            ("danh muc thuc don gom gi", "MenuByCategory"), ("banh ngot gia bao nhieu", "MenuByCategory"),
            ("xem danh sach do uong", "MenuByCategory"), ("ca phe den ca phe sua bac xiu", "MenuByCategory"),

            ("con ban trong khong", "TableAvailability"), ("con ban tang 1 khong", "TableAvailability"), ("tang 2 con cho khong", "TableAvailability"),
            ("san vuon con ban khong", "TableAvailability"), ("muon dat ban truoc", "TableAvailability"),
            ("kiem tra ban trong 3d", "TableAvailability"), ("so do ban con cho ngoi khong", "TableAvailability"),
            ("quan con cho khong", "TableAvailability"), ("dat cho ngoi nhom 4 nguoi", "TableAvailability"),

            ("co ma giam gia gi khong", "Promotions"), ("hom nay co khuyen mai gi", "Promotions"), ("voucher giam gia", "Promotions"),
            ("ap ma uu dai o dau", "Promotions"), ("co code giam tien khong", "Promotions"), ("chuong trinh uu dai hom nay", "Promotions"),
            ("ma khuyen mai dat moc", "Promotions"), ("giam gia bao nhieu phan tram", "Promotions"),

            ("gio mo cua may gio", "StoreInfo"), ("dia chi quan o dau", "StoreInfo"), ("so dien thoai hotline quan", "StoreInfo"),
            ("quan dong cua luc may gio", "StoreInfo"), ("thong tin lien he cua hang", "StoreInfo"), ("chi duong toi quan", "StoreInfo"),
            ("hom nay quan co mo cua khong", "StoreInfo"), ("lien he dat moc coffee", "StoreInfo"),

            ("cach dat hang online", "OrderHelp"), ("phi giao hang bao nhieu", "OrderHelp"), ("co ship hang khong", "OrderHelp"),
            ("bao nhieu tien duoc free ship", "OrderHelp"), ("theo doi don hang o dau", "OrderHelp"), ("dat mon mang di nhu the nao", "OrderHelp"),
            ("huy don hang duoc khong", "OrderHelp"), ("thanh toan tien mat hay chuyen khoan", "OrderHelp")
        };

        var trainingData = ml.Data.LoadFromEnumerable(samples.Select(s => new ChatIntentInput
        {
            NormalizedText = NormalizeChatText(s.Text),
            Intent = s.Intent
        }));

        var pipeline = ml.Transforms.Conversion
            .MapValueToKey(outputColumnName: "Label", inputColumnName: nameof(ChatIntentInput.Intent))
            .Append(ml.Transforms.Text.FeaturizeText(outputColumnName: "Features", inputColumnName: nameof(ChatIntentInput.NormalizedText)))
            .Append(ml.MulticlassClassification.Trainers.SdcaMaximumEntropy(
                labelColumnName: "Label",
                featureColumnName: "Features"))
            .Append(ml.Transforms.Conversion.MapKeyToValue(outputColumnName: "PredictedLabel"));

        var model = pipeline.Fit(trainingData);
        return ml.Model.CreatePredictionEngine<ChatIntentInput, ChatIntentPrediction>(model);
    }

    private static string NormalizeChatText(string? input)
    {
        return string.IsNullOrWhiteSpace(input)
            ? string.Empty
            : FormatHelper.Slugify(input).Replace('-', ' ');
    }

    private sealed class DailyRevenueInput
    {
        public float Revenue { get; set; }
    }

    private sealed class SsaForecastOutput
    {
        public float[] ForecastedRevenue { get; set; } = Array.Empty<float>();
        public float[] LowerBound { get; set; } = Array.Empty<float>();
        public float[] UpperBound { get; set; } = Array.Empty<float>();
    }

    private sealed class CoPurchaseInput
    {
        public int ProductId { get; set; }
        public int CoProductId { get; set; }
        public float Score { get; set; }
    }

    private sealed class CoPurchasePrediction
    {
        public float Score { get; set; }
    }

    private sealed class ChatIntentInput
    {
        public string NormalizedText { get; set; } = string.Empty;
        public string Intent { get; set; } = string.Empty;
    }

    private sealed class ChatIntentPrediction
    {
        [ColumnName("PredictedLabel")]
        public string PredictedIntent { get; set; } = string.Empty;

        [ColumnName("Score")]
        public float[] Scores { get; set; } = Array.Empty<float>();
    }
}
