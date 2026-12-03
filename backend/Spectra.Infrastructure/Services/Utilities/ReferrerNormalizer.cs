namespace Spectra.Infrastructure.Services.Utilities;

public static class ReferrerNormalizer
{
    public const string DirectValue = "Direct";
    public const string UnknownValue = "Unknown";
    private const int MaxLength = 512;

    public static string Normalize(string? referrer)
    {
        if (string.IsNullOrWhiteSpace(referrer))
        {
            return DirectValue;
        }

        var trimmed = referrer.Trim();
        if (string.Equals(trimmed, DirectValue, StringComparison.OrdinalIgnoreCase))
        {
            return DirectValue;
        }

        if (string.Equals(trimmed, UnknownValue, StringComparison.OrdinalIgnoreCase))
        {
            return UnknownValue;
        }

        var candidate = trimmed.Contains("://", StringComparison.Ordinal) ? trimmed : $"https://{trimmed}";

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            return UnknownValue;
        }

        var host = uri.Host.ToLowerInvariant();
        if (!IsSupportedReferrerUri(uri, host))
        {
            return UnknownValue;
        }

        if (host.StartsWith("www.", StringComparison.Ordinal) && host.Length > 4)
        {
            host = host[4..];
        }

        return Truncate(host);
    }

    private static bool IsSupportedReferrerUri(Uri uri, string host)
    {
        var isHttp = uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
        var isMobileApp = string.Equals(uri.Scheme, "android-app", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(uri.Scheme, "ios-app", StringComparison.OrdinalIgnoreCase);

        if (!isHttp && !isMobileApp)
        {
            return false;
        }

        return uri.HostNameType switch
        {
            UriHostNameType.Dns => isMobileApp || host == "localhost" || (host.Contains('.') && !host.StartsWith('.') && !host.EndsWith('.')),
            UriHostNameType.IPv4 or UriHostNameType.IPv6 => isHttp,
            _ => false
        };
    }

    private static string Truncate(string value)
    {
        return value.Length <= MaxLength ? value : value[..MaxLength];
    }
}
