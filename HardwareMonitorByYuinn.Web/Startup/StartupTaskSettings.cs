using System.Runtime.InteropServices;

namespace HardwareMonitorByYuinn.Web.Startup;

/// <summary>
/// Otomatik başlatma görevinin çalışma koşullarını düzeltir. schtasks /Create, görevi "pilde başlatma",
/// "pile geçince durdur" ve 72 saatlik süre sınırı varsayılanlarıyla kurar ve bunları değiştirecek bir
/// parametre sunmaz; sonuçta laptop şarjdan çekildiği anda Windows uygulamayı hiçbir hata/log bırakmadan
/// sonlandırır. Ayarlar COM üzerinden değiştirilir: schtasks /XML çıktısı konsol kod sayfasından geçtiği
/// için geri yazıldığında yoldaki bazı karakterleri bozabilir.
/// </summary>
internal static class StartupTaskSettings
{
    public const string TaskName = "HardwareMonitorByYuinn";

    private const string NoTimeLimit = "PT0S";
    private const int TaskUpdate = 4;
    private const int LogonInteractiveToken = 3;

    /// <returns>Görev değiştirildiyse true; görev yoksa ya da ayarlar zaten doğruysa false.</returns>
    public static bool EnsureUnrestricted(string taskName = TaskName)
    {
        Type serviceType = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!;
        dynamic service = Activator.CreateInstance(serviceType)!;
        try
        {
            service.Connect();
            dynamic folder = service.GetFolder("\\");

            dynamic task;
            try
            {
                task = folder.GetTask(taskName);
            }
            catch (FileNotFoundException)
            {
                // Otomatik başlatma kapalı; düzeltilecek bir görev yok.
                return false;
            }

            dynamic definition = task.Definition;
            dynamic settings = definition.Settings;
            if (!(bool)settings.DisallowStartIfOnBatteries
                && !(bool)settings.StopIfGoingOnBatteries
                && (string)settings.ExecutionTimeLimit == NoTimeLimit)
            {
                return false;
            }

            settings.DisallowStartIfOnBatteries = false;
            settings.StopIfGoingOnBatteries = false;
            settings.ExecutionTimeLimit = NoTimeLimit;
            folder.RegisterTaskDefinition(taskName, definition, TaskUpdate, null, null, LogonInteractiveToken, null);
            return true;
        }
        finally
        {
            Marshal.FinalReleaseComObject(service);
        }
    }
}
