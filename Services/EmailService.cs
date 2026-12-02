using System.Net;
using System.Net.Mail;
using YoutubeUtils.Options;

namespace YoutubeUtils.Services;

/// <summary>
/// Sends a single notification email to the configured recipients.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(string subject, string body, CancellationToken ct = default);
}

/// <summary>
/// SMTP-backed <see cref="IEmailSender"/> using the in-box <see cref="SmtpClient"/>.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailSettings _settings;
    private readonly NotificationOptions _notifications;

    public SmtpEmailSender(EmailSettings settings, NotificationOptions notifications)
    {
        _settings = settings;
        _notifications = notifications;
    }

    public async Task SendAsync(string subject, string body, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.SmtpPassword))
        {
            throw new InvalidOperationException("EmailSettings.SmtpPassword is not configured.");
        }

        using var client = new SmtpClient(_settings.SmtpHost, _settings.SmtpPort)
        {
            EnableSsl = _settings.EnableSsl,
            Credentials = new NetworkCredential(_settings.SmtpUsername, _settings.SmtpPassword),
        };

        using var message = new MailMessage
        {
            From = new MailAddress(_settings.FromEmail, _settings.FromName),
            Subject = subject,
            Body = body,
            IsBodyHtml = false,
        };

        foreach (var recipient in _notifications.Recipients)
        {
            message.To.Add(recipient);
        }

        await client.SendMailAsync(message, ct);
    }
}
