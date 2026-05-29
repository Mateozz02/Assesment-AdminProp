using System.Text.Json;
using WorkerServiceTest.Entities;
using WorkerServiceTest.Services.Interface;
using GeminiDotnet;
using GeminiDotnet.V1;
using Google.GenAI.Types;
using Microsoft.Extensions.AI;

namespace WorkerServiceTest.Services.Action;

public class GenIAService : IGenIA
{
    private readonly ILogger<GenIAService> _logger;
    private readonly IChatClient _chatClient;
    private readonly GeminiSettings _geminiSettings;
    private record RespuestaIaItem(int Id, string TextoSugerido, string UrgenciaClasificada);
    public GenIAService(ILogger<GenIAService> logger, IChatClient chatClient, GeminiSettings geminiSettings)
    {
        _logger = logger;
        _chatClient = chatClient;
        _geminiSettings = geminiSettings;
    }
    public async Task<Dictionary<int, ResultadoGenText>> AnalizarRecordatoriosPorLoteAsync(IEnumerable<Recordatorio> recordatorios)
    {
        var resultado = new Dictionary<int, ResultadoGenText>();
        var recordatoriosList = recordatorios.ToList();

        if (!recordatoriosList.Any())
        {
            return resultado;
        }

        _logger.LogInformation("Procesando lote de {Cantidad} recordatorios", recordatoriosList.Count);

        // Procesar en mini-lotes de máximo 5 recordatorios para evitar problemas con la longitud del prompt y mejorar la calidad de las respuestas
        const int tamanhoMinilote = 5;
        var minilotes = recordatoriosList
            .Select((r, i) => new { r, i })
            .GroupBy(x => x.i / tamanhoMinilote)
            .Select(g => g.Select(x => x.r).ToList())
            .ToList();

        _logger.LogInformation("Dividido en {CantidadMinilotes} mini-lotes", minilotes.Count);

        foreach (var minilote in minilotes)
        {
            await ProcesarMiniloteAsync(minilote, resultado);
        }

        return resultado;
    }
#region Métodos Privados

    private async Task ProcesarMiniloteAsync(List<Recordatorio> minilote, Dictionary<int, ResultadoGenText> resultado)
    {
        // Construir JSON compacto sin indentación para reducir tamaño
        var recordatoriosJson = JsonSerializer.Serialize(
            minilote.Select(r => new
            {
                id = r.Id,
                tipo = r.TipoVencimiento,
                desc = r.Descripcion.Length > 50 ? r.Descripcion.Substring(0, 50) : r.Descripcion,
                fecha = r.FechaVencimiento.ToString("dd/MM"),
                pri = r.Prioridad.ToString()
            })
        );

        var prompt = 
            "Eres un asistente de IA especializado en la gestión de recordatorios.\n" +
            "Analiza estos recordatorios de mantenimiento predial.\n" +
            "Responde SOLO con un JSON array.\n" +
            "Cada item debe tener: id (número), TextoSugerido (mensaje claro y amable), UrgenciaClasificada (Baja|Media|Alta).\n" +
            "El texto debe ser similar a: \"El seguro del ascensor del Consorcio 101 vence en 5 días. Se recomienda contactar al proveedor para evitar riesgos de no cobertura.\"\n" +
            "No añadas nada más fuera del JSON.\n" +
            "Datos:\n" +
            recordatoriosJson;

        try
        {
            var opciones = new ChatOptions
            {
                ModelId = _geminiSettings.Model,
                Temperature = _geminiSettings.Temperature,
                MaxOutputTokens = _geminiSettings.MaxTokens
            };

            var response = await _chatClient.GetResponseAsync(prompt, opciones);

            string rawText = response.Messages.FirstOrDefault()?.Text ?? "[]";

            string jsonResult = ExtractJsonArray(rawText) ?? rawText;

            _logger.LogDebug("JSON recibido del mini-lote: {JsonResult}", jsonResult);

            var opcionesJson = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var items = JsonSerializer.Deserialize<List<RespuestaIaItem>>(jsonResult, opcionesJson) ?? [];

            foreach (var item in items)
            {
                if (Enum.TryParse<PrioridadRecordatorio>(item.UrgenciaClasificada, ignoreCase: true, out var prioridad))
                {
                    resultado[item.Id] = new ResultadoGenText
                    {
                        TextoSugerido = item.TextoSugerido,
                        UrgenciaClasificada = prioridad
                    };
                }
                else
                {
                    var rec = minilote.FirstOrDefault(r => r.Id == item.Id);
                    resultado[item.Id] = ObtenerFallback(rec, $"Urgencia no reconocida: {item.UrgenciaClasificada}");
                }
            }

            _logger.LogInformation("Mini-lote procesado. Exitosos: {Exitosos}", minilote.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en mini-lote. Usando fallbacks.");
            foreach (var rec in minilote)
            {
                resultado[rec.Id] = ObtenerFallback(rec, $"Error: {ex.Message}");
            }
        }
    }

    private string? ExtractJsonArray(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        int start = input.IndexOf('[');
        int end = input.LastIndexOf(']');

        if (start >= 0 && end > start)
        {
            string extracted = input[start..(end + 1)];
            
            // Intentar validar que sea JSON válido
            try
            {
                JsonDocument.Parse(extracted);
                return extracted;
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "JSON extraído no es válido. Input: {Input}", extracted);
                return null;
            }
        }

        return null;
    }
        private ResultadoGenText ObtenerFallback(Recordatorio? recordatorio, string motivo)
        {
            string tipo = recordatorio?.TipoVencimiento ?? "Vencimiento General";
            string fecha = recordatorio != null ? recordatorio.FechaVencimiento.ToString("dd/MM/yyyy") : "N/D";
            int consorcio = recordatorio?.ConsorcioId ?? 0;

            return new ResultadoGenText
            {
                TextoSugerido = $"[Aviso Automático - Fallback por: {motivo}] Recordatorio de vencimiento para {tipo} en el Consorcio {consorcio}. Opera el día {fecha}.",
                UrgenciaClasificada = recordatorio?.Prioridad ?? PrioridadRecordatorio.Media // Mantiene la original si existe
            };
        }
#endregion
}
