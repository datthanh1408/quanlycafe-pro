using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CoffeeShop.Models.ViewModels;

namespace CoffeeShop.Services;

public class VietQrPayloadDto
{
    public string QrImageUrl { get; set; } = string.Empty;
    public string AlternateQrImageUrl { get; set; } = string.Empty;
    public string FallbackSvgDataUri { get; set; } = string.Empty;
    public string StaticShopQrUrl { get; set; } = "/images/vietinbank-qr.jpg";
    public string BankCode { get; set; } = "ICB";
    public string BankName { get; set; } = "VietinBank";
    public string AccountNumber { get; set; } = "104878263950";
    public string AccountHolder { get; set; } = "VO VAN THANH DAT";
    public decimal Amount { get; set; }
    public string TransferContent { get; set; } = string.Empty;
}

public interface IVietQrService
{
    VietQrPayloadDto GenerateOrderQr(StoreSettingsDto store, decimal amount, string orderCode);
    string GenerateTableQrSvgDataUri(string tableUrl, string tableCode);
    IReadOnlyList<(string Code, string Name)> GetSupportedBanks();
}

public class VietQrService : IVietQrService
{
    private static readonly List<(string Code, string Name)> SupportedBanks = new()
    {
        ("ICB", "VietinBank - Công thương VN (970415)"),
        ("MB", "MBBank - Ngân hàng Quân Đội (970422)"),
        ("VCB", "Vietcombank - Ngoại thương VN (970436)"),
        ("TCB", "Techcombank - Kỹ thương VN (970407)"),
        ("BIDV", "BIDV - Đầu tư & Phát triển VN (970418)"),
        ("ACB", "ACB - Ngân hàng Á Châu (970416)"),
        ("VPB", "VPBank - Việt Nam Thịnh Vượng (970432)"),
        ("TPB", "TPBank - Tiên Phong (970423)"),
        ("STB", "Sacombank - Sài Gòn Thương Tín (970403)")
    };

    public IReadOnlyList<(string Code, string Name)> GetSupportedBanks() => SupportedBanks;

    public static string NormalizePaymentReference(string orderCode)
    {
        if (string.IsNullOrWhiteSpace(orderCode))
            return "SEVQR DATMOC";

        var compact = orderCode.Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();
        return $"SEVQR {compact}";
    }

    public VietQrPayloadDto GenerateOrderQr(StoreSettingsDto store, decimal amount, string orderCode)
    {
        var bankCode = ResolveBankCode(store.BankName);
        var bankName = !string.IsNullOrWhiteSpace(store.BankName) ? store.BankName : "VietinBank - CN HUE - PGD HUONG TRA";
        var accountNo = !string.IsNullOrWhiteSpace(store.BankAccountNumber) ? store.BankAccountNumber.Trim() : "104878263950";
        var accountHolder = !string.IsNullOrWhiteSpace(store.BankAccountHolder) ? store.BankAccountHolder.Trim().ToUpperInvariant() : "VO VAN THANH DAT";
        var cleanAmount = Math.Max(0, Math.Round(amount, 0));

        var amountStr = ((long)cleanAmount).ToString(CultureInfo.InvariantCulture);
        var content = store.UseSePayQr
            ? NormalizePaymentReference(orderCode)
            : (string.IsNullOrWhiteSpace(orderCode) ? "DATMOC CAFE" : $"TT {orderCode.Trim()}");

        var encodedInfo = Uri.EscapeDataString(content);
        var encodedHolder = Uri.EscapeDataString(accountHolder);

        var sepayUrl = $"https://qr.sepay.vn/img?acc={Uri.EscapeDataString(accountNo)}&bank={Uri.EscapeDataString(bankCode)}&amount={amountStr}&des={encodedInfo}&template=compact";
        var vietQrUrl = $"https://img.vietqr.io/image/{bankCode}-{accountNo}-compact2.png?amount={amountStr}&addInfo={encodedInfo}&accountName={encodedHolder}";

        var qrUrl = store.UseSePayQr ? sepayUrl : vietQrUrl;
        var altQrUrl = store.UseSePayQr ? vietQrUrl : sepayUrl;

        var fallbackSvg = BuildDeterministicQrSvgDataUri(
            seedText: $"VIETQR|{bankCode}|{accountNo}|{amountStr}|{content}",
            topLabel: store.UseSePayQr ? $"SEPAY QR • {bankCode}" : $"VIETQR • {bankCode}",
            bottomLabel: $"{cleanAmount:N0} VND");

        return new VietQrPayloadDto
        {
            QrImageUrl = qrUrl,
            AlternateQrImageUrl = altQrUrl,
            FallbackSvgDataUri = fallbackSvg,
            StaticShopQrUrl = !string.IsNullOrWhiteSpace(store.QrImageUrl) ? store.QrImageUrl : "/images/vietinbank-qr.jpg",
            BankCode = bankCode,
            BankName = bankName,
            AccountNumber = accountNo,
            AccountHolder = accountHolder,
            Amount = cleanAmount,
            TransferContent = content
        };
    }

    public string GenerateTableQrSvgDataUri(string tableUrl, string tableCode)
    {
        return BuildDeterministicQrSvgDataUri(
            seedText: $"TABLEQR|{tableCode}|{tableUrl}",
            topLabel: $"BÀN {tableCode}",
            bottomLabel: "QUÉT GỌI MÓN");
    }

    private static string ResolveBankCode(string? bankNameOrCode)
    {
        if (string.IsNullOrWhiteSpace(bankNameOrCode))
            return "ICB";

        var upper = bankNameOrCode.Trim().ToUpperInvariant();
        foreach (var (code, _) in SupportedBanks)
        {
            if (upper == code || upper.StartsWith(code + " ") || upper.StartsWith(code + "-") || upper.Contains($"({code})"))
                return code;
        }

        if (upper.Contains("VIETINBANK") || upper.Contains("ICB") || upper.Contains("CTG")) return "ICB";
        if (upper.Contains("VIETCOMBANK") || upper.Contains("VCB")) return "VCB";
        if (upper.Contains("TECHCOMBANK") || upper.Contains("TCB")) return "TCB";
        if (upper.Contains("BIDV")) return "BIDV";
        if (upper.Contains("ACB")) return "ACB";
        if (upper.Contains("VPBANK") || upper.Contains("VPB")) return "VPB";
        if (upper.Contains("TPBANK") || upper.Contains("TPB")) return "TPB";
        if (upper.Contains("SACOMBANK") || upper.Contains("STB")) return "STB";
        if (upper.Contains("MBBANK") || upper.Contains("MB")) return "MB";
        return "ICB";
    }

    private static string BuildDeterministicQrSvgDataUri(string seedText, string topLabel, string bottomLabel)
    {
        const int gridSize = 21;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seedText));
        var sb = new StringBuilder();
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 240 268' width='240' height='268'>");
        sb.Append("<rect width='240' height='268' rx='14' fill='#FFFFFF' stroke='#6F4E37' stroke-width='3'/>");
        sb.Append("<rect x='8' y='8' width='224' height='26' rx='8' fill='#6F4E37'/>");
        sb.Append($"<text x='120' y='26' text-anchor='middle' fill='#FFFFFF' font-family='Segoe UI, sans-serif' font-size='13' font-weight='bold'>{EscapeXml(topLabel)}</text>");

        const int startX = 25;
        const int startY = 44;
        const int cell = 9;

        bool IsFinderZone(int r, int c) =>
            (r < 7 && c < 7) || (r < 7 && c >= gridSize - 7) || (r >= gridSize - 7 && c < 7);

        void DrawFinder(int r0, int c0)
        {
            int x = startX + c0 * cell;
            int y = startY + r0 * cell;
            sb.Append($"<rect x='{x}' y='{y}' width='{7 * cell}' height='{7 * cell}' fill='#1E1B18'/>");
            sb.Append($"<rect x='{x + cell}' y='{y + cell}' width='{5 * cell}' height='{5 * cell}' fill='#FFFFFF'/>");
            sb.Append($"<rect x='{x + 2 * cell}' y='{y + 2 * cell}' width='{3 * cell}' height='{3 * cell}' fill='#6F4E37'/>");
        }

        DrawFinder(0, 0);
        DrawFinder(0, gridSize - 7);
        DrawFinder(gridSize - 7, 0);

        int bitIndex = 0;
        for (int r = 0; r < gridSize; r++)
        {
            for (int c = 0; c < gridSize; c++)
            {
                if (IsFinderZone(r, c)) continue;
                int byteIdx = (bitIndex / 8) % hash.Length;
                int bitOffset = bitIndex % 8;
                bool on = ((hash[byteIdx] >> bitOffset) & 1) == 1 || (r == 6 || c == 6) && ((r + c) % 2 == 0);
                bitIndex++;
                if (on)
                {
                    int x = startX + c * cell;
                    int y = startY + r * cell;
                    sb.Append($"<rect x='{x}' y='{y}' width='{cell}' height='{cell}' fill='#1E1B18'/>");
                }
            }
        }

        sb.Append($"<text x='120' y='254' text-anchor='middle' fill='#6F4E37' font-family='Segoe UI, sans-serif' font-size='13' font-weight='bold'>{EscapeXml(bottomLabel)}</text>");
        sb.Append("</svg>");

        var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        return $"data:image/svg+xml;base64,{base64}";
    }

    private static string EscapeXml(string input) =>
        input.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("'", "&apos;").Replace("\"", "&quot;");
}

