using CoffeeShop.Authorization;
using CoffeeShop.Helpers;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeShop.Controllers.Api;

[ApiController]
[Route("api/v1/dashboard")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = $"{AppRoles.Admin},{AppRoles.Staff}")]
public class DashboardApiController : ControllerBase
{
    private readonly IReportService _reportService;

    public DashboardApiController(IReportService reportService)
    {
        _reportService = reportService;
    }

    [HttpGet("summary")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSummary([FromQuery] string range = "30d")
    {
        var nowVn = FormatHelper.VnNow();
        DateTime fromVn = range switch
        {
            "today" => nowVn.Date,
            "7d" => nowVn.Date.AddDays(-6),
            _ => nowVn.Date.AddDays(-29)
        };

        var fromUtc = FormatHelper.VnDateToUtcStart(fromVn);
        var toUtc = FormatHelper.VnDateToUtcStart(nowVn.Date.AddDays(1)).AddTicks(-1);

        var summary = await _reportService.GetAdminSummaryAsync(fromUtc, toUtc);

        return Ok(new
        {
            range,
            totalRevenue = summary.TotalRevenue,
            totalOrders = summary.TotalOrders,
            completedPaidOrders = summary.CompletedPaidOrders,
            processingOrders = summary.ProcessingOrders,
            totalCustomers = summary.TotalCustomers,
            totalProducts = summary.TotalProducts,
            lowStockCount = summary.LowStockIngredients.Count,
            lowStockIngredients = summary.LowStockIngredients.Select(i => new
            {
                i.Id,
                i.Name,
                i.Unit,
                i.StockQty,
                i.MinThreshold
            }),
            revenueSeries = summary.RevenueSeries.Select(x => new
            {
                label = x.Label,
                revenue = x.Revenue,
                orderCount = x.OrderCount
            }),
            topProducts = summary.TopProducts.Select(x => new
            {
                productName = x.ProductName,
                quantitySold = x.QuantitySold,
                revenue = x.Revenue
            }),
            ordersByStatus = summary.OrdersByStatus.Select(x => new
            {
                statusLabel = x.StatusLabel,
                count = x.Count,
                color = x.Color
            })
        });
    }
}

