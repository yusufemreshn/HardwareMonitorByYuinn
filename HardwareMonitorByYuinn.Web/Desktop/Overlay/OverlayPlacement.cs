using System.Drawing;
using System.Text.RegularExpressions;

namespace HardwareMonitorByYuinn.Web.Desktop.Overlay;

/// <summary>Yerleşim hesabında kullanılan monitör bilgisi (<c>Screen</c>'in test edilebilir karşılığı).</summary>
internal readonly record struct OverlayMonitor(string DeviceName, Rectangle Bounds, Rectangle WorkingArea, bool IsPrimary);

/// <summary>
/// Overlay'in hangi monitörde ve o monitörün neresinde duracağına dair saf hesaplar. Pencere/Win32
/// çağrısı içermez; <see cref="OverlayForm"/> girdileri toplayıp buraya verir.
/// </summary>
internal static partial class OverlayPlacement
{
    /// <summary>Ayar değeri: Windows'un o anki birincil ekranı (varsayılan).</summary>
    internal const string PrimaryMonitor = "";

    /// <summary>Ayar değeri: algılanan oyunun bulunduğu ekran.</summary>
    internal const string AutoMonitor = "auto";

    // Bunların dışında yalnızca Windows aygıt adı (\\.\DISPLAY1 gibi) geçerlidir.
    [GeneratedRegex(@"^\\\\\.\\DISPLAY\d+$")]
    private static partial Regex DeviceNamePattern();

    internal static bool IsValidMonitorSetting(string value) =>
        value is PrimaryMonitor or AutoMonitor || DeviceNamePattern().IsMatch(value);

    /// <summary>
    /// Ayara göre hedef monitörü seçer. İstenen monitör şu an bağlı değilse birincile düşer; ayarın
    /// kendisi değiştirilmez, böylece monitör geri takıldığında overlay oraya döner.
    /// </summary>
    internal static OverlayMonitor Resolve(string setting, IReadOnlyList<OverlayMonitor> monitors, string? gameDeviceName)
    {
        string? wanted = setting == AutoMonitor ? gameDeviceName : setting;
        foreach (OverlayMonitor monitor in monitors)
        {
            if (monitor.DeviceName == wanted)
            {
                return monitor;
            }
        }

        foreach (OverlayMonitor monitor in monitors)
        {
            if (monitor.IsPrimary)
            {
                return monitor;
            }
        }

        var fallback = new Rectangle(0, 0, 1920, 1080);
        return monitors.Count > 0 ? monitors[0] : new OverlayMonitor(string.Empty, fallback, fallback, true);
    }

    internal static bool HasRightNeighbor(OverlayMonitor target, IReadOnlyList<OverlayMonitor> monitors) =>
        monitors.Any(m => m.Bounds.Left == target.Bounds.Right
            && m.Bounds.Top < target.Bounds.Bottom
            && m.Bounds.Bottom > target.Bounds.Top);

    internal static Point Locate(
        OverlayCorner corner,
        double offsetXPercent,
        double offsetYPercent,
        Size size,
        int margin,
        OverlayMonitor target,
        bool hasRightNeighbor)
    {
        Rectangle area = target.WorkingArea;
        // Panel ekrandan genişse (ör. dikey monitörde çok metrik yan yana) sağ köşeler sol komşu
        // ekrana sarkardı; sol kenarda durdurulur.
        int rightAlignedX = Math.Max(area.Left, area.Right - margin - size.Width);
        return corner switch
        {
            OverlayCorner.TopLeft => new Point(area.Left + margin, area.Top + margin),
            OverlayCorner.BottomRight => new Point(rightAlignedX, area.Bottom - margin - size.Height),
            OverlayCorner.BottomLeft => new Point(area.Left + margin, area.Bottom - margin - size.Height),
            // Serbest modda WorkingArea DEĞİL, ekranın TAM fiziksel sınırları (Bounds) kullanılır:
            // WorkingArea görev çubuğunu dışarıda bırakır, bu yüzden %100 bile görev çubuğu
            // genişliği kadar erken durup kullanıcının "sağa tam gitmiyor" diye algıladığı bir boşluk
            // bırakıyordu. Overlay zaten tıklama geçirgen (click-through) olduğundan görev çubuğunun
            // üzerine gelmesi işlevsel bir sorun değil — kullanıcı serbest modda bilerek tam kontrolü
            // istiyor (gerçek kullanıcı geri bildirimi).
            OverlayCorner.Custom => CustomLocation(target.Bounds, size, offsetXPercent, offsetYPercent, hasRightNeighbor),
            _ => new Point(rightAlignedX, area.Top + margin), // TopRight
        };
    }

    // OffsetXPercent/OffsetYPercent, kutunun gidebileceği TOPLAM MESAFE içindeki konumunun yüzdesidir
    // (0 = en sola/üste, 100 = en sağa/alta) — ekranın HAM genişliğinin yüzdesi DEĞİL (bkz.
    // settings.js'teki aynı düzeltme; önizleme küçük sahnesine oranla büyük, gerçek overlay gerçek
    // ekrana oranla küçük olduğundan ham genişliğe göre hesap ikisinde tutarsız sonuç verirdi).
    //
    // Sol/üst/alt kenarlar TAM ekrana yaslı (taşma yok, ilk sürümdeki gibi) — yalnızca SAĞ kenar
    // kutunun %10'u kadar ötesine taşabiliyor (kullanıcı geri bildirimiyle birkaç kez ayarlandı:
    // %50 → %25 → %40 → %5 → son olarak %10'da karar kılındı). Sağda bitişik bir monitör varsa
    // taşma kapatılır, aksi hâlde kutunun ucu komşu ekranda görünür.
    private static Point CustomLocation(Rectangle area, Size size, double offsetXPercent, double offsetYPercent, bool hasRightNeighbor)
    {
        int rightOvershoot = hasRightNeighbor ? 0 : (int)Math.Round(size.Width * 0.10);
        int minX = area.Left;
        int maxX = area.Right - size.Width + rightOvershoot;
        int minY = area.Top;
        int maxY = area.Bottom - size.Height;

        int travelX = Math.Max(0, maxX - minX);
        int travelY = Math.Max(0, maxY - minY);
        int x = minX + (int)Math.Round(travelX * offsetXPercent / 100.0);
        int y = minY + (int)Math.Round(travelY * offsetYPercent / 100.0);
        return new Point(x, y);
    }
}

/// <summary>
/// "Oyunun olduğu ekran" seçeneği için hangi monitörün oyun monitörü sayılacağını hatırlar.
/// FPS algılaması kare sunan HER ön plan uygulamasını (Discord, Steam, VS Code vb.) raporladığından
/// süreç adı eşleşmesi tek başına yetmez: kenarlıksız tam ekran bir pencere hedefi her zaman
/// değiştirir; başka bir sürecin pencereli uygulaması ise yalnızca hatırlanan tam ekran pencere
/// artık yoksa (kapandıysa, gizlendiyse ya da tam ekrandan çıktıysa) değiştirebilir. Böylece ikinci
/// ekranda bir uygulamaya tıklamak paneli oyundan koparmaz.
/// </summary>
internal sealed class OverlayGameMonitorTracker
{
    private readonly Func<nint, bool> _stillHoldsFullscreen;
    private (int ProcessId, nint Window)? _fullscreen;

    /// <param name="stillHoldsFullscreen">
    /// Verilen pencere hâlâ tam ekran oyun sayılıyor mu (simge durumuna küçültülmüş olması dahil).
    /// </param>
    internal OverlayGameMonitorTracker(Func<nint, bool> stillHoldsFullscreen) => _stillHoldsFullscreen = stillHoldsFullscreen;

    internal string? DeviceName { get; private set; }

    internal void Observe(int processId, nint window, string deviceName, bool isFullscreen)
    {
        if (isFullscreen)
        {
            _fullscreen = (processId, window);
        }
        else if (_fullscreen is { } remembered && remembered.ProcessId != processId && _stillHoldsFullscreen(remembered.Window))
        {
            return;
        }

        DeviceName = deviceName;
    }
}
