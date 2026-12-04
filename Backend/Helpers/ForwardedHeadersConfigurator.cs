using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace CoffeeShop.Helpers;

public static class ForwardedHeadersConfigurator
{
    public static void Configure(ForwardedHeadersOptions options, IConfiguration? configuration = null)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 2;

        // Tin cậy các dải mạng nội bộ chuẩn của Reverse Proxy (Render, Docker, localhost)
        // thay vì xóa bỏ toàn bộ giới hạn KnownNetworks.
        var defaultCidrRanges = new (string Address, int PrefixLength)[]
        {
            ("10.0.0.0", 8),
            ("172.16.0.0", 12),
            ("192.168.0.0", 16),
            ("100.64.0.0", 10)
        };

        foreach (var (addr, prefix) in defaultCidrRanges)
        {
            options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse(addr), prefix));
        }

        if (configuration == null)
        {
            return;
        }

        var extraProxies = configuration.GetSection("ForwardedHeaders:TrustedProxies").Get<string[]>();
        if (extraProxies != null)
        {
            foreach (var raw in extraProxies)
            {
                if (IPAddress.TryParse(raw?.Trim(), out var ip))
                {
                    options.KnownProxies.Add(ip);
                }
            }
        }

        var extraNetworks = configuration.GetSection("ForwardedHeaders:TrustedNetworks").Get<string[]>();
        if (extraNetworks != null)
        {
            foreach (var raw in extraNetworks)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var parts = raw.Split('/', StringSplitOptions.TrimEntries);
                if (parts.Length == 2 &&
                    IPAddress.TryParse(parts[0], out var baseIp) &&
                    int.TryParse(parts[1], out var prefixLen))
                {
                    options.KnownIPNetworks.Add(new System.Net.IPNetwork(baseIp, prefixLen));
                }
            }
        }
    }
}

