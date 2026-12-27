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
        if (purpose is "subscription_approved" or "subscription_rejected")
        {
            var approved=purpose=="subscription_approved";
            using var notification=new MailMessage(configuration["Mail:From"]!,email,
                "ClickGest: solicitud de suscripción " + (approved?"aprobada":"rechazada"),
                $"Tu solicitud para el plan {token} ha sido {(approved?"aprobada":"rechazada")}. Consulta el estado en Mi suscripción de ClickGest.");
            await smtp.SendMailAsync(notification);return;
        }
        if (purpose == "ownership_transfer")
        {
            var link = BuildLink(configuration["Mail:PublicWebUrl"], token, "/settings/companies");
            var page = new UriBuilder(link) { Fragment = "" }.Uri;
            using var transfer = new MailMessage(configuration["Mail:From"]!, email,
                "ClickGest: solicitud de transferencia de propiedad",
                $"Te han propuesto ser propietario de una empresa. Inicia sesión con tu propia cuenta, elige la empresa correspondiente y abre Mis empresas: {page}\n\nEn la sección Propiedad, confirma con tu contraseña y este código de un solo uso:\n\n{token}\n\nCaduca en 24 horas. No compartas el código. La suscripción no se transfiere.");
            await smtp.SendMailAsync(transfer);
            return;
        }
        if (purpose == "invitation")
        {
            var link = BuildInvitationLink(configuration["Mail:PublicWebUrl"], token);
            using var invite = new MailMessage(configuration["Mail:From"]!, email,
                "ClickGest: invitación a una empresa",
                $"Te han invitado a formar parte de un equipo en ClickGest.\n\nAbre este enlace para aceptar la invitación:\n{link}\n\nSi ya tienes cuenta, usa tu contraseña habitual. El enlace caduca en 48 horas, es de un solo uso y no debes compartirlo.");
            var safeLink = WebUtility.HtmlEncode(link.AbsoluteUri);
            invite.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                $"<html lang=\"es\"><body><h1>Únete a tu equipo en ClickGest</h1><p>Has recibido una invitación a una empresa.</p><p><a href=\"{safeLink}\">Aceptar invitación</a></p><p>El enlace caduca en 48 horas. Si ya tienes cuenta utiliza tu contraseña habitual. No compartas el enlace.</p></body></html>",
                System.Text.Encoding.UTF8, "text/html"));
            await smtp.SendMailAsync(invite);
            return;
        }
        if (purpose == "reset")
        {
            var link = BuildResetLink(configuration["Mail:PublicWebUrl"], token);
            using var reset = new MailMessage(configuration["Mail:From"]!, email,
                "ClickGest: restablece tu contraseña",
                $"Hemos recibido una solicitud para restablecer tu contraseña de ClickGest.\n\nAbre este enlace para crear una nueva contraseña:\n{link}\n\nEl enlace es de un solo uso y caduca en 30 minutos. Si no lo solicitaste, ignora este mensaje. No compartas el enlace.");
            var safeLink = WebUtility.HtmlEncode(link.AbsoluteUri);
            reset.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                $"<html lang=\"es\"><body><h1>Restablece tu contraseña</h1><p>Hemos recibido una solicitud para restablecer tu contraseña de ClickGest.</p><p><a href=\"{safeLink}\">Crear nueva contraseña</a></p><p>El enlace es de un solo uso y caduca en 30 minutos. Si no lo solicitaste, ignora este mensaje. No compartas el enlace.</p></body></html>",
                System.Text.Encoding.UTF8, "text/html"));
            await smtp.SendMailAsync(reset);
            return;
        }

        if (purpose != "verify") throw new ArgumentException("Unsupported account token purpose.");
        using var msg = new MailMessage(configuration["Mail:From"]!, email, "ClickGest: verifica tu correo",
            $"Introduce este código en ClickGest para verificar tu correo:\n\n{token}\n\nCaduca en 30 minutos. Si no lo solicitaste, ignora este mensaje.");
        await smtp.SendMailAsync(msg);
    }

    public static Uri BuildResetLink(string? publicWebUrl, string token) =>
        BuildLink(publicWebUrl, token, "/account/reset");

    public static Uri BuildInvitationLink(string? publicWebUrl, string token) =>
        BuildLink(publicWebUrl, token, "/invitations/accept");

    private static Uri BuildLink(string? publicWebUrl, string token, string path)
    {
        if (!Uri.TryCreate(publicWebUrl, UriKind.Absolute, out var web) ||
            web.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(web.Host) ||
            web.UserInfo.Length != 0 || web.Query.Length != 0 || web.Fragment.Length != 0)
            throw new InvalidOperationException("Mail:PublicWebUrl must be an absolute HTTPS web URL.");
        if (token is not { Length: 64 } || !token.All(Uri.IsHexDigit))
            throw new ArgumentException("Invalid recovery token.");
        return new UriBuilder(web)
        {
            Path = web.AbsolutePath.TrimEnd('/') + path,
            Fragment = "token=" + token
        }.Uri;
    }
}
