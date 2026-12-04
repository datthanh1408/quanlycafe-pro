using System.Text;

namespace CoffeeShop.Data.Seed;

/// <summary>
/// Tạo ảnh SVG dự phòng mặc định cục bộ tại wwwroot/images/seed/default-drink.svg
/// khi sản phẩm chưa có ảnh upload riêng.
/// </summary>
public static class SeedArtworkGenerator
{
    public static void EnsureSeedImages(string webRootPath)
    {
        var dir = Path.Combine(webRootPath, "images", "seed");
        Directory.CreateDirectory(dir);

        var path = Path.Combine(dir, "default-drink.svg");
        if (!File.Exists(path))
        {
            File.WriteAllText(path, BuildDefaultSvg(), Encoding.UTF8);
        }
    }

    private static string BuildDefaultSvg()
    {
        return @"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 400 340' width='400' height='340'>
  <defs>
    <linearGradient id='bg' x1='0%' y1='0%' x2='100%' y2='100%'>
      <stop offset='0%' stop-color='#3E2723'/>
      <stop offset='100%' stop-color='#6F4E37'/>
    </linearGradient>
    <radialGradient id='glow' cx='50%' cy='45%' r='50%'>
      <stop offset='0%' stop-color='rgba(255,245,230,0.28)'/>
      <stop offset='100%' stop-color='rgba(255,245,230,0)'/>
    </radialGradient>
  </defs>
  <rect width='400' height='340' fill='url(#bg)' rx='16'/>
  <circle cx='200' cy='165' r='145' fill='url(#glow)'/>
  <ellipse cx='200' cy='265' rx='68' ry='12' fill='rgba(0,0,0,0.3)'/>
  <path d='M210 66 L228 60 L202 240' fill='none' stroke='#F6EFE7' stroke-width='8' stroke-linecap='round'/>
  <polygon points='146,105 254,105 238,258 162,258' fill='rgba(255,255,255,0.2)' stroke='rgba(255,255,255,0.75)' stroke-width='3'/>
  <polygon points='150,124 250,124 236,254 164,254' fill='#4A2C18' opacity='0.9'/>
  <text x='200' y='300' text-anchor='middle' fill='#FFFDF9' font-family='Segoe UI, sans-serif' font-size='17' font-weight='700'>Đạt Mộc Coffee</text>
  <text x='200' y='321' text-anchor='middle' fill='rgba(255,246,235,0.8)' font-family='Segoe UI, sans-serif' font-size='12'>Artisan Beverage</text>
</svg>";
    }
}
