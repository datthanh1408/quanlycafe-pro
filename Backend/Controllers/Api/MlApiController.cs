using CoffeeShop.Authorization;
using CoffeeShop.Models.Api;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeShop.Controllers.Api;

[ApiController]
[Route("api/v1/ml")]
[Produces("application/json")]
public class MlApiController : ControllerBase
{
    private readonly IMlPredictionService _mlService;

    public MlApiController(IMlPredictionService mlService)
    {
        _mlService = mlService;
    }

    [HttpGet("forecast-revenue")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = $"{AppRoles.Admin},{AppRoles.Staff}")]
    [ProducesResponseType(typeof(RevenueForecastResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ForecastRevenue([FromQuery] int horizon = 7)
    {
        var result = await _mlService.ForecastRevenueAsync(horizon);
        return Ok(result);
    }

    [HttpGet("recommend")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(RecommendationResponseDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Recommend(
        [FromQuery] int? productId = null,
        [FromQuery] string? cartProductIds = null,
        [FromQuery] int top = 4)
    {
        var parsedCartIds = new List<int>();
        if (!string.IsNullOrWhiteSpace(cartProductIds))
        {
            foreach (var part in cartProductIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(part, out int id) && id > 0)
                {
                    parsedCartIds.Add(id);
                }
            }
        }

        var result = await _mlService.RecommendProductsAsync(productId, parsedCartIds, top);
        return Ok(result);
    }

    [HttpPost("retrain")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = $"{AppRoles.Admin},{AppRoles.Staff}")]
    [ProducesResponseType(typeof(MlRetrainResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Retrain()
    {
        var result = await _mlService.RetrainAsync();
        return Ok(result);
    }

    [HttpPost("chat")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiChatResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Chat([FromBody] ApiChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new { message = "Vui lòng nhập câu hỏi." });
        }

        var result = await _mlService.ChatAsync(request.Message);
        return Ok(result);
    }
}
