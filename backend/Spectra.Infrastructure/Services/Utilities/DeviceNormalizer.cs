namespace Spectra.Infrastructure.Services.Utilities;

public static class DeviceNormalizer
{
    public const string Desktop = "Desktop";
    public const string Mobile = "Mobile";
    public const string Tablet = "Tablet";
    public const string Bot = "Bot";
    public const string Other = "Other";
    public const string Unknown = MetricValueNormalizer.UnknownValue;

    private static readonly string[] BotIndicators =
    [
        "bot",
        "spider",
        "crawler",
        "slurp",
        "headless",
        "curl/",
        "wget/",
        "python-requests",
        "python-urllib",
        "go-http-client",
        "postmanruntime",
        "insomnia",
        "axios/",
        "facebookexternalhit"
    ];

    private static readonly string[] TabletIndicators =
    [
        "ipad",
        "tablet",
        "kindle",
        "playbook",
        "nexus 7",
        "nexus 9",
        "nexus 10",
        "galaxy tab",
        "sm-t",
        "sm-x"
    ];

    private static readonly string[] MobileDeviceIndicators =
    [
        "iphone",
        "ipod",
        "smartphone",
        "phone",
        "mobile",
        "pixel",
        "samsung",
        "sm-",
        "xiaomi",
        "redmi",
        "poco",
        "huawei",
        "oneplus",
        "oppo",
        "vivo",
        "motorola",
        "moto ",
        "nokia",
        "htc",
        "xperia"
    ];

    private static readonly string[] MobileOsIndicators =
    [
        "ios",
        "iphone os",
        "windows phone",
        "windows mobile",
        "blackberry",
        "symbian",
        "harmonyos",
        "kaios"
    ];

    private static readonly string[] DesktopOsIndicators =
    [
        "windows",
        "mac",
        "linux",
        "ubuntu",
        "fedora",
        "debian",
        "arch",
        "chrome os",
        "chromium os",
        "freebsd",
        "openbsd"
    ];

    public static string Normalize(
        string? rawDevice,
        string? osFamily = null,
        string? uaFamily = null,
        string? rawUserAgent = null,
        bool isSpider = false)
    {
        if (isSpider)
        {
            return Bot;
        }

        var trimmedDevice = rawDevice?.Trim();

        if (string.IsNullOrWhiteSpace(trimmedDevice) &&
            string.IsNullOrWhiteSpace(osFamily) &&
            string.IsNullOrWhiteSpace(rawUserAgent))
        {
            return Unknown;
        }

        if (!string.IsNullOrEmpty(trimmedDevice))
        {
            if (trimmedDevice.Equals(Desktop, StringComparison.OrdinalIgnoreCase))
                return Desktop;
            if (trimmedDevice.Equals(Mobile, StringComparison.OrdinalIgnoreCase))
                return Mobile;
            if (trimmedDevice.Equals(Tablet, StringComparison.OrdinalIgnoreCase))
                return Tablet;
            if (trimmedDevice.Equals(Bot, StringComparison.OrdinalIgnoreCase) ||
                trimmedDevice.Equals("Spider", StringComparison.OrdinalIgnoreCase))
                return Bot;
            if (trimmedDevice.Equals(Unknown, StringComparison.OrdinalIgnoreCase))
                return Unknown;
        }

        if (ContainsAny(trimmedDevice, BotIndicators) ||
            ContainsAny(uaFamily, BotIndicators) ||
            ContainsAny(rawUserAgent, BotIndicators))
        {
            return Bot;
        }

        if (ContainsAny(trimmedDevice, TabletIndicators) ||
            ContainsAny(osFamily, TabletIndicators) ||
            ContainsAny(rawUserAgent, TabletIndicators))
        {
            return Tablet;
        }

        var isAndroid = Contains(osFamily, "android") || Contains(rawUserAgent, "android");
        if (isAndroid)
        {
            if (!string.IsNullOrWhiteSpace(rawUserAgent) && !Contains(rawUserAgent, "mobile"))
            {
                return Tablet;
            }

            return Mobile;
        }

        if (ContainsAny(osFamily, MobileOsIndicators) ||
            ContainsAny(trimmedDevice, MobileDeviceIndicators) ||
            Contains(rawUserAgent, "mobi"))
        {
            return Mobile;
        }

        if (ContainsAny(osFamily, DesktopOsIndicators) ||
            EqualsIgnoreCase(trimmedDevice, "Mac") ||
            EqualsIgnoreCase(trimmedDevice, "PC"))
        {
            return Desktop;
        }

        return Other;
    }

    private static bool EqualsIgnoreCase(string? value, string target) =>
        string.Equals(value, target, StringComparison.OrdinalIgnoreCase);

    private static bool Contains(string? source, string substring) =>
        !string.IsNullOrEmpty(source) && source.Contains(substring, StringComparison.OrdinalIgnoreCase);

    private static bool ContainsAny(string? source, ReadOnlySpan<string> indicators)
    {
        if (string.IsNullOrEmpty(source))
        {
            return false;
        }

        foreach (var indicator in indicators)
        {
            if (source.Contains(indicator, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
