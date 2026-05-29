using WorkerServiceTest.Entities;
using WorkerServiceTest.Services.Interface;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace WorkerServiceTest.Services.Action;

public class MailService : IMailService
{
    private readonly MailSettings _settings;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<MailService> _logger;
    public MailService(IOptions<MailSettings> options, IHttpClientFactory httpClientFactory, ILogger<MailService> logger)
    {
        _settings = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<bool> EnviarEmailAsync(string destinatario, string asunto, string mensajeBody)
    {
        try
        {
            var remitente = string.IsNullOrWhiteSpace(_settings.From)
                ? "noreply@adminprop.local"
                : _settings.From;

            using var mensaje = new MailMessage(remitente, destinatario, asunto, mensajeBody)
            {
                IsBodyHtml = false
            };

            using var cliente = CrearClienteSmtp();
            await cliente.SendMailAsync(mensaje);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al enviar email a {Destino}", destinatario);
            return false;
        }
    }

   public async Task<bool> EnviarPushFirebaseAsync(int consorcioId, string titulo, string mensajeBody)
{
    try
    {
        var accessToken = await ObtenerAccessTokenAsync();

        var cliente = _httpClientFactory.CreateClient("Firebase");
        cliente.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);

        var projectId = _settings.Firebase.ProjectId;
        var topic = $"consorcio_{consorcioId}";

        var payload = new
        {
            message = new
            {
                topic,
                notification = new { title = titulo, body = mensajeBody },
                data = new Dictionary<string, string>
                {
                    { "consorcioId", consorcioId.ToString() },
                    { "timestamp", DateTime.UtcNow.ToString("o") }
                }
            }
        };

        var contenido = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json"
        );

        var response = await cliente.PostAsync(
            $"v1/projects/{projectId}/messages:send",
            contenido
        );

        return response.IsSuccessStatusCode;
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Error enviando push Firebase para consorcio {Id}", consorcioId);
        return false;
    }
}

    #region Métodos Privados
    private async Task<string> ObtenerAccessTokenAsync()
    {
        var sa = _settings.Firebase.ServiceAccount;

        
        var serviceAccountJson = JsonSerializer.Serialize(new
        {
            type             = sa.Type,
            project_id       = sa.ProjectId,
            private_key_id   = sa.PrivateKeyId,
            private_key      = sa.PrivateKey,
            client_email     = sa.ClientEmail,
            client_id        = sa.ClientId,
            auth_uri         = sa.AuthUri,
            token_uri        = sa.TokenUri
        });

        var credential = GoogleCredential
            .FromJson(serviceAccountJson)
            .CreateScoped("https://www.googleapis.com/auth/firebase.messaging");

        var token = await credential.UnderlyingCredential
            .GetAccessTokenForRequestAsync();

        return token;
    }
    private SmtpClient CrearClienteSmtp()
    {
        var host = string.IsNullOrWhiteSpace(_settings.Smtp.Host) ? "localhost" : _settings.Smtp.Host;
        var port = _settings.Smtp.Port <= 0 ? 25 : _settings.Smtp.Port;
        var cliente = new SmtpClient(host, port)
        {
            EnableSsl = _settings.Smtp.EnableSsl
        };

        if (!string.IsNullOrWhiteSpace(_settings.Smtp.User) && !string.IsNullOrWhiteSpace(_settings.Smtp.Password))
        {
            cliente.Credentials = new NetworkCredential(_settings.Smtp.User, _settings.Smtp.Password);
        }
        else
        {
            cliente.UseDefaultCredentials = true;
        }

        return cliente;
    }

    #endregion
}
