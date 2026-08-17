using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Serilog;

namespace Application.Emails
{
    public interface IEmailDispatcher
    {
        /// <summary>Puts a composed message on the wire.</summary>
        Task SendAsync(MimeMessage message, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// The SMTP transport, separated from the composition in <see cref="EmailManager"/>.
    /// </summary>
    /// <remarks>
    /// The split exists so message composition can be tested without a mail server: what goes in
    /// an email - the subject, the link, the escaping of the token inside it - is logic worth
    /// asserting, and it was previously unreachable behind a socket connection. It also leaves
    /// one place to swap for a provider API later without touching a single template.
    /// </remarks>
    public class SmtpEmailDispatcher : IEmailDispatcher
    {
        private const int DefaultPort = 25;

        private readonly IConfiguration _configuration;

        public SmtpEmailDispatcher(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task SendAsync(MimeMessage message, CancellationToken cancellationToken = default)
        {
            var host = _configuration["EmailConnection:Host"];
            var port = int.TryParse(_configuration["EmailConnection:Port"], out var configured)
                ? configured
                : DefaultPort;

            using var client = new MailKit.Net.Smtp.SmtpClient();

            await client.ConnectAsync(host, port, SocketOptions(), cancellationToken);

            // The original never authenticated even though a username sat in configuration, so
            // anything but an open relay refused the message.
            var username = _configuration["EmailConnection:Username"];
            var password = _configuration["EmailConnection:Password"];

            if (!string.IsNullOrWhiteSpace(password))
            {
                await client.AuthenticateAsync(username, password, cancellationToken);
            }

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            Log.Information("Delivered {Subject} to {To} via {Host}:{Port}",
                message.Subject, string.Join(", ", message.To.Mailboxes.Select(m => m.Address)), host, port);
        }

        /// <summary>
        /// Read from configuration rather than inferred from the port number. Keying TLS off
        /// "is this port 1025" happens to work for a local catcher and is wrong the moment
        /// anything runs on a non-standard port.
        /// </summary>
        private SecureSocketOptions SocketOptions() =>
            Enum.TryParse<SecureSocketOptions>(_configuration["EmailConnection:SecureSocketOptions"], ignoreCase: true, out var parsed)
                ? parsed
                : SecureSocketOptions.Auto;
    }
}
