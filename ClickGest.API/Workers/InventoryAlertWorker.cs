using ClickGest.Application.Features.Operations;

namespace ClickGest.API.Workers;

// MVP: hosted worker, durable deduplicated current alerts, one scan across API replicas.
public sealed class InventoryAlertWorker(IServiceScopeFactory scopes,ILogger<InventoryAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                using var scope=scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IOperationsStore>().RefreshInventoryAlerts(stoppingToken);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){return;}
            catch(Exception ex){logger.LogWarning("No se pudo actualizar las alertas de inventario ({ErrorType}); se reintentará.",ex.GetType().Name);}
        }while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}
