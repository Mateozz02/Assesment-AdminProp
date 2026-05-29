using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WorkerServiceTest.Entities;
using WorkerServiceTest.Services.Interface;
using Microsoft.Extensions.Logging;

namespace WorkerServiceTest.Services.Action;

public class RecordatorioRepository : IRecordatorioRepository
{
    private readonly ILogger<RecordatorioRepository> _logger;

    public RecordatorioRepository(ILogger<RecordatorioRepository> logger)
    {
        _logger = logger;
    }

    public Task<IEnumerable<Recordatorio>> GetRecordatoriosVencidosAsync()
    {
        try
        {
            _logger.LogInformation("Obteniendo recordatorios vencidos...");
            var now = DateTime.Now;
            var result = DataRecordatorio
            .Where(
                r => r.FechaVencimiento < now && 
                r.Estado != EstadoRecordatorio.Notificado)
            .AsEnumerable();
            _logger.LogInformation($"Se encontraron {result.Count()} recordatorios vencidos.");
            return Task.FromResult(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al obtener recordatorios vencidos.");
            throw;
        }
    }

    public Task<IEnumerable<Recordatorio>> GetRecordatoriosProximosAsync(int dias)
    {
        try
        {
            _logger.LogInformation($"Obteniendo recordatorios próximos en los próximos {dias} días...");
            var now = DateTime.Now;
            var futureDate = now.AddDays(dias);
            var result = DataRecordatorio
            .Where(
                r => r.FechaVencimiento >= now &&
                r.FechaVencimiento <= futureDate &&
                r.Estado != EstadoRecordatorio.Notificado)
            .AsEnumerable();


            _logger.LogInformation($"Se encontraron {result.Count()} recordatorios próximos.");
            return Task.FromResult(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al obtener recordatorios próximos.");
            throw;
        }
    }

    public Task<IEnumerable<Recordatorio>> GetRecordatoriosPorFechaYTipoAsync(DateTime fecha, string tipo)
    {
        try
        {
            _logger.LogInformation($"Obteniendo recordatorios por fecha y tipo...");
            
            var result = DataRecordatorio
            .Where(r => r.FechaVencimiento.Date == fecha.Date &&
                string.Equals(r.TipoVencimiento, tipo, StringComparison.OrdinalIgnoreCase) && 
                r.Estado != EstadoRecordatorio.Notificado)
            .AsEnumerable();
            _logger.LogInformation($"Se encontraron {result.Count()} recordatorios.");
            return Task.FromResult(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al obtener recordatorios por fecha y tipo.");
            throw;
        }
    }
    public async Task ActualizarEstadoAsync(int id, EstadoRecordatorio nuevoEstado)
    {
        var recordatorio = DataRecordatorio.FirstOrDefault(r => r.Id == id);
        
        if (recordatorio != null)
        {
            recordatorio.Estado = nuevoEstado;
            _logger.LogInformation("[Persistencia DB Mock]: Estado del Recordatorio ID {Id} actualizado físicamente a '{Estado}'.", id, nuevoEstado);
        }
        else
        {
            _logger.LogWarning("[Persistencia DB Mock]: No se encontró el Recordatorio con ID {Id} para actualizar.", id);
        }
    }

    //Simulacion de datos, aquellos con fechas negativas son vencidos y los positivos proximos.
    private readonly List<Recordatorio> DataRecordatorio = [
    new(1, "Seguro", DateTime.Now.AddDays(5), "Renovación seguro obligatorio contra incendios", 101, EstadoRecordatorio.Fallido, PrioridadRecordatorio.Alta),
    new(8, "Electricidad", DateTime.Now.AddDays(-12), "Certificación de puesta a tierra de la instalación eléctrica", 105, EstadoRecordatorio.Pendiente, PrioridadRecordatorio.Alta),
    new(11, "Portón Garaje", DateTime.Now.AddDays(-2), "Service preventivo del motor del portón automático", 104, EstadoRecordatorio.Fallido, PrioridadRecordatorio.Media),
    new(12, "Auditoría", DateTime.Now.AddDays(20), "Auditoría contable del cierre de ejercicio", 101, EstadoRecordatorio.Pendiente, PrioridadRecordatorio.Media)
    ];
}