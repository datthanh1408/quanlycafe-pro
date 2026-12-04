using System.Text.Json;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeShop.Controllers.Api;

[ApiController]
[Route("api/webhooks/sepay")]
[Produces("application/json")]
[ApiExplorerSettings(IgnoreApi = true)]
public class SePayWebhookController : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ISePayPaymentService _sePayService;
    private readonly ILogger<SePayWebhookController> _logger;

    public SePayWebhookController(ISePayPaymentService sePayService, ILogger<SePayWebhookController> logger)
    {
        _sePayService = sePayService;
        _logger = logger;
    }

    [HttpPost]
    [AllowAnonymous]
    public async Task<IActionResult> ReceiveWebhook()
    {
        var authHeader = Request.Headers.Authorization.ToString();
        if (!await _sePayService.ValidateApiKeyAsync(authHeader))
        {
            _logger.LogWarning("Từ chối SePay Webhook do sai hoặc thiếu Authorization Apikey từ IP {IP}.",
                HttpContext.Connection.RemoteIpAddress?.ToString());
            return Unauthorized(new { success = false, message = "Unauthorized" });
        }

        string rawBody;
        using (var reader = new StreamReader(Request.Body))
        {
            rawBody = await reader.ReadToEndAsync();
        }

        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return BadRequest(new { success = false, message = "Empty webhook payload." });
        }

        SePayWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<SePayWebhookPayload>(rawBody, JsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "SePay Webhook JSON không hợp lệ.");
            return BadRequest(new { success = false, message = "Invalid JSON payload." });
        }

        if (payload == null)
        {
            return BadRequest(new { success = false, message = "Invalid payload." });
        }

        var result = await _sePayService.ProcessWebhookAsync(payload, rawBody);
        if (!result.Success)
        {
            return BadRequest(new { success = false, message = result.Message });
        }

        return Ok(new
        {
            success = true,
            status = result.MatchStatus,
            orderCode = result.OrderCode,
            duplicate = result.Duplicate,
            message = result.Message
        });
    }
}

