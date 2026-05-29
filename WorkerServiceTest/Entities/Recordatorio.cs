namespace WorkerServiceTest.Entities;

public class Recordatorio
{
public Recordatorio(int id, string tipoVencimiento, DateTime fechaVencimiento, string descripcion, int consorcioId, EstadoRecordatorio estado, PrioridadRecordatorio prioridad)
    {
        Id = id;
        TipoVencimiento = tipoVencimiento;
        FechaVencimiento = fechaVencimiento;
        Descripcion = descripcion;
        ConsorcioId = consorcioId;
        Estado = estado;
        Prioridad = prioridad;
    }
    public Recordatorio() { }

    public int Id { get; set; }
    public string TipoVencimiento { get; set; } = string.Empty;
    public DateTime FechaVencimiento { get; set; }
    public string Descripcion { get; set; } = string.Empty;
    public int ConsorcioId { get; set; }
    public EstadoRecordatorio Estado { get; set; }
    public PrioridadRecordatorio Prioridad { get; set; }
}
