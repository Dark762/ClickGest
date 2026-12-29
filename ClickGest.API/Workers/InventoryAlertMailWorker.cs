using ClickGest.Application.Features.Operations;

namespace ClickGest.API.Workers;

// Delivery is at-least-once if SMTP accepts a message just before the process crashes.
// The database prevents concurrent claims and limits attempts; no credentials or recipient data are logged.
public sealed class InventoryAlertMailWorker(IServiceScopeFactory scopes,IConfiguration configuration,ILogger<InventoryAlertMailWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("Operations:AlertMailIntervalSeconds",60),15,3600)));
        do
        {
            try
            {
                using var scope=scopes.CreateScope();
                var store=scope.ServiceProvider.GetRequiredService<IOperationsStore>();
                var mail=scope.ServiceProvider.GetRequiredService<IInventoryAlertMail>();
                if(!mail.IsConfigured)continue;
                for(var i=0;i<20&&!stoppingToken.IsCancellationRequested;i++)
                {
                    var claim=await store.ClaimAlertMail(stoppingToken);
                    if(claim is null)break;
                    var recipient=await store.AlertMailRecipient(claim.Id,claim.ClaimId,stoppingToken);
                    if(recipient is null){await store.FinishAlertMail(claim.Id,claim.ClaimId,false,true,stoppingToken);continue;}
                    var sent=false;
                    try
                    {
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        timeout.CancelAfter(TimeSpan.FromSeconds(30));
                        await mail.SendAsync(recipient.Email,recipient.CompanyName,timeout.Token);
                        sent=true;
                    }
                    catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){return;}
                    catch(Exception ex){logger.LogWarning("No se pudo enviar un aviso de inventario ({ErrorType}).",ex.GetType().Name);}
                    await store.FinishAlertMail(claim.Id,claim.ClaimId,sent,false,stoppingToken);
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){return;}
            catch(Exception ex){logger.LogWarning("No se pudo procesar la cola de alertas ({ErrorType}).",ex.GetType().Name);}
        }while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}
