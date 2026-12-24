namespace Spectra.Infrastructure.Services.Utilities;

public static class BrowserNormalizer
{
    public const string Chrome = "Chrome";
    public const string Safari = "Safari";
    public const string Firefox = "Firefox";
    public const string Edge = "Edge";
    public const string Opera = "Opera";
    public const string SamsungInternet = "Samsung Internet";
    public const string Brave = "Brave";
    public const string Vivaldi = "Vivaldi";
    public const string UcBrowser = "UC Browser";
    public const string YandexBrowser = "Yandex Browser";
    public const string InternetExplorer = "Internet Explorer";
    public const string Facebook = "Facebook";
    public const string Instagram = "Instagram";
    public const string Bot = "Bot";
    public const string Other = "Other";
    public const string Unknown = MetricValueNormalizer.UnknownValue;

    private static readonly Dictionary<string, string> ExactMappings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Chrome"] = Chrome,
        ["Chrome Mobile"] = Chrome,
        ["Chrome Mobile iOS"] = Chrome,
        ["Chrome Mobile WebView"] = Chrome,
        ["Chrome Frame"] = Chrome,
        ["Chromium"] = Chrome,
        ["CriOS"] = Chrome,

        ["Safari"] = Safari,
        ["Mobile Safari"] = Safari,
        ["Safari UI/WKWebView"] = Safari,

        ["Firefox"] = Firefox,
        ["Firefox Mobile"] = Firefox,
        ["Firefox iOS"] = Firefox,
        ["Firefox Focus"] = Firefox,
        ["FxiOS"] = Firefox,

        ["Edge"] = Edge,
        ["Edge Mobile"] = Edge,
        ["Edg"] = Edge,
        ["EdgA"] = Edge,
        ["EdgiOS"] = Edge,

        ["Opera"] = Opera,
        ["Opera Mobile"] = Opera,
        ["Opera Mini"] = Opera,
        ["Opera GX"] = Opera,
        ["Opera Touch"] = Opera,
        ["Opera Coast"] = Opera,

        ["Samsung Internet"] = SamsungInternet,
        ["Brave"] = Brave,
        ["Vivaldi"] = Vivaldi,

        ["UC Browser"] = UcBrowser,
        ["UCBrowser"] = UcBrowser,

        ["Yandex Browser"] = YandexBrowser,
        ["YandexSearch"] = YandexBrowser,

        ["IE"] = InternetExplorer,
        ["IE Mobile"] = InternetExplorer,
        ["Internet Explorer"] = InternetExplorer,

        ["Facebook"] = Facebook,
        ["FacebookBot"] = Bot,
        ["Instagram"] = Instagram,

        ["Bot"] = Bot,
        ["HeadlessChrome"] = Bot,
        ["Other"] = Other,
        ["Unknown"] = Unknown
    };

    private static readonly string[] BotIndicators =
    [
        "bot",
        "spider",
        "crawler",
        "slurp",
        "headless",
        "curl",
        "wget",
        "python",
        "go-http-client",
        "postman",
        "insomnia",
        "axios",
        "facebookexternalhit"
    ];

    public static string Normalize(string? rawBrowser, bool isSpider = false)
    {
        if (isSpider)
        {
            return Bot;
        }

        if (string.IsNullOrWhiteSpace(rawBrowser))
        {
            return Unknown;
        }

        var trimmed = rawBrowser.Trim();

        if (ExactMappings.TryGetValue(trimmed, out var canonical))
        {
            return canonical;
        }

        foreach (var indicator in BotIndicators)
        {
            if (trimmed.Contains(indicator, StringComparison.OrdinalIgnoreCase))
            {
                return Bot;
            }
        }

        if (trimmed.StartsWith("Chrome", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Chromium", StringComparison.OrdinalIgnoreCase))
        {
            return Chrome;
        }

        if (trimmed.StartsWith("Firefox", StringComparison.OrdinalIgnoreCase))
        {
            return Firefox;
        }

        if (trimmed.Contains("Safari", StringComparison.OrdinalIgnoreCase))
        {
            return Safari;
        }

        if (trimmed.StartsWith("Edge", StringComparison.OrdinalIgnoreCase))
        {
            return Edge;
        }

        if (trimmed.StartsWith("Opera", StringComparison.OrdinalIgnoreCase))
        {
            return Opera;
        }

        if (trimmed.StartsWith("Samsung", StringComparison.OrdinalIgnoreCase))
        {
            return SamsungInternet;
        }

        if (trimmed.StartsWith("Yandex", StringComparison.OrdinalIgnoreCase))
        {
            return YandexBrowser;
        }

        if (trimmed.StartsWith("UC ", StringComparison.OrdinalIgnoreCase))
        {
            return UcBrowser;
        }

        return Other;
    }
}
