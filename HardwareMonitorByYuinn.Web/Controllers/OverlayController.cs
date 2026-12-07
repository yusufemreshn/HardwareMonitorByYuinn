using System.Drawing;
using HardwareMonitorByYuinn.Web.Desktop.Overlay;
using HardwareMonitorByYuinn.Web.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace HardwareMonitorByYuinn.Web.Controllers;

/// <summary>
/// Oyun içi izleme panelinin (overlay) Ayarlar sayfasından okunup yapılandırılması. Gerçek ayar
/// deposu Desktop/Overlay/OverlaySettingsStore.cs'dedir (HKCU); bu controller yalnızca okuma/yazma
/// uç noktalarıdır — <see cref="DesktopShellController"/> ile aynı şekil.
/// </summary>
public sealed class OverlayController : Controller
{
    private readonly IStringLocalizer<SharedResource> _localizer;

    public OverlayController(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    [HttpGet]
    public IActionResult Status()
    {
        OverlaySettings s = OverlaySettingsStore.Load();
        return Json(new
        {
            enabled = s.Enabled,
            layout = s.Layout,
            corner = s.Corner.ToString(),
            offsetX = s.OffsetXPercent,
            offsetY = s.OffsetYPercent,
            fontSize = s.FontSize.ToString(),
            onlyShowDuringGame = s.OnlyShowDuringGame,
            backgroundColor = ToHex(s.BackgroundColor),
            backgroundOpacity = s.BackgroundOpacity,
            labelColor = ToHex(s.LabelColor),
            valueColor = ToHex(s.ValueColor),
            monitor = s.Monitor,
            monitors = ListMonitors(s.Monitor),
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Configure(
        bool enabled,
        string layout,
        string corner,
        string offsetX,
        string offsetY,
        string fontSize,
        bool onlyShowDuringGame,
        string backgroundColor,
        int backgroundOpacity,
        string labelColor,
        string valueColor,
        string? monitor)
    {
        // "Birincil ekran" boş dize olarak gönderilir; model binder bunu null yapar.
        string parsedMonitor = monitor ?? OverlayPlacement.PrimaryMonitor;
        if (!OverlayPlacement.IsValidMonitorSetting(parsedMonitor))
        {
            return BadRequest(new { error = _localizer["Geçersiz değer."].Value });
        }

        if (!Enum.TryParse(corner, out OverlayCorner parsedCorner))
        {
            return BadRequest(new { error = _localizer["Geçersiz değer."].Value });
        }

        if (!Enum.TryParse(fontSize, out OverlayFontSize parsedFontSize))
        {
            return BadRequest(new { error = _localizer["Geçersiz değer."].Value });
        }

        // double offsetX/offsetY olarak alınsaydı, ASP.NET Core model binder'ı bunu o anki istek
        // KÜLTÜRÜNE (uygulamanın varsayılanı Türkçe — ondalık ayıracı VİRGÜL) göre ayrıştırırdı;
        // ama tarayıcı tarafı (settings.js) JS Number.toString() ile NOKTA ondalık ayıracı kullanan
        // bir dize gönderiyor ("73.42" gibi). Türkçe kültürde "." grup (binlik) ayıracı sayıldığından
        // "73.42" "7342" gibi anlamsız büyük bir sayıya dönüşüp Math.Clamp ile 100'e yapışıyor,
        // overlay köşeye "sıçrıyordu" (gerçek kullanıcı geri bildirimi). Bu yüzden string olarak
        // alınıp InvariantCulture ile elle ayrıştırılıyor — tıpkı OverlaySettingsStore.ReadPercent'in
        // kayıt defterini okurken yaptığı gibi.
        if (!double.TryParse(offsetX, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsedOffsetX)
            || !double.TryParse(offsetY, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsedOffsetY))
        {
            return BadRequest(new { error = _localizer["Geçersiz değer."].Value });
        }

        // Kullanıcı tüm metrik kutularını kaldırırsa tarayıcı tarafı boş bir dize gönderir; bu,
        // "hiçbiri" anlamına gelir, geçersiz bir değer değil (bkz. OverlayLayoutFormat.IsValid).
        if (!OverlayLayoutFormat.IsValid(layout))
        {
            return BadRequest(new { error = _localizer["Geçersiz değer."].Value });
        }

        if (!TryParseColor(backgroundColor, out Color parsedBackgroundColor)
            || !TryParseColor(labelColor, out Color parsedLabelColor)
            || !TryParseColor(valueColor, out Color parsedValueColor))
        {
            return BadRequest(new { error = _localizer["Geçersiz değer."].Value });
        }

        var settings = new OverlaySettings(
            enabled,
            layout ?? string.Empty,
            parsedCorner,
            Math.Clamp(parsedOffsetX, 0, 100),
            Math.Clamp(parsedOffsetY, 0, 100),
            parsedFontSize,
            onlyShowDuringGame,
            parsedBackgroundColor,
            Math.Clamp(backgroundOpacity, 0, 100),
            parsedLabelColor,
            parsedValueColor,
            parsedMonitor);

        OverlaySettingsStore.Save(settings);
        return Ok(new { success = true });
    }

    // Windows aygıt adındaki numara (DISPLAY5 gibi) Ayarlar'da görülen ekran numarasıyla eşleşmez;
    // etikette soldan sağa sıra numarası ve çözünürlük gösterilir.
    private List<object> ListMonitors(string selected)
    {
        Screen[] screens = [.. Screen.AllScreens.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top)];
        List<OverlayMonitor> layout = [.. screens.Select(s => new OverlayMonitor(s.DeviceName, s.Bounds, s.WorkingArea, s.Primary))];
        List<object> monitors = [];
        for (int i = 0; i < screens.Length; i++)
        {
            Screen screen = screens[i];
            string label = $"{_localizer["Ekran {0}", i + 1].Value} — {screen.Bounds.Width}×{screen.Bounds.Height}";
            if (screen.Primary)
            {
                label += $" ({_localizer["birincil"].Value})";
            }

            // primary/hasRightNeighbor: Ayarlar önizlemesi serbest konumda gerçek panelle aynı sağ sınırı kullansın.
            monitors.Add(new { id = screen.DeviceName, label, primary = screen.Primary, hasRightNeighbor = OverlayPlacement.HasRightNeighbor(layout[i], layout) });
        }

        // Kayıtlı ekran şu an bağlı değilse listede tutulur; yoksa Kaydet'e basmak seçimi silerdi.
        if (selected is not (OverlayPlacement.PrimaryMonitor or OverlayPlacement.AutoMonitor)
            && screens.All(s => s.DeviceName != selected))
        {
            monitors.Add(new { id = selected, label = _localizer["Kayıtlı ekran (bağlı değil)"].Value, primary = false, hasRightNeighbor = false });
        }

        return monitors;
    }

    private static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static bool TryParseColor(string hex, out Color color)
    {
        try
        {
            color = ColorTranslator.FromHtml(hex);
            return true;
        }
        catch (Exception)
        {
            color = default;
            return false;
        }
    }
}
