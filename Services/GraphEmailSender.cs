using System.Net.Http.Headers;
using System.Text.Json;

namespace FarmManagement.API.Services
{
    /// <summary>
    /// Sends mail through Microsoft Graph with an Azure app registration (OAuth client credentials).
    /// No mailbox password is stored and it keeps working after Microsoft switches off SMTP password
    /// sign-in. Needs a Microsoft 365 / Exchange Online mailbox (not a personal Outlook.com account).
    ///
    /// Settings: Email:Graph:TenantId, ClientId, ClientSecret and Email:Graph:SenderMailbox.
    /// The app needs the "Mail.Send" APPLICATION permission with admin consent.
    /// </summary>
    public sealed class GraphEmailSender : IEmailSender
    {
        private static readonly SemaphoreSlim TokenLock = new(1, 1);
        private static string? _cachedToken;
        private static DateTime _cachedTokenExpiresUtc = DateTime.MinValue;
        private static string? _cachedTokenKey;

        private readonly IConfiguration _configuration;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<GraphEmailSender> _logger;

        public GraphEmailSender(IConfiguration configuration, IHttpClientFactory httpClientFactory, ILogger<GraphEmailSender> logger)
        {
            _configuration = configuration;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public string ProviderName => "Graph";

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(_configuration["Email:Graph:TenantId"]) &&
            !string.IsNullOrWhiteSpace(_configuration["Email:Graph:ClientId"]) &&
            !string.IsNullOrWhiteSpace(_configuration["Email:Graph:ClientSecret"]) &&
            !string.IsNullOrWhiteSpace(_configuration["Email:Graph:SenderMailbox"]);

        public async Task SendAsync(string recipient, string subject, string htmlBody, CancellationToken ct = default)
        {
            if (!IsConfigured)
            {
                throw new InvalidOperationException(
                    "Email is not set up. Fill in Email:Graph:TenantId, ClientId, ClientSecret and SenderMailbox (see EMAIL-OUTLOOK-SETUP.md).");
            }

            var sender = _configuration["Email:Graph:SenderMailbox"]!.Trim();
            var token = await GetTokenAsync(ct);

            var payload = new
            {
                message = new
                {
                    subject,
                    body = new { contentType = "HTML", content = htmlBody },
                    toRecipients = new[] { new { emailAddress = new { address = recipient } } }
                },
                saveToSentItems = true
            };

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(sender)}/sendMail")
            {
                Content = JsonContent.Create(payload)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(20);

            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                _logger.LogError(ex, "Could not reach Microsoft Graph.");
                throw new InvalidOperationException("Could not reach Microsoft Graph. Check the server's internet access.", ex);
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    _logger.LogInformation("Email sent through Microsoft Graph.");
                    return; // 202 Accepted
                }

                var body = await response.Content.ReadAsStringAsync(ct);
                _logger.LogError("Microsoft Graph sendMail failed: {Status} {Body}", (int)response.StatusCode, body);
                throw new InvalidOperationException(ExplainSendFailure((int)response.StatusCode, ReadGraphError(body)));
            }
        }

        private async Task<string> GetTokenAsync(CancellationToken ct)
        {
            var tenant = _configuration["Email:Graph:TenantId"]!.Trim();
            var clientId = _configuration["Email:Graph:ClientId"]!.Trim();
            var secret = _configuration["Email:Graph:ClientSecret"]!.Trim();
            var key = $"{tenant}|{clientId}|{secret.GetHashCode()}";

            await TokenLock.WaitAsync(ct);
            try
            {
                if (_cachedToken is not null && _cachedTokenKey == key && DateTime.UtcNow < _cachedTokenExpiresUtc)
                    return _cachedToken;

                using var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = clientId,
                    ["client_secret"] = secret,
                    ["scope"] = "https://graph.microsoft.com/.default",
                    ["grant_type"] = "client_credentials"
                });

                HttpResponseMessage response;
                try
                {
                    response = await _httpClientFactory.CreateClient()
                        .PostAsync($"https://login.microsoftonline.com/{Uri.EscapeDataString(tenant)}/oauth2/v2.0/token", form, ct);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    throw new InvalidOperationException("Could not reach Microsoft sign-in. Check the server's internet access.", ex);
                }

                using (response)
                {
                    var json = await response.Content.ReadAsStringAsync(ct);
                    if (!response.IsSuccessStatusCode)
                    {
                        _logger.LogError("Microsoft token request failed: {Status} {Body}", (int)response.StatusCode, json);
                        throw new InvalidOperationException(
                            "Microsoft rejected the app credentials. Check TenantId, ClientId and ClientSecret (the secret may have expired). " +
                            ReadTokenError(json));
                    }

                    using var doc = JsonDocument.Parse(json);
                    _cachedToken = doc.RootElement.GetProperty("access_token").GetString();
                    var seconds = doc.RootElement.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3000;
                    _cachedTokenExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, seconds - 120));
                    _cachedTokenKey = key;
                    return _cachedToken!;
                }
            }
            finally
            {
                TokenLock.Release();
            }
        }

        private static string ExplainSendFailure(int status, string detail) => status switch
        {
            401 => "Microsoft Graph rejected the app's sign-in token. Check the app credentials.",
            403 => "The app is not allowed to send as that mailbox. Add the Mail.Send APPLICATION permission, grant admin consent, and check any Application Access Policy. " + detail,
            404 => "The sender mailbox was not found. SenderMailbox must be a Microsoft 365 mailbox in this tenant (personal Outlook.com accounts cannot be used with Graph). " + detail,
            400 => "Microsoft Graph rejected the message: " + detail,
            _ => $"Microsoft Graph returned an error ({status}). {detail}"
        };

        private static string ReadGraphError(string body)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                return doc.RootElement.GetProperty("error").GetProperty("message").GetString() ?? "";
            }
            catch { return ""; }
        }

        private static string ReadTokenError(string body)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var text = doc.RootElement.GetProperty("error_description").GetString() ?? "";
                var firstLine = text.Split('\n')[0].Trim();
                return firstLine;
            }
            catch { return ""; }
        }
    }
}
