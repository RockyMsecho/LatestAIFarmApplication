using System.Net;
using System.Net.Mail;

namespace FarmManagement.API.Services
{
    /// <summary>
    /// Sends mail through any SMTP server - for Outlook use smtp.office365.com (Microsoft 365)
    /// or smtp-mail.outlook.com (Outlook.com / Hotmail) on port 587 with STARTTLS.
    /// Microsoft is switching off plain password sign-in for Microsoft 365 SMTP at the end of
    /// December 2026; use the "Graph" provider (GraphEmailSender) for a long-term setup.
    /// </summary>
    public sealed class SmtpEmailSender : IEmailSender
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<SmtpEmailSender> _logger;

        public SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public string ProviderName => "Smtp";

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(_configuration["Email:SmtpHost"]) &&
            !string.IsNullOrWhiteSpace(_configuration["Email:Username"]) &&
            !string.IsNullOrWhiteSpace(_configuration["Email:Password"]);

        public async Task SendAsync(string recipient, string subject, string htmlBody, CancellationToken ct = default)
        {
            var host = _configuration["Email:SmtpHost"];
            var username = _configuration["Email:Username"];
            // Microsoft shows app passwords in groups separated by spaces; the spaces are not part of the password.
            var password = _configuration["Email:Password"]?.Replace(" ", "");
            // Outlook only accepts mail whose From address is the signed-in mailbox (or an alias of it).
            var from = string.IsNullOrWhiteSpace(_configuration["Email:From"]) ? username : _configuration["Email:From"];
            var displayName = _configuration["Email:DisplayName"];

            if (!int.TryParse(_configuration["Email:SmtpPort"], out var port)) port = 587;

            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "Email is not set up. Fill in Email:SmtpHost, Email:Username and Email:Password (see EMAIL-OUTLOOK-SETUP.md).");
            }

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = true, // STARTTLS on port 587
                Credentials = new NetworkCredential(username, password),
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 20_000
            };

            try
            {
                using var message = new MailMessage
                {
                    From = string.IsNullOrWhiteSpace(displayName) ? new MailAddress(from!) : new MailAddress(from!, displayName),
                    Subject = subject,
                    Body = htmlBody,
                    IsBodyHtml = true,
                    SubjectEncoding = System.Text.Encoding.UTF8,
                    BodyEncoding = System.Text.Encoding.UTF8
                };
                message.To.Add(recipient);

                await client.SendMailAsync(message, ct);
                _logger.LogInformation("Email sent through SMTP ({Host}).", host);
            }
            catch (SmtpException ex)
            {
                _logger.LogError(ex, "SMTP send failed.");
                throw new InvalidOperationException(Explain(ex), ex);
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException("The From or recipient email address is not valid.", ex);
            }
        }

        private static string Explain(SmtpException ex)
        {
            var text = $"{ex.Message} {ex.InnerException?.Message}";

            if (text.Contains("5.7.30"))
                return "Microsoft no longer accepts password sign-in for this mailbox (error 5.7.30). Set Email:Provider to \"Graph\" (see EMAIL-OUTLOOK-SETUP.md).";
            if (text.Contains("5.7.139") || text.Contains("5.7.57") || text.Contains("535") || text.Contains("5.7.3"))
                return "Outlook refused the sign-in. For a personal Outlook.com account use an app password (needs 2-step verification). For Microsoft 365, ask your admin to enable SMTP AUTH for this mailbox.";
            if (text.Contains("5.7.60") || text.Contains("5.2.252"))
                return "Outlook rejected the From address. Email:From must be the signed-in mailbox (or one of its aliases).";
            if (text.Contains("timed out", StringComparison.OrdinalIgnoreCase) || ex.StatusCode == SmtpStatusCode.GeneralFailure)
                return "Could not reach the mail server. Check Email:SmtpHost / Email:SmtpPort (587) and that your network allows outbound SMTP.";

            return $"The mail server refused the message: {ex.Message}";
        }
    }
}
