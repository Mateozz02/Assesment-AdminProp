using WorkerServiceTest.Entities;

namespace WorkerServiceTest.Services.Interface;

public interface IGenIA
{
    Task<Dictionary<int, ResultadoGenText>> AnalizarRecordatoriosPorLoteAsync(IEnumerable<Recordatorio> recordatorios);
}
