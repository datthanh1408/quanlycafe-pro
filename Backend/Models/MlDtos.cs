using System.ComponentModel.DataAnnotations;

namespace CoffeeShop.Models.Api;

public record ApiChatRequest(
    [Required(ErrorMessage = "Vui lòng nhập nội dung câu hỏi."), MaxLength(300)]
    string Message);

public record ChatSuggestionItemDto(
    string Title,
    string? Subtitle,
    string Url);

public class ApiChatResponseDto
{
    public string Reply { get; set; } = string.Empty;
    public string Intent { get; set; } = "Greeting";
    public double Confidence { get; set; }
    public string Algorithm { get; set; } = "ML.NET SdcaMaximumEntropy Intent Classifier";
    public List<ChatSuggestionItemDto> Suggestions { get; set; } = new();
    public List<string> QuickReplies { get; set; } = new();
}

public record HistoricalRevenuePointDto(
    string Date,
    string Label,
    decimal ActualRevenue);

public record RevenueForecastPointDto(
    string Date,
    string Label,
    decimal PredictedRevenue,
    decimal LowerBound,
    decimal UpperBound);

public class RevenueForecastResponseDto
{
    public string Algorithm { get; set; } = "ML.NET SSA Time-Series (ForecastBySsa)";
    public DateTime TrainedAtUtc { get; set; }
    public int TrainingDays { get; set; }
    public string LastObservedDate { get; set; } = string.Empty;
    public decimal PredictedTotal { get; set; }
    public decimal AvgDailyForecast { get; set; }
    public List<HistoricalRevenuePointDto> Historical { get; set; } = new();
    public List<RevenueForecastPointDto> Forecast { get; set; } = new();
}

public class ProductRecommendationDto
{
    public int ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string ImageUrl { get; set; } = string.Empty;
    public decimal DisplayPrice { get; set; }
    public string DefaultSizeName { get; set; } = string.Empty;
    public double Score { get; set; }
    public string Source { get; set; } = "ML.NET MatrixFactorization";
    public string Reason { get; set; } = string.Empty;
}

public class RecommendationResponseDto
{
    public string Algorithm { get; set; } = "ML.NET Matrix Factorization Recommender";
    public DateTime TrainedAtUtc { get; set; }
    public List<int> SeedProductIds { get; set; } = new();
    public List<ProductRecommendationDto> Items { get; set; } = new();
}

public class MlRetrainResponseDto
{
    public bool Success { get; set; }
    public DateTime TrainedAtUtc { get; set; }
    public long DurationMs { get; set; }
    public int OrdersAnalyzed { get; set; }
    public int TrainingDays { get; set; }
    public int CoPurchasePairs { get; set; }
    public string Message { get; set; } = string.Empty;
}
