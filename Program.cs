using System.Text;
using System.Threading.RateLimiting;
using CoffeeShop.Authorization;
using CoffeeShop.Data;
using CoffeeShop.Data.Seed;
using CoffeeShop.Helpers;
using CoffeeShop.Hubs;
using CoffeeShop.Models.Entities;
using CoffeeShop.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var contentRoot = Directory.GetCurrentDirectory();
var frontendWebRoot = Path.Combine(contentRoot, "Frontend", "wwwroot");

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = contentRoot,
    WebRootPath = Directory.Exists(frontendWebRoot) ? frontendWebRoot : "Frontend/wwwroot"
});

// Cấu hình WebRoot và Razor View Engine cho cấu trúc 3 phần (Database - Backend - Frontend)
if (Directory.Exists(frontendWebRoot))
{
    builder.WebHost.UseWebRoot(frontendWebRoot);
}
else
{
    builder.WebHost.UseWebRoot("Frontend/wwwroot");
}

builder.Services.Configure<Microsoft.AspNetCore.Mvc.Razor.RazorViewEngineOptions>(options =>
{
    options.ViewLocationFormats.Clear();
    options.ViewLocationFormats.Add("/Frontend/Views/{1}/{0}.cshtml");
    options.ViewLocationFormats.Add("/Frontend/Views/Shared/{0}.cshtml");

    options.AreaViewLocationFormats.Clear();
    options.AreaViewLocationFormats.Add("/Frontend/Views/Areas/{2}/{1}/{0}.cshtml");
    options.AreaViewLocationFormats.Add("/Frontend/Views/Areas/{2}/Shared/{0}.cshtml");
    options.AreaViewLocationFormats.Add("/Frontend/Views/Shared/{0}.cshtml");
});

// 1. Database (EF Core + SQL Server / SQLite auto-detect cho Cloud Container & Render)
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
bool isLocalWindowsSql = string.IsNullOrWhiteSpace(connectionString)
    || connectionString.Contains("(localdb)", StringComparison.OrdinalIgnoreCase)
    || connectionString.Contains("Trusted_Connection=True", StringComparison.OrdinalIgnoreCase)
    || connectionString.Contains("Integrated Security=True", StringComparison.OrdinalIgnoreCase);

bool isSqlite = string.IsNullOrWhiteSpace(connectionString)
    || connectionString.Contains(".db", StringComparison.OrdinalIgnoreCase)
    || (connectionString.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase) && !connectionString.Contains("Server=", StringComparison.OrdinalIgnoreCase))
    || (!OperatingSystem.IsWindows() && isLocalWindowsSql);

if (isSqlite)
{
    var sqliteConn = isLocalWindowsSql
        ? "Data Source=coffee.db"
        : connectionString!;
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlite(sqliteConn));
}
else
{
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlServer(connectionString!));
}

// 2. ASP.NET Core Identity + Chính sách mật khẩu & Khóa tạm 5 phút sau 5 lần sai (Mục 4.2 & 5.1)
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireDigit = true;
    options.Password.RequireNonAlphanumeric = false;

    options.User.RequireUniqueEmail = true;

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "DatMocCoffee.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.LoginPath = "/login";
    options.LogoutPath = "/logout";
    options.AccessDeniedPath = "/error/403";
    options.ExpireTimeSpan = TimeSpan.FromHours(12);
    options.SlidingExpiration = true;
    options.Events.OnRedirectToLogin = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api"))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api"))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

// 2b. JWT Bearer Authentication cho RESTful API (/api/v1/...)
var jwtKey = builder.Configuration["Jwt:Key"] ?? "DatMocCoffee_SuperSecret_JwtSigningKey_2026_Min32Chars!";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "DatMocCoffee.Api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "DatMocCoffee.Client";

builder.Services.AddAuthentication()
    .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });

// 3. Phân quyền theo Role & Permission Claims (Mục 5.2 & 5.3)
builder.Services.AddAuthorization(options =>
{
    AppPolicies.RegisterPolicies(options);
});

// 4. Rate Limiting chống brute-force đăng nhập (Mục 10)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("LoginLimiter", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "local",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

// 5. Session lưu giỏ hàng giữ lại trước & sau khi đăng nhập (Mục 3.3)
builder.Services.AddMemoryCache();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = "DatMocCoffee.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.IdleTimeout = TimeSpan.FromHours(6);
});

// 6. Anti-Forgery cho cả Form và AJAX (Mục 10)
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddSignalR();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
    ForwardedHeadersConfigurator.Configure(options, builder.Configuration));
builder.Services.AddControllersWithViews(options =>
{
    var mp = options.ModelBindingMessageProvider;
    mp.SetValueMustNotBeNullAccessor(value => $"Giá trị '{value}' không hợp lệ cho trường này.");
    mp.SetValueIsInvalidAccessor(value => $"Giá trị '{value}' không hợp lệ.");
    mp.SetValueMustBeANumberAccessor(name => $"Trường {name} phải là một số hợp lệ.");
    mp.SetMissingBindRequiredValueAccessor(name => $"Thiếu giá trị bắt buộc cho trường {name}.");
    mp.SetMissingKeyOrValueAccessor(() => "Vui lòng nhập đầy đủ thông tin bắt buộc.");
    mp.SetAttemptedValueIsInvalidAccessor((value, name) => $"Giá trị '{value}' không hợp lệ cho {name}.");
    mp.SetUnknownValueIsInvalidAccessor(name => $"Giá trị đã nhập không hợp lệ cho {name}.");
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.DocInclusionPredicate((docName, apiDesc) =>
        apiDesc.ActionDescriptor.EndpointMetadata
            .OfType<Microsoft.AspNetCore.Mvc.ApiControllerAttribute>()
            .Any());

    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Đạt Mộc Coffee 3D – RESTful API",
        Version = "v1",
        Description = "Hệ thống RESTful API quản lý thực đơn, đơn hàng 3 bước, đặt bàn 3D và thống kê kinh doanh Đạt Mộc Coffee."
    });

    var securityScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Nhập JWT Bearer token (chỉ cần dán token, không cần gõ chữ Bearer).",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Reference = new OpenApiReference
        {
            Type = ReferenceType.SecurityScheme,
            Id = JwtBearerDefaults.AuthenticationScheme
        }
    };

    options.AddSecurityDefinition(JwtBearerDefaults.AuthenticationScheme, securityScheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { securityScheme, Array.Empty<string>() }
    });
});

// 7. Đăng ký toàn bộ Business Services qua Dependency Injection (Mục 3.3)
builder.Services.AddScoped<ISettingService, SettingService>();
builder.Services.AddScoped<IVietQrService, VietQrService>();
builder.Services.AddScoped<ISePayPaymentService, SePayPaymentService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IPricingService, PricingService>();
builder.Services.AddScoped<IPromotionService, PromotionService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<ITableService, TableService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IShiftService, ShiftService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddSingleton<IMlPredictionService, MlPredictionService>();

var app = builder.Build();

// Cấu hình Proxy ForwardedHeaders trước toàn bộ middleware để nhận đúng HTTPS sau Reverse Proxy (Render)
app.UseForwardedHeaders();

// 8. Trang lỗi thân thiện cho Web (403/404/500) và trả JSON chuẩn cho /api
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(new { message = "Đã xảy ra lỗi xử lý máy chủ." });
            return;
        }
        context.Response.Redirect("/error/500");
    });
});

app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/api"), branch =>
{
    branch.UseStatusCodePagesWithReExecute("/error/{0}");
});

// Swagger UI cho RESTful API v1 (/swagger)
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "Đạt Mộc Coffee API v1");
    options.RoutePrefix = "swagger";
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// 9. Security Headers cơ bản (Mục 10)
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

var physicalWebRoot = Path.Combine(app.Environment.ContentRootPath, "Frontend", "wwwroot");
if (Directory.Exists(physicalWebRoot))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(physicalWebRoot),
        RequestPath = ""
    });
}
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapHub<OrderHub>("/hubs/order");

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// 10. Tự động áp dụng Migration & Seed dữ liệu khởi tạo
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var env = services.GetRequiredService<IWebHostEnvironment>();
    var config = services.GetRequiredService<IConfiguration>();
    await DbInitializer.InitializeAsync(services, env, config);
}

app.Run();
