using System.Net;
using System.Net.Mail;
using System.Threading.Channels;

namespace AslanElektrik.Web.Services;

/// <summary>
/// SMTP ayarları (appsettings / ortam değişkeni: Mail__Host, Mail__Port, Mail__User, Mail__Password, Mail__To).
/// Şifre boşsa mail gönderilmez, form yine veritabanına kaydedilir.
/// </summary>
public class MailOptions
{
    public string Host { get; set; } = "mail.aslanerogluelektrik.com";
    public int Port { get; set; } = 587;          // 587 = STARTTLS
    public bool Ssl { get; set; } = true;
    public string User { get; set; } = "info@aslanerogluelektrik.com";
    public string? Password { get; set; }
    public string? To { get; set; }               // boşsa User adresine gider
    public string FromName { get; set; } = "Aslaneroğlu Elektrik Web Sitesi";

    public bool Enabled => !string.IsNullOrWhiteSpace(Password) && !string.IsNullOrWhiteSpace(Host);
}

public record OutgoingMail(string? To, string Subject, string Body, string? ReplyTo);

/// <summary>Mailleri sıraya alır, arka planda gönderir; form isteği SMTP'yi beklemez.</summary>
public class Mailer(MailOptions options, ILogger<Mailer> log) : BackgroundService
{
    private readonly Channel<OutgoingMail> queue = Channel.CreateBounded<OutgoingMail>(
        new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest });

    public bool Enabled => options.Enabled;

    public void Enqueue(OutgoingMail mail)
    {
        if (!options.Enabled)
        {
            log.LogInformation("Mail ayarı yok (Mail:Password boş), bildirim gönderilmedi: {Subject}", mail.Subject);
            return;
        }
        queue.Writer.TryWrite(mail);
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await foreach (var mail in queue.Reader.ReadAllAsync(stop))
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    await SendAsync(mail, stop);
                    log.LogInformation("Bildirim maili gönderildi: {Subject}", mail.Subject);
                    break;
                }
                catch (Exception ex) when (!stop.IsCancellationRequested)
                {
                    log.LogError(ex, "Mail gönderilemedi (deneme {Attempt}/3): {Subject}", attempt, mail.Subject);
                    if (attempt < 3) await Task.Delay(TimeSpan.FromSeconds(20 * attempt), stop);
                }
            }
        }
    }

    private async Task SendAsync(OutgoingMail mail, CancellationToken ct)
    {
        var to = string.IsNullOrWhiteSpace(mail.To) ? (string.IsNullOrWhiteSpace(options.To) ? options.User : options.To) : mail.To;
        using var msg = new MailMessage
        {
            From = new MailAddress(options.User, options.FromName),
            Subject = mail.Subject,
            Body = mail.Body,
            IsBodyHtml = false,
            BodyEncoding = System.Text.Encoding.UTF8,
            SubjectEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var addr in to.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            msg.To.Add(addr);
        if (!string.IsNullOrWhiteSpace(mail.ReplyTo) && MailAddress.TryCreate(mail.ReplyTo, out var reply))
            msg.ReplyToList.Add(reply);

        using var smtp = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = options.Ssl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Credentials = new NetworkCredential(options.User, options.Password),
            Timeout = 30_000,
        };
        await smtp.SendMailAsync(msg, ct);
    }
}
