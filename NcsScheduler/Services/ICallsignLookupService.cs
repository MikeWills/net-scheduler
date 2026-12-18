namespace NcsScheduler.Services;

/// <summary>
/// Looks up amateur radio callsign details from an external provider (currently QRZ.com).
/// </summary>
public interface ICallsignLookupService
{
    /// <summary>True when the provider has the credentials it needs.</summary>
    bool IsConfigured { get; }

    Task<CallsignLookupResult> LookupAsync(string callsign, CancellationToken cancellationToken = default);
}

public record CallsignLookupResult(
    bool Found,
    string? Callsign = null,
    string? Name = null,
    string? Email = null,
    string? Message = null);
