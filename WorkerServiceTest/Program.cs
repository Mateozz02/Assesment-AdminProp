using WorkerServiceTest.Entities;
using WorkerServiceTest.Services.Action;
using WorkerServiceTest.Services.Interface;
using WorkerServiceTest.Workers;
using GeminiDotnet;
using GeminiDotnet.Extensions.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<RecordatoriosBackgroundWorker>();

//IA Config
var geminiSettings = builder.Configuration
    .GetSection("GeminiAI")
    .Get<GeminiSettings>() 
    ?? throw new InvalidOperationException("La sección GeminiAI no está configurada.");

builder.Services.AddSingleton<IChatClient>(sp =>
{
    var options = new GeminiClientOptions { ApiKey = geminiSettings.ApiKey };
    var client = new GeminiClient(options);

    return client.AsChatClient();
});
builder.Services.AddSingleton(geminiSettings);

//Services
builder.Services.AddSingleton<IGenIA, GenIAService>();
builder.Services.AddSingleton<IRecordatorioRepository, RecordatorioRepository>();
builder.Services.AddSingleton<IMailService, MailService>();
builder.Services.Configure<MailSettings>(builder.Configuration.GetSection("Mail"));
builder.Services.Configure<FirebaseSettings>(
    builder.Configuration.GetSection("Firebase"));

builder.Services.AddHttpClient("Firebase", cliente =>
{
    cliente.BaseAddress = new Uri("https://fcm.googleapis.com/");
    cliente.DefaultRequestHeaders.Accept
        .Add(new MediaTypeWithQualityHeaderValue("application/json"));
});

var host = builder.Build();
host.Run();
