using System.Net;
using System.Net.Mail;

namespace VisoHelp.Api.Services;

/// <summary>
/// E-mail transacional via SMTP configurado por ambiente:
/// Email__Host, Email__Port, Email__User, Email__Password, Email__From,
/// Email__EnableSsl. Sem Email__Host o envio e no-op (loga e segue):
/// nenhum fluxo quebra por falta de SMTP.
/// </summary>
public interface IEmailSender
{
    bool IsConfigured { get; }
    Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

public class SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(configuration["Email:Host"]);

    public async Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        var host = configuration["Email:Host"]?.Trim();
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(to))
        {
            logger.LogInformation("E-mail nao enviado (SMTP nao configurado): {Subject}", subject);
            return false;
        }

        try
        {
            var port = int.TryParse(configuration["Email:Port"], out var p) ? p : 587;
            var user = configuration["Email:User"]?.Trim();
            var password = configuration["Email:Password"];
            var from = configuration["Email:From"]?.Trim();
            if (string.IsNullOrWhiteSpace(from))
                from = user;
            if (string.IsNullOrWhiteSpace(from))
            {
                logger.LogWarning("E-mail nao enviado: Email:From/Email:User nao configurados.");
                return false;
            }

            using var message = new MailMessage(from, to.Trim(), subject, body);
            using var client = new SmtpClient(host, port)
            {
                EnableSsl = !bool.TryParse(configuration["Email:EnableSsl"], out var ssl) || ssl,
                Timeout = 15000
            };
            if (!string.IsNullOrWhiteSpace(user))
                client.Credentials = new NetworkCredential(user, password ?? "");

            await client.SendMailAsync(message, ct);
            return true;
        }
        catch (Exception ex)
        {
            // E-mail nunca derruba o fluxo principal (cadastro/chamado/reset).
            logger.LogWarning(ex, "Falha ao enviar e-mail: {Subject}", subject);
            return false;
        }
    }
}
