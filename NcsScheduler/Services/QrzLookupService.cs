using System.Xml.Linq;
using Microsoft.Extensions.Options;

namespace NcsScheduler.Services;

/// <summary>
/// Callsign lookup against the QRZ.com XML interface.
/// Spec: https://www.qrz.com/docs/xml/current_xml.html
/// Registered as a singleton so the QRZ session key is reused until QRZ rejects it.
/// </summary>
public class QrzLookupService : ICallsignLookupService
{
    public const string HttpClientName = "Qrz";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly QrzSettings _settings;
    private readonly ILogger<QrzLookupService> _logger;
    private readonly SemaphoreSlim _loginLock = new(1, 1);
    private string? _sessionKey;

    public QrzLookupService(
        IHttpClientFactory httpClientFactory,
        IOptions<QrzSettings> settings,
        ILogger<QrzLookupService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_settings.Username) &&
        !string.IsNullOrWhiteSpace(_settings.Password);

    public async Task<CallsignLookupResult> LookupAsync(string callsign, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            return new CallsignLookupResult(false, Message: "QRZ lookup is not configured.");

        try
        {
            // One retry: a cached session key may have expired.
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var key = await GetSessionKeyAsync(forceLogin: attempt > 0, cancellationToken);
                if (key is null)
                    return new CallsignLookupResult(false, Message: "QRZ login failed. Check the QRZ credentials.");

                var doc = await GetXmlAsync($"s={Uri.EscapeDataString(key)}&callsign={Uri.EscapeDataString(callsign)}", cancellationToken);
                var session = Element(doc.Root, "Session");
                var error = Value(session, "Error");
                var record = Element(doc.Root, "Callsign");

                if (record is not null)
                {
                    var first = Value(record, "fname");
                    var last = Value(record, "name");
                    var name = string.Join(" ", new[] { first, last }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    return new CallsignLookupResult(
                        true,
                        Callsign: Value(record, "call") ?? callsign,
                        Name: string.IsNullOrWhiteSpace(name) ? null : name,
                        Email: Value(record, "email"));
                }

                if (error is not null && error.StartsWith("Not found", StringComparison.OrdinalIgnoreCase))
                    return new CallsignLookupResult(false, Message: $"{callsign} was not found on QRZ.");

                // No session key in the reply means the session is no longer valid: log in again.
                if (Value(session, "Key") is null && attempt == 0)
                {
                    _logger.LogInformation("QRZ session rejected ({Error}); logging in again.", error);
                    continue;
                }

                _logger.LogWarning("QRZ lookup for {Callsign} returned error: {Error}", callsign, error);
                return new CallsignLookupResult(false, Message: error ?? "QRZ returned no data.");
            }

            return new CallsignLookupResult(false, Message: "QRZ session could not be established.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Xml.XmlException)
        {
            _logger.LogWarning(ex, "QRZ lookup for {Callsign} failed.", callsign);
            return new CallsignLookupResult(false, Message: "QRZ could not be reached. Try again later.");
        }
    }

    private async Task<string?> GetSessionKeyAsync(bool forceLogin, CancellationToken cancellationToken)
    {
        if (!forceLogin && _sessionKey is not null) return _sessionKey;

        await _loginLock.WaitAsync(cancellationToken);
        try
        {
            if (!forceLogin && _sessionKey is not null) return _sessionKey;

            var doc = await GetXmlAsync(
                $"username={Uri.EscapeDataString(_settings.Username)}" +
                $"&password={Uri.EscapeDataString(_settings.Password)}" +
                $"&agent={Uri.EscapeDataString(_settings.Agent)}",
                cancellationToken);

            var session = Element(doc.Root, "Session");
            _sessionKey = Value(session, "Key");

            if (_sessionKey is null)
                _logger.LogWarning("QRZ login failed: {Error}", Value(session, "Error"));
            else if (Value(session, "SubExp") is { } subExp &&
                     subExp.StartsWith("non-subscriber", StringComparison.OrdinalIgnoreCase))
                _logger.LogWarning("QRZ account has no XML subscription; email addresses will not be returned.");

            return _sessionKey;
        }
        finally
        {
            _loginLock.Release();
        }
    }

    private async Task<XDocument> GetXmlAsync(string query, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var response = await client.GetAsync($"{_settings.BaseUrl}?{query}", cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken);
    }

    // QRZ uses an XML namespace; match on local names so namespace changes do not break parsing.
    private static XElement? Element(XElement? parent, string localName) =>
        parent?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase));

    private static string? Value(XElement? parent, string localName)
    {
        var v = Element(parent, localName)?.Value.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }
}
