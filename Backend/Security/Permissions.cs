using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace CoffeeShop.Authorization;

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Staff = "Staff";
    public const string Customer = "Customer";
}

public static class StaffPermissions
{
    public const string ClaimType = "Permission";

    public const string ViewRevenue = "Staff.ViewRevenue";
    public const string CancelOrder = "Staff.CancelOrder";
    public const string ApplyPromotion = "Staff.ApplyPromotion";
    public const string EditCustomer = "Staff.EditCustomer";
    public const string ToggleProduct = "Staff.ToggleProduct";

    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        [ViewRevenue] = "Xem doanh thu ca trên Dashboard nhân viên",
        [CancelOrder] = "Hủy đơn hàng (trước giai đoạn Đang pha chế)",
        [ApplyPromotion] = "Áp dụng mã khuyến mãi tại quầy POS",
        [EditCustomer] = "Cập nhật thông tin khách hàng",
        [ToggleProduct] = "Bật / tắt nhanh trạng thái 'Tạm hết' của món"
    };
}

public static class AppPolicies
{
    public const string StaffOrAdmin = "StaffOrAdmin";
    public const string CanViewRevenue = "CanViewRevenue";
    public const string CanCancelOrder = "CanCancelOrder";
    public const string CanApplyPromotion = "CanApplyPromotion";
    public const string CanEditCustomer = "CanEditCustomer";
    public const string CanToggleProduct = "CanToggleProduct";

    public static void RegisterPolicies(AuthorizationOptions options)
    {
        options.AddPolicy(StaffOrAdmin, p =>
            p.RequireRole(AppRoles.Admin, AppRoles.Staff));

        // Tinh gọn 1 Vai trò Staff trọn gói (Full-Access Staff): Nhân viên được cấp toàn bộ quyền vận hành tại quầy
        options.AddPolicy(CanViewRevenue, p =>
            p.RequireRole(AppRoles.Admin, AppRoles.Staff));

        options.AddPolicy(CanCancelOrder, p =>
            p.RequireRole(AppRoles.Admin, AppRoles.Staff));

        options.AddPolicy(CanApplyPromotion, p =>
            p.RequireRole(AppRoles.Admin, AppRoles.Staff));

        options.AddPolicy(CanEditCustomer, p =>
            p.RequireRole(AppRoles.Admin, AppRoles.Staff));

        options.AddPolicy(CanToggleProduct, p =>
            p.RequireRole(AppRoles.Admin, AppRoles.Staff));
    }

    public static bool HasAdminOrClaim(ClaimsPrincipal user, string permission)
    {
        return user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Staff);
    }
}

public static class ApiAuthSchemes
{
    public const string JwtOrCookie = "Bearer,Identity.Application";
}

