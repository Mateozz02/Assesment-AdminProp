namespace WorkerServiceTest.Entities;

public class MailSettings
{
    public string From { get; set; } = "noreply@adminprop.local";
    public SmtpSettings Smtp { get; set; } = new();
    public FirebaseSettings Firebase { get; set; } = new();
    public string ClientTest { get; set; } = "mateo151002@gmail.com";
}

public class SmtpSettings
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 25;
    public bool EnableSsl { get; set; }
    public string? User { get; set; }
    public string? Password { get; set; }
}

public class FirebaseSettings
{
    public string ProjectId { get; set; } = string.Empty;
    public ServiceAccountSettings ServiceAccount { get; set; } = new();
}

public class ServiceAccountSettings
{
    public string Type { get; set; } = string.Empty;
    public string ProjectId { get; set; } = string.Empty;
    public string PrivateKeyId { get; set; } = string.Empty;
    public string PrivateKey { get; set; } = string.Empty;
    public string ClientEmail { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string AuthUri { get; set; } = string.Empty;
    public string TokenUri { get; set; } = string.Empty;
    public string AuthProviderX509CertUrl { get; set; } = string.Empty;
    public string ClientX509CertUrl { get; set; } = string.Empty;
    public string UniverseDomain { get; set; } = string.Empty;
}