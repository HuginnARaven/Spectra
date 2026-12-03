namespace Spectra.Infrastructure.Services.Utilities;

public static class MetricValueNormalizer
{
    public const string UnknownValue = "Unknown";
    private const int MaxLength = 512;

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return UnknownValue;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= MaxLength ? trimmed : trimmed[..MaxLength];
    }
}
