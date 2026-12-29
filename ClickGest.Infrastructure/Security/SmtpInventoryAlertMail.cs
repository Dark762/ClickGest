using ClickGest.Application.Features.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System.Net;
using System.Net.Mail;

namespace ClickGest.Infrastructure.Security;

public sealed class SmtpInventoryAlertMail(IConfiguration configuration,IHostEnvironment environment):IInventoryAlertMail
{
    public bool IsConfigured=>!string.IsNullOrWhiteSpace(configuration["Mail:Host"])&&!string.IsNullOrWhiteSpace(configuration["Mail:From"]);
    public async Task SendAsync(string email,string companyName,CancellationToken cancellationToken)
    {
        if(!IsConfigured)throw new InvalidOperationException("SMTP no configurado.");
        var ssl=configuration.GetValue("Mail:EnableSsl",true);
        if(!ssl&&!environment.IsDevelopment())throw new InvalidOperationException("SMTP sin TLS solo se permite en Development.");
        using var smtp=new SmtpClient(configuration["Mail:Host"]!,configuration.GetValue("Mail:Port",587)){EnableSsl=ssl};
        if(!string.IsNullOrWhiteSpace(configuration["Mail:Username"]))
            smtp.Credentials=new NetworkCredential(configuration["Mail:Username"],configuration["Mail:Password"]);
        using var message=new MailMessage(configuration["Mail:From"]!,email,"ClickGest: alertas de inventario",
            $"Hay alertas de inventario pendientes de revisar en {companyName}. Accede a tu empresa en ClickGest y consulta Inventario > Alertas. Puedes deshabilitar estos avisos desde la configuración si dispones de permisos.");
        await smtp.SendMailAsync(message,cancellationToken);
    }
}
