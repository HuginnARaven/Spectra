using Spectra.Application.Interfaces.Utilities;
using ClientInfo = Spectra.Application.Interfaces.Utilities.ClientInfo;
using UAParser;

namespace Spectra.Infrastructure.Services.Utilities
{
    public class UserAgentParser : IUserAgentParser
    {
        private readonly Parser _parser;

        public UserAgentParser()
        {
            _parser = Parser.GetDefault();
        }

        public ClientInfo Parse(string userAgentString)
        {
            if (string.IsNullOrWhiteSpace(userAgentString))
                return new ClientInfo("Unknown", "Unknown", "Unknown");

            var client = _parser.Parse(userAgentString);

            var os = MetricValueNormalizer.Normalize(client.OS.Family);
            var browser = BrowserNormalizer.Normalize(client.UA.Family, client.Device.IsSpider);
            var device = DeviceNormalizer.Normalize(
                client.Device.Family,
                client.OS.Family,
                client.UA.Family,
                userAgentString,
                client.Device.IsSpider);

            return new ClientInfo(browser, device, os);
        }
    }
}
