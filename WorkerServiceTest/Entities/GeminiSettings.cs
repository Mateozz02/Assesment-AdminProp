namespace WorkerServiceTest.Entities;

public class GeminiSettings
{
    public string ApiKey { get; set; } = string.Empty;
    public float Temperature { get; set; }
    public int MaxTokens { get; set; }
    public string Model { get; set; } = string.Empty;
}