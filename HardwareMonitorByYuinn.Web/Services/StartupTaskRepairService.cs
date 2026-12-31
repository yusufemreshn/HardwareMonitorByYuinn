using HardwareMonitorByYuinn.Web.Startup;

namespace HardwareMonitorByYuinn.Web.Services;

/// <summary>
/// Eski sürümlerin kurduğu otomatik başlatma görevini (bkz. StartupTaskSettings) uygulama açılışında bir
/// kez onarır; böylece kullanıcının yeni sürümde otomatik başlatmayı yeniden kaydetmesi gerekmez.
/// </summary>
public sealed class StartupTaskRepairService(ILogger<StartupTaskRepairService> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(() =>
    {
        try
        {
            if (StartupTaskSettings.EnsureUnrestricted())
            {
                logger.LogInformation("Otomatik başlatma görevinin pil ve süre kısıtlamaları kaldırıldı");
            }
        }
        catch (Exception ex)
        {
            // Onarım başarısız olsa bile uygulamayı etkilememeli; bir sonraki açılışta yeniden denenir.
            logger.LogWarning(ex, "Otomatik başlatma görevi onarılamadı");
        }
    }, stoppingToken);
}
