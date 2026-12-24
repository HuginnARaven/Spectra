using FluentAssertions;
using Spectra.Infrastructure.Services.Utilities;

namespace Spectra.Infrastructure.UnitTests.Utilities;

public class NormalizationTests
{
    [Theory]
    [InlineData("Desktop", "Desktop")]
    [InlineData("Mobile", "Mobile")]
    [InlineData("Tablet", "Tablet")]
    [InlineData("iPhone", "Mobile")]
    [InlineData("Samsung SM-S918B", "Mobile")]
    [InlineData("Pixel 8 Pro", "Mobile")]
    [InlineData("iPad", "Tablet")]
    [InlineData("Samsung Galaxy Tab S9", "Tablet")]
    [InlineData("Spider", "Bot")]
    [InlineData("Googlebot", "Bot")]
    [InlineData("PlayStation 5", "Other")]
    [InlineData(null, "Unknown")]
    [InlineData("   ", "Unknown")]
    public void DeviceNormalizer_Normalize_ShouldMapToCanonicalCategory(string? rawDevice, string expected)
    {
        var result = DeviceNormalizer.Normalize(rawDevice);

        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("Chrome", "Chrome")]
    [InlineData("Chrome Mobile", "Chrome")]
    [InlineData("Chrome Mobile iOS", "Chrome")]
    [InlineData("Mobile Safari", "Safari")]
    [InlineData("Firefox iOS", "Firefox")]
    [InlineData("EdgA", "Edge")]
    [InlineData("Opera GX", "Opera")]
    [InlineData("Samsung Internet", "Samsung Internet")]
    [InlineData("HeadlessChrome", "Bot")]
    [InlineData("curl", "Bot")]
    [InlineData("CustomExoticBrowser/1.0", "Other")]
    [InlineData(null, "Unknown")]
    [InlineData("  ", "Unknown")]
    public void BrowserNormalizer_Normalize_ShouldMapToCanonicalFamily(string? rawBrowser, string expected)
    {
        var result = BrowserNormalizer.Normalize(rawBrowser);

        result.Should().Be(expected);
    }

    [Fact]
    public void UserAgentParser_Parse_ShouldReturnCanonicalBrowserAndDevice()
    {
        var parser = new UserAgentParser();

        var iphoneSafari = parser.Parse(
            "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1");
        iphoneSafari.Device.Should().Be("Mobile");
        iphoneSafari.Browser.Should().Be("Safari");

        var windowsChrome = parser.Parse(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36");
        windowsChrome.Device.Should().Be("Desktop");
        windowsChrome.Browser.Should().Be("Chrome");

        var ipadSafari = parser.Parse(
            "Mozilla/5.0 (iPad; CPU OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1");
        ipadSafari.Device.Should().Be("Tablet");
        ipadSafari.Browser.Should().Be("Safari");

        var googleBot = parser.Parse(
            "Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)");
        googleBot.Device.Should().Be("Bot");
        googleBot.Browser.Should().Be("Bot");
    }
}
