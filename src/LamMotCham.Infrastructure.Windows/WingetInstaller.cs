using LamMotCham.Domain;

namespace LamMotCham.Infrastructure.Windows;

public sealed record SoftwarePackage(string Id, string Name, string Category, string Description, bool DefaultSelected = false, bool NeedsSeparateConsent = false);

public sealed class WingetInstaller
{
    // Exact IDs only; source winget verifies the installer hash from its manifest.
    public static IReadOnlyList<SoftwarePackage> Catalog { get; } =
    [
        new("Google.Chrome", "Google Chrome", "Trình duyệt", "Trình duyệt web phổ biến", true),
        new("Brave.Brave", "Brave", "Trình duyệt", "Trình duyệt tích hợp chặn quảng cáo", true),
        new("Foxit.FoxitReader", "Foxit PDF Reader", "PDF", "Đọc và chú thích PDF", true),
        new("Adobe.Acrobat.Reader.64-bit", "Adobe Acrobat Reader", "PDF", "Trình đọc PDF; tùy chọn"),
        new("SumatraPDF.SumatraPDF", "SumatraPDF", "PDF", "Trình đọc PDF gọn nhẹ"),
        new("UniKey.UniKey", "UniKey", "Tiện ích", "Bộ gõ tiếng Việt", true),
        new("RARLab.WinRAR", "WinRAR", "Tiện ích", "Giải nén; lưu ý điều khoản bản quyền/phiên bản dùng thử", false, true),
        new("7zip.7zip", "7-Zip", "Tiện ích", "Giải nén miễn phí", true),
        new("VideoLAN.VLC", "VLC", "Media", "Phát video và âm thanh"),
        new("CodecGuide.K-LiteCodecPack.Standard", "K-Lite Codec Pack", "Media", "Bộ codec Standard", true),
        new("Zoom.Zoom", "Zoom", "Liên lạc", "Họp trực tuyến", true),
        new("VNGCorp.Zalo", "Zalo", "Liên lạc", "Ứng dụng liên lạc", true),
        new("DucFabulous.UltraViewer", "UltraViewer", "Hỗ trợ từ xa", "Chỉ cài khi khách hàng đồng ý; không tự cấu hình truy cập", false, true)
    ];

    public async Task<bool> IsAvailableAsync()
    {
        try { return (await ProcessRunner.RunAsync("winget.exe", ["--version"], TimeSpan.FromSeconds(15))).Success; }
        catch { return false; }
    }

    public async Task<bool> IsInstalledAsync(SoftwarePackage package)
    {
        EnsureCatalog(package);
        var result = await ProcessRunner.RunAsync("winget.exe",
            ["list","--id",package.Id,"--exact","--source","winget","--accept-source-agreements","--disable-interactivity"],
            TimeSpan.FromSeconds(45));
        return result.Success && result.Output.Split('\n').Any(line =>
            line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(package.Id, StringComparer.OrdinalIgnoreCase));
    }

    public async Task<TaskResult> InstallAsync(SoftwarePackage package)
    {
        EnsureCatalog(package);
        try
        {
            if (await IsInstalledAsync(package)) return TaskResult.Skip("Đã cài; không cài lại.");
            var show = await ProcessRunner.RunAsync("winget.exe",
                ["show","--id",package.Id,"--exact","--source","winget","--accept-source-agreements","--disable-interactivity"],
                TimeSpan.FromSeconds(45));
            if (!show.Success) return TaskResult.Fail("Không tìm thấy gói đúng ID tại nguồn winget.");
            var result = await ProcessRunner.RunAsync("winget.exe",
                ["install","--id",package.Id,"--exact","--source","winget","--silent","--accept-package-agreements","--accept-source-agreements","--disable-interactivity"]);
            if (!result.Success) return TaskResult.Fail($"WinGet trả mã 0x{unchecked((uint)result.ExitCode):X8}; {Trim(result.Summary)}");
            return await IsInstalledAsync(package)
                ? TaskResult.Success("Đã cài và WinGet xác nhận.")
                : TaskResult.Review("WinGet báo thành công nhưng chưa xác minh được trạng thái. Kiểm tra thủ công.");
        }
        catch (Exception ex) { return TaskResult.Fail(ex.Message); }
    }

    private static void EnsureCatalog(SoftwarePackage p)
    {
        if (!Catalog.Any(x => x.Id == p.Id)) throw new InvalidOperationException("Gói không có trong danh mục.");
    }
    private static string Trim(string s) => s.Length > 280 ? s[^280..] : s;
}
