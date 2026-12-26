using ClickGest.Application.Features.Accounts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System.Net;
using System.Net.Mail;

namespace ClickGest.Infrastructure.Security;

/// <summary>Optional configured transactional mail transport. Credentials are provided by environment or User Secrets.</summary>
public sealed class SmtpAccountTokenDelivery(IConfiguration configuration, IHostEnvironment environment) : IAccountTokenDelivery
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(configuration["Mail:Host"]) && !string.IsNullOrWhiteSpace(configuration["Mail:From"]);
    public async Task SendAsync(string email, string purpose, string token)
    {
        if (!IsConfigured) throw new InvalidOperationException("Mail delivery is not configured.");
        var enableSsl = configuration.GetValue("Mail:EnableSsl", true);
        if (!enableSsl && !environment.IsDevelopment())
            throw new InvalidOperationException("SMTP sin TLS solo se permite en Development.");
        using var smtp = new SmtpClient(configuration["Mail:Host"]!, configuration.GetValue("Mail:Port", 587)) { EnableSsl = enableSsl };
        var username = configuration["Mail:Username"];
        if (!string.IsNullOrWhiteSpace(username)) smtp.Credentials = new NetworkCredential(username, configuration["Mail:Password"]);
        if (purpose is "registration" or "registration_exists")
        {
            bool exists = purpose == "registration_exists";
            using var registration = new MailMessage(configuration["Mail:From"]!, email,
                exists ? "ClickGest: solicitud de registro" : "ClickGest: confirma tu registro",
                exists ? "Ya hay una cuenta asociada a este correo. Inicia sesión o usa la recuperación de contraseña en ClickGest. Si no solicitaste el registro, ignora este mensaje." :
                $"Introduce este código en la pantalla de registro de ClickGest para verificar tu correo y completar tu perfil:\n\n{token}\n\nCaduca en 30 minutos. Si no lo solicitaste, ignora este mensaje. No compartas el código.");
            await smtp.SendMailAsync(registration); return;
        }
        bool verify = purpose == "verify";
        using var msg = new MailMessage(configuration["Mail:From"]!, email, verify ? "ClickGest: verifica tu correo" : "ClickGest: recuperación de cuenta",
            $"Introduce este código en ClickGest para {(verify ? "verificar tu correo" : "restablecer tu contraseña")}:\n\n{token}\n\nCaduca en 30 minutos. Si no lo solicitaste, ignora este mensaje.");
        await smtp.SendMailAsync(msg);
    }
}
