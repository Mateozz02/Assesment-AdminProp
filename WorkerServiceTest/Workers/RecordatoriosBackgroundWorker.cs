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

                var resultadosLote = await _aiService.AnalizarRecordatoriosPorLoteAsync(todosLosPendientes);

                foreach (var recordatorio in todosLosPendientes)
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
                    if (resultadosLote.TryGetValue(recordatorio.Id, out var resultadoIa))
                    {
                        // Mapeo de datos usando las propiedades 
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
                            _logger.LogInformation("Email Enviado y Notificacion enviada con éxito");
                        }
                        else
                        {
                            await _repository.ActualizarEstadoAsync(recordatorio.Id, EstadoRecordatorio.Fallido);
                            _logger.LogInformation("Email Fallido y Notificacion Fallida");
                        }
                    }
                    else
                    {
                        _logger.LogWarning("No se encontró resultado para el recordatorio ID {Id}", recordatorio.Id);
                    }

                }

                _logger.LogInformation("==================================================");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error imprevisto en el bucle periódico.");
            }

            //Periodo de 30 seg para cada ciclo
            _logger.LogInformation("Esperando intervalo para el siguiente control...");
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
    }