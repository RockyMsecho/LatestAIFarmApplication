namespace FarmManagement.API.Services
{
    public interface IEmailSender
    {
        /// <summary>Which provider is active ("Smtp" or "Graph") - shown by the email status endpoint.</summary>
        string ProviderName { get; }

        /// <summary>True when every setting this provider needs has been filled in.</summary>
        bool IsConfigured { get; }

        /// <summary>
        /// Sends one HTML email. Throws <see cref="InvalidOperationException"/> with a plain-English
        /// message when the provider is not configured or the mail server refuses the message.
        /// </summary>
        Task SendAsync(string recipient, string subject, string htmlBody, CancellationToken ct = default);
    }
}
