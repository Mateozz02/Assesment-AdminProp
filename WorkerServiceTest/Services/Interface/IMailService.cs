namespace WorkerServiceTest.Services.Interface;

public interface IMailService
{
    Task<bool> EnviarEmailAsync(string destinatario, string asunto, string mensajeBody);
    Task<bool> EnviarPushFirebaseAsync(int consorcioId, string titulo, string mensajeBody);
}
