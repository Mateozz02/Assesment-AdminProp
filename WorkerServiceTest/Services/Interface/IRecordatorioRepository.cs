using WorkerServiceTest.Entities;

namespace WorkerServiceTest.Services.Interface;

public interface IRecordatorioRepository
{
    Task<IEnumerable<Recordatorio>> GetRecordatoriosVencidosAsync();
    Task<IEnumerable<Recordatorio>> GetRecordatoriosProximosAsync(int dias);
    Task<IEnumerable<Recordatorio>> GetRecordatoriosPorFechaYTipoAsync(DateTime fecha, string tipo);
    Task ActualizarEstadoAsync(int id, EstadoRecordatorio nuevoEstado);
}
