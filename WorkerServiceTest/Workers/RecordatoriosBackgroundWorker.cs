using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkerServiceTest.Entities;
using WorkerServiceTest.Services.Interface;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace WorkerServiceTest.Workers;

public class RecordatoriosBackgroundWorker : BackgroundService
{
    private readonly ILogger<RecordatoriosBackgroundWorker> _logger;
    private readonly IRecordatorioRepository _repository;
    private readonly IGenIA _aiService;
    private readonly IMailService _notificacionService;
    private readonly MailSettings _settings;

    public RecordatoriosBackgroundWorker(
        ILogger<RecordatoriosBackgroundWorker> logger,
        IRecordatorioRepository repository,
        IGenIA aiService,
        IMailService notificacionService,
        IOptions<MailSettings> options)
    {
        _logger = logger;
        _repository = repository;
        _aiService = aiService;
        _notificacionService = notificacionService;
        _settings = options.Value;

    }

   protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Servicio de Recordatorios en ejecución periódica (Mecanismo BackgroundService).");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogInformation("=== Iniciando ciclo de procesamiento periódico ===");
                //Trae los recordatorios
                var vencidosEnumerable = await _repository.GetRecordatoriosVencidosAsync();
                var vencidos = vencidosEnumerable.ToList();

                var proximosEnumerable = await _repository.GetRecordatoriosProximosAsync(7); // Próxima semana
                var proximos = proximosEnumerable.ToList();

                // Unificamos las listas evitando duplicados por ID
                var todosLosPendientes = vencidos.Union(proximos).DistinctBy(r => r.Id).ToList();
                _logger.LogInformation("[LINQ] Registros detectados a evaluar: {Cant}", todosLosPendientes.Count);

                var invalidos = todosLosPendientes
                    .Where(r => !TieneDatosSuficientes(r, out _))
                    .ToList();

                foreach (var invalido in invalidos)
                {
                    TieneDatosSuficientes(invalido, out var motivo);
                    _logger.LogWarning("Recordatorio ID {Id} marcado como Fallido por datos insuficientes: {Motivo}",
                        invalido.Id, motivo);
                    await _repository.ActualizarEstadoAsync(invalido.Id, EstadoRecordatorio.Fallido);
                }

                var recordatoriosValidos = todosLosPendientes.Except(invalidos).ToList();
                if (!recordatoriosValidos.Any())
                {
                    _logger.LogInformation("No hay recordatorios válidos para procesar en este ciclo.");
                    _logger.LogInformation("==================================================");
                    await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                    continue;
                }

                var resultadosLote = await _aiService.AnalizarRecordatoriosPorLoteAsync(recordatoriosValidos);

                foreach (var recordatorio in recordatoriosValidos)
                {
                    _logger.LogInformation("--------------------------------------------------");
                    _logger.LogInformation("Procesando ID {Id}: '{Tipo}'", recordatorio.Id, recordatorio.TipoVencimiento);

                    recordatorio.Estado = EstadoRecordatorio.Procesando;

                    if (recordatorio.FechaVencimiento.Date <= DateTime.Today && recordatorio.Prioridad == PrioridadRecordatorio.Alta)
                    {
                        var colisiones = await _repository.GetRecordatoriosPorFechaYTipoAsync(recordatorio.FechaVencimiento, recordatorio.TipoVencimiento);
                        if (colisiones.Count() > 1)
                        {
                            _logger.LogWarning("[Alerta Crítica] Múltiples vencimientos idénticos detectados para esta fecha.");
                        }
                    }

                    if (!resultadosLote.TryGetValue(recordatorio.Id, out var resultadoIa))
                    {
                        _logger.LogWarning("No se encontró resultado IA para el recordatorio ID {Id}. Marcado como Fallido.", recordatorio.Id);
                        await _repository.ActualizarEstadoAsync(recordatorio.Id, EstadoRecordatorio.Fallido);
                        continue;
                    }

                    _logger.LogInformation("[IA Mensaje Sugerido]:\n{Msg}", resultadoIa.TextoSugerido.Trim());

                    if (recordatorio.Prioridad != resultadoIa.UrgenciaClasificada)
                    {
                        _logger.LogInformation("[IA Clasificación]: Prioridad actualizada de {Antes} a {Ahora}",
                            recordatorio.Prioridad, resultadoIa.UrgenciaClasificada);
                        recordatorio.Prioridad = resultadoIa.UrgenciaClasificada;
                    }

                    _logger.LogInformation("Despachando canales de comunicación...");

                    bool emailOk = await _notificacionService.EnviarEmailAsync(
                        _settings.ClientTest,
                        $"[Alerta Urgente] Vencimiento de {recordatorio.TipoVencimiento}",
                        resultadoIa.TextoSugerido
                    );

                    bool pushOk = await _notificacionService.EnviarPushFirebaseAsync(
                        recordatorio.ConsorcioId,
                        $"Vencimiento Próximo: {recordatorio.TipoVencimiento}",
                        $"Recordatorio ID {recordatorio.Id} requiere atención."
                    );

                    if (pushOk && emailOk)
                    {
                        await _repository.ActualizarEstadoAsync(recordatorio.Id, EstadoRecordatorio.Notificado);
                        _logger.LogInformation("Email enviado y notificación enviada con éxito.");
                    }
                    else
                    {
                        await _repository.ActualizarEstadoAsync(recordatorio.Id, EstadoRecordatorio.Fallido);
                        _logger.LogInformation("Email o notificación fallida. Recordatorio marcado como Fallido.");
                    }
                }

                _logger.LogInformation("==================================================");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error imprevisto en el bucle periódico.");
            }

            _logger.LogInformation("Esperando intervalo para el siguiente control...");
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    private bool TieneDatosSuficientes(Recordatorio recordatorio, out string motivo)
    {
        if (recordatorio.Id <= 0)
        {
            motivo = "Id inválido.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(recordatorio.TipoVencimiento))
        {
            motivo = "Tipo de vencimiento vacío.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(recordatorio.Descripcion))
        {
            motivo = "Descripción vacía.";
            return false;
        }

        if (recordatorio.ConsorcioId <= 0)
        {
            motivo = "ConsorcioId inválido.";
            return false;
        }

        if (recordatorio.FechaVencimiento == default)
        {
            motivo = "Fecha de vencimiento no válida.";
            return false;
        }

        motivo = string.Empty;
        return true;
    }
}
