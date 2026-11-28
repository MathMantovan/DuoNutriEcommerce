using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DuoNutri.Infra.Email;

public class EmailOptions
{
    public const string Secao = "Email";
    public string Host { get; set; } = "";
    public int Porta { get; set; } = 587;
    public string Usuario { get; set; } = "";
    public string Senha { get; set; } = "";
    public string De { get; set; } = "";
    public bool Ssl { get; set; } = true;
}

public interface IEmailSender
{
    Task EnviarAsync(string para, string assunto, string corpo, CancellationToken ct = default);
}

/// <summary>SMTP simples. Sem Email:Host configurado, so registra no log (nao falha o checkout).</summary>
public class SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> log) : IEmailSender
{
    public async Task EnviarAsync(string para, string assunto, string corpo, CancellationToken ct = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.Host))
        {
            log.LogInformation("E-mail (SMTP nao configurado) para {Para}: {Assunto}", para, assunto);
            return;
        }
        try
        {
            using var smtp = new System.Net.Mail.SmtpClient(o.Host, o.Porta) { EnableSsl = o.Ssl, Credentials = new System.Net.NetworkCredential(o.Usuario, o.Senha) };
            using var msg = new System.Net.Mail.MailMessage(o.De, para, assunto, corpo) { IsBodyHtml = false };
            await smtp.SendMailAsync(msg, ct);
        }
        catch (Exception e) { log.LogError(e, "Falha ao enviar e-mail para {Para}", para); }
    }
}
