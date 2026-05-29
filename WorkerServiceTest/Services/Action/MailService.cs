using WorkerServiceTest.Entities;
using WorkerServiceTest.Services.Interface;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace WorkerServiceTest.Services.Action;

public class MailService : IMailService
{
    private const int MaxRetryAttempts = 3;
    private readonly MailSettings _settings;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<MailService> _logger;

    public MailService(IOptions<MailSettings> options, IHttpClientFactory httpClientFactory, ILogger<MailService> logger)
    {
        _settings = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public Task<bool> EnviarEmailAsync(string destinatario, string asunto, string mensajeBody)
    {
        if (!ValidarEmailRequest(destinatario, asunto, mensajeBody, out var motivo))
        {
            _logger.LogWarning("Solicitud de email inválida: {Motivo}", motivo);
            return Task.FromResult(false);
        }

        return ExecuteWithRetryAsync(() => EnviarEmailInternoAsync(destinatario, asunto, mensajeBody), "EnviarEmailAsync");
    }

    public Task<bool> EnviarPushFirebaseAsync(int consorcioId, string titulo, string mensajeBody)
    {
        if (!ValidarPushRequest(consorcioId, titulo, mensajeBody, out var motivo))
        {
            _logger.LogWarning("Solicitud de push inválida: {Motivo}", motivo);
            return Task.FromResult(false);
        }

        if (!ValidarFirebaseConfiguration(out motivo))
        {
            _logger.LogWarning("Configuración Firebase inválida: {Motivo}", motivo);
            return Task.FromResult(false);
        }

        return ExecuteWithRetryAsync(() => EnviarPushFirebaseInternoAsync(consorcioId, titulo, mensajeBody), "EnviarPushFirebaseAsync");
    }

    private async Task<bool> EnviarEmailInternoAsync(string destinatario, string asunto, string mensajeBody)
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
            throw;
        }
    }

    private async Task<bool> EnviarPushFirebaseInternoAsync(int consorcioId, string titulo, string mensajeBody)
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

        using var contenido = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json"
        );

        var response = await cliente.PostAsync(
            $"v1/projects/{projectId}/messages:send",
            contenido
        );

        if (response.IsSuccessStatusCode)
        {
            return true;
        }

        var body = await response.Content.ReadAsStringAsync();
        _logger.LogWarning("Push Firebase fallido para consorcio {ConsorcioId}. Status: {Status}. Body: {Body}",
            consorcioId, response.StatusCode, body);

        if (EsCodigoTransitorio(response.StatusCode))
        {
            throw new HttpRequestException($"Push Firebase temporal fallido con status {response.StatusCode}");
        }

        return false;
    }

    private async Task<bool> ExecuteWithRetryAsync(Func<Task<bool>> action, string operation)
    {
        AsyncRetryPolicy<bool> retryPolicy = Policy<bool>
            .Handle<Exception>()
            .WaitAndRetryAsync(
                retryCount: MaxRetryAttempts - 1,
                sleepDurationProvider: retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
                onRetry: (outcome, timespan, retryAttempt, context) =>
                {
                    if (outcome.Exception is not null)
                    {
                        _logger.LogWarning(outcome.Exception, "{Operacion} falló en el intento {Intento}. Reintentando en {Segundos}s.",
                            operation, retryAttempt, timespan.TotalSeconds);
                    }
                    else
                    {
                        _logger.LogWarning("{Operacion} falló en el intento {Intento}. Reintentando en {Segundos}s.",
                            operation, retryAttempt, timespan.TotalSeconds);
                    }
                });

        try
        {
            return await retryPolicy.ExecuteAsync(action);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "{Operacion} falló después de {MaxIntentos} intentos.", operation, MaxRetryAttempts);
            return false;
        }
    }

    #region Métodos Privados

    private bool ValidarEmailRequest(string destinatario, string asunto, string mensajeBody, out string motivo)
    {
        if (string.IsNullOrWhiteSpace(destinatario))
        {
            motivo = "Destinatario vacío.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(asunto))
        {
            motivo = "Asunto vacío.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(mensajeBody))
        {
            motivo = "Mensaje vacío.";
            return false;
        }

        motivo = string.Empty;
        return true;
    }

    private bool ValidarPushRequest(int consorcioId, string titulo, string mensajeBody, out string motivo)
    {
        if (consorcioId <= 0)
        {
            motivo = "ConsorcioId inválido.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(titulo))
        {
            motivo = "Título de push vacío.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(mensajeBody))
        {
            motivo = "Mensaje de push vacío.";
            return false;
        }

        motivo = string.Empty;
        return true;
    }

    private bool ValidarFirebaseConfiguration(out string motivo)
    {
        if (string.IsNullOrWhiteSpace(_settings.Firebase.ProjectId))
        {
            motivo = "ProjectId de Firebase no está configurado.";
            return false;
        }

        var sa = _settings.Firebase.ServiceAccount;
        if (string.IsNullOrWhiteSpace(sa.Type) ||
            string.IsNullOrWhiteSpace(sa.ProjectId) ||
            string.IsNullOrWhiteSpace(sa.PrivateKey) ||
            string.IsNullOrWhiteSpace(sa.ClientEmail) ||
            string.IsNullOrWhiteSpace(sa.ClientId) ||
            string.IsNullOrWhiteSpace(sa.AuthUri) ||
            string.IsNullOrWhiteSpace(sa.TokenUri))
        {
            motivo = "Credenciales de service account incompletas.";
            return false;
        }

        motivo = string.Empty;
        return true;
    }

    private async Task<string> ObtenerAccessTokenAsync()
    {
        var sa = _settings.Firebase.ServiceAccount;

        if (!ValidarFirebaseConfiguration(out var invalidReason))
        {
            throw new InvalidOperationException($"Configuración Firebase inválida: {invalidReason}");
        }

        var serviceAccountJson = JsonSerializer.Serialize(new
        {
            type = sa.Type,
            project_id = sa.ProjectId,
            private_key_id = sa.PrivateKeyId,
            private_key = sa.PrivateKey,
            client_email = sa.ClientEmail,
            client_id = sa.ClientId,
            auth_uri = sa.AuthUri,
            token_uri = sa.TokenUri,
            auth_provider_x509_cert_url = sa.AuthProviderX509CertUrl,
            client_x509_cert_url = sa.ClientX509CertUrl,
            universe_domain = sa.UniverseDomain
        });

        var credential = GoogleCredential
            .FromJson(serviceAccountJson)
            .CreateScoped("https://www.googleapis.com/auth/firebase.messaging");

        var token = await credential.UnderlyingCredential
            .GetAccessTokenForRequestAsync();

        return token;
    }

    private static bool EsCodigoTransitorio(HttpStatusCode statusCode)
    {
        return statusCode == HttpStatusCode.RequestTimeout ||
               statusCode == (HttpStatusCode)429 ||
               statusCode == HttpStatusCode.InternalServerError ||
               statusCode == HttpStatusCode.BadGateway ||
               statusCode == HttpStatusCode.ServiceUnavailable ||
               statusCode == HttpStatusCode.GatewayTimeout;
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
