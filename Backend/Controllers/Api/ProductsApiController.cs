using CoffeeShop.Authorization;
using CoffeeShop.Data;
using CoffeeShop.Models.Api;
using CoffeeShop.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoffeeShop.Controllers.Api;

[ApiController]
[Route("api/v1/products")]
[Produces("application/json")]
public class ProductsApiController : ControllerBase
{
    private readonly AppDbContext _db;

    public ProductsApiController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProducts(
        [FromQuery] string? keyword = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] bool? onlyAvailable = null,
        [FromQuery] string sort = "popular",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 12)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Sizes)
            .Where(p => !p.IsDeleted);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            query = query.Where(p => p.Name.Contains(kw) || (p.Description != null && p.Description.Contains(kw)));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        if (onlyAvailable == true)
        {
            query = query.Where(p => p.IsAvailable);
        }

        query = sort switch
        {
            "newest" => query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id),
            "price_asc" => query.OrderBy(p => p.BasePrice).ThenBy(p => p.Name),
            "price_desc" => query.OrderByDescending(p => p.BasePrice).ThenBy(p => p.Name),
            _ => query.OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.SoldCount).ThenBy(p => p.Name)
        };

        var totalItems = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));

        var rawItems = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var items = rawItems.Select(p =>
        {
            var orderedSizes = p.Sizes.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Price).ToList();
            var displayPrice = orderedSizes.Count > 0 ? orderedSizes[0].Price : p.BasePrice;
            return new
            {
                id = p.Id,
                name = p.Name,
                description = p.Description,
                categoryId = p.CategoryId,
                categoryName = p.Category?.Name ?? string.Empty,
                imageUrl = p.ImageUrl,
                basePrice = p.BasePrice,
                displayPrice,
                liquidColorHex = p.LiquidColorHex,
                isAvailable = p.IsAvailable,
                isFeatured = p.IsFeatured,
                soldCount = p.SoldCount,
                sizes = orderedSizes.Select(s => new { s.Id, s.SizeName, s.Price, s.DisplayOrder })
            };
        });

        return Ok(new
        {
            totalItems,
            page,
            pageSize,
            totalPages,
            items
        });
    }

    [HttpGet("categories")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCategories()
    {
        var categories = await _db.Categories
            .AsNoTracking()
            .Where(c => !c.IsDeleted && c.IsActive)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Slug,
                c.IconClass,
                c.DisplayOrder
            })
            .ToListAsync();

        return Ok(categories);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProductById(int id)
    {
        var product = await _db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Sizes)
            .Include(p => p.ProductToppings)
                .ThenInclude(pt => pt.Topping)
            .FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);

        if (product == null)
        {
            return NotFound(new { message = $"Không tìm thấy sản phẩm #{id}." });
        }

        return Ok(new
        {
            id = product.Id,
            name = product.Name,
            description = product.Description,
            categoryId = product.CategoryId,
            categoryName = product.Category?.Name ?? string.Empty,
            imageUrl = product.ImageUrl,
            basePrice = product.BasePrice,
            liquidColorHex = product.LiquidColorHex,
            allowTemperature = product.AllowTemperature,
            allowSugar = product.AllowSugar,
            allowIce = product.AllowIce,
            isAvailable = product.IsAvailable,
            isFeatured = product.IsFeatured,
            soldCount = product.SoldCount,
            sizes = product.Sizes
                .OrderBy(s => s.DisplayOrder)
                .ThenBy(s => s.Price)
                .Select(s => new { s.Id, s.SizeName, s.Price, s.DisplayOrder }),
            toppings = product.ProductToppings
                .Where(pt => pt.Topping != null && pt.Topping.IsActive && !pt.Topping.IsDeleted)
                .Select(pt => new { pt.Topping.Id, pt.Topping.Name, pt.Topping.Price })
        });
    }

    [HttpPost]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateProduct([FromBody] ApiProductUpsertRequest request)
    {
        var categoryExists = await _db.Categories.AnyAsync(c => c.Id == request.CategoryId && !c.IsDeleted);
        if (!categoryExists)
        {
            return BadRequest(new { message = "Danh mục không tồn tại." });
        }

        var product = new Product
        {
            CategoryId = request.CategoryId,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            BasePrice = request.BasePrice,
            ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? "/images/seed/default-drink.svg" : request.ImageUrl.Trim(),
            LiquidColorHex = string.IsNullOrWhiteSpace(request.LiquidColorHex) ? "#4A2C18" : request.LiquidColorHex.Trim(),
            AllowTemperature = request.AllowTemperature,
            AllowSugar = request.AllowSugar,
            AllowIce = request.AllowIce,
            IsAvailable = request.IsAvailable,
            IsFeatured = request.IsFeatured,
            CreatedAt = DateTime.UtcNow
        };

        if (request.Sizes != null && request.Sizes.Count > 0)
        {
            foreach (var sz in request.Sizes)
            {
                product.Sizes.Add(new ProductSize
                {
                    SizeName = sz.SizeName.Trim(),
                    Price = sz.Price,
                    DisplayOrder = sz.DisplayOrder
                });
            }
        }
        else
        {
            product.Sizes.Add(new ProductSize
            {
                SizeName = "M",
                Price = request.BasePrice,
                DisplayOrder = 1
            });
        }

        _db.Products.Add(product);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetProductById), new { id = product.Id }, new
        {
            id = product.Id,
            product.Name,
            product.CategoryId,
            product.BasePrice,
            product.IsAvailable
        });
    }

    [HttpPut("{id:int}")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateProduct(int id, [FromBody] ApiProductUpsertRequest request)
    {
        var product = await _db.Products
            .Include(p => p.Sizes)
            .FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);

        if (product == null)
        {
            return NotFound(new { message = $"Không tìm thấy sản phẩm #{id}." });
        }

        var categoryExists = await _db.Categories.AnyAsync(c => c.Id == request.CategoryId && !c.IsDeleted);
        if (!categoryExists)
        {
            return BadRequest(new { message = "Danh mục không tồn tại." });
        }

        product.CategoryId = request.CategoryId;
        product.Name = request.Name.Trim();
        product.Description = request.Description?.Trim();
        product.BasePrice = request.BasePrice;
        product.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? product.ImageUrl : request.ImageUrl.Trim();
        product.LiquidColorHex = string.IsNullOrWhiteSpace(request.LiquidColorHex) ? product.LiquidColorHex : request.LiquidColorHex.Trim();
        product.AllowTemperature = request.AllowTemperature;
        product.AllowSugar = request.AllowSugar;
        product.AllowIce = request.AllowIce;
        product.IsAvailable = request.IsAvailable;
        product.IsFeatured = request.IsFeatured;

        if (request.Sizes != null && request.Sizes.Count > 0)
        {
            _db.ProductSizes.RemoveRange(product.Sizes);
            foreach (var sz in request.Sizes)
            {
                product.Sizes.Add(new ProductSize
                {
                    SizeName = sz.SizeName.Trim(),
                    Price = sz.Price,
                    DisplayOrder = sz.DisplayOrder
                });
            }
        }

        await _db.SaveChangesAsync();
        return Ok(new { message = "Cập nhật sản phẩm thành công.", id = product.Id });
    }

    [HttpPatch("{id:int}/availability")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = $"{AppRoles.Admin},{AppRoles.Staff}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateAvailability(int id, [FromBody] ApiProductAvailabilityRequest request)
    {
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);
        if (product == null)
        {
            return NotFound(new { message = $"Không tìm thấy sản phẩm #{id}." });
        }

        product.IsAvailable = request.IsAvailable;
        await _db.SaveChangesAsync();

        return Ok(new { id = product.Id, name = product.Name, isAvailable = product.IsAvailable });
    }

    [HttpDelete("{id:int}")]
    [Authorize(AuthenticationSchemes = ApiAuthSchemes.JwtOrCookie, Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);
        if (product == null)
        {
            return NotFound(new { message = $"Không tìm thấy sản phẩm #{id}." });
        }

        product.IsDeleted = true;
        product.IsAvailable = false;
        await _db.SaveChangesAsync();

        return NoContent();
    }
}

