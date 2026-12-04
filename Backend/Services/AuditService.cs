using System.Text.Json;
using CoffeeShop.Data;
using CoffeeShop.Models.Entities;

namespace CoffeeShop.Services;

public interface IAuditService
{
    Task LogAsync(string action, string entityName, string? entityId, object? oldValues = null, object? newValues = null, string? userId = null, string? userEmail = null, string? ipAddress = null);
}

public class AuditService : IAuditService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;

    // Chỉ lưu các hành động nhạy cảm về tài chính, kho và bảo mật để giảm tải DB
    private static readonly HashSet<string> CriticalActionKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cancel", "Refund", "Rollback", "Stock", "Inventory", "Shift", "Lock", "Unlock", "Reset", "Delete", "CreateEmployee", "SePay"
    };

    public AuditService(AppDbContext db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    public async Task LogAsync(
        string action,
        string entityName,
        string? entityId,
        object? oldValues = null,
        object? newValues = null,
        string? userId = null,
        string? userEmail = null,
        string? ipAddress = null)
    {
        if (!string.IsNullOrWhiteSpace(action) &&
            !CriticalActionKeywords.Any(k => action.Contains(k, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }
        var ctx = _http.HttpContext;
        var resolvedUserId = userId ?? ctx?.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var resolvedEmail = userEmail ?? ctx?.User?.Identity?.Name;
        var resolvedIp = ipAddress ?? ctx?.Connection?.RemoteIpAddress?.ToString();

        var entry = new AuditLog
        {
            UserId = resolvedUserId,
            UserEmail = resolvedEmail,
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            OldValues = oldValues != null ? JsonSerializer.Serialize(oldValues) : null,
            NewValues = newValues != null ? JsonSerializer.Serialize(newValues) : null,
            IpAddress = resolvedIp,
            CreatedAt = DateTime.UtcNow
        };

        _db.AuditLogs.Add(entry);
        await _db.SaveChangesAsync();
    }
}

