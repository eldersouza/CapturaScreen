using System;
using System.Diagnostics;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Captura.Models
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class DevUpdateChecker : IUpdateChecker
    {
        readonly ProxySettings _proxySettings;
        readonly Version _currentVersion;

        public DevUpdateChecker(ProxySettings ProxySettings)
        {
            _proxySettings = ProxySettings;

            _currentVersion = ServiceProvider.AppVersion;
        }

        public void GoToDownloadsPage()
        {
            Process.Start(DownloadsUrl);
        }

        const string DownloadsUrl = "https://github.com/eldersouza/CapturaScreen/releases";
        const string MasterBuildUrl = "https://api.github.com/repos/eldersouza/CapturaScreen/releases/latest";

        public async Task<Version> Check()
        {
            using (var w = new WebClient { Proxy = _proxySettings.GetWebProxy() })
            {
                w.Headers.Add("user-agent", "CapturaScreen");

                var result = await w.DownloadStringTaskAsync(MasterBuildUrl);
                var jObj = JObject.Parse(result);

                var tagName = jObj["tag_name"]?.ToString();
                if (string.IsNullOrWhiteSpace(tagName))
                    return null;

                var normalized = tagName.Trim();
                if (normalized.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                    normalized = normalized.Substring(1);

                var separatorIndex = normalized.IndexOf('-');
                if (separatorIndex >= 0)
                    normalized = normalized.Substring(0, separatorIndex);

                var version = Version.Parse(normalized);

                if (version > _currentVersion)
                    return version;
            }

            return null;
        }

        public string BuildName => "CI";
    }
}