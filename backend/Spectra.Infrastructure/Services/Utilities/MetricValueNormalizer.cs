namespace Spectra.Infrastructure.Services.Utilities;

public static class MetricValueNormalizer
{
    public const string UnknownValue = "Unknown";
    public const string OtherValue = "Other";
    private const int MaxLength = 512;

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return UnknownValue;
        }

        var trimmed = value.Trim();
        if (trimmed.Equals(UnknownValue, StringComparison.OrdinalIgnoreCase))
        {
            return UnknownValue;
        }

        if (trimmed.Equals(OtherValue, StringComparison.OrdinalIgnoreCase))
        {
            return OtherValue;
        }

        return trimmed.Length <= MaxLength ? trimmed : trimmed[..MaxLength];
    }
}
