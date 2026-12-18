namespace NcsScheduler.Services;

/// <summary>
/// QRZ.com XML Logbook Data credentials, bound from the "Qrz" section.
/// Do not commit credentials: use user-secrets in development and
/// Qrz__Username / Qrz__Password environment variables in production.
/// </summary>
public class QrzSettings
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";

    /// <summary>Agent identifier sent to QRZ with each login.</summary>
    public string Agent { get; set; } = "NcsScheduler";

    public string BaseUrl { get; set; } = "https://xmldata.qrz.com/xml/current/";
}
