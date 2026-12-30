namespace ClickGest.Application.Features.Operations;

public interface IInventoryAlertMail
{
 bool IsConfigured {get;}
 Task SendAsync(string email,string companyName,CancellationToken cancellationToken);
}
