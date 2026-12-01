using System;
using System.Diagnostics;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Captura.Models
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class UpdateChecker : IUpdateChecker
    {
        readonly ProxySettings _proxySettings;
        readonly Version _currentVersion;
        string _buildName = "STABLE";

        public UpdateChecker(ProxySettings ProxySettings)
        {
            _proxySettings = ProxySettings;
            _currentVersion = ServiceProvider.AppVersion;
            _buildName = GetBuildNameFromVersion(_currentVersion);
        }

        public void GoToDownloadsPage()
        {
            Process.Start(DownloadsUrl);
        }

        const string DownloadsUrl = "https://github.com/eldersouza/CapturaScreen/releases";
        const string LatestReleaseUrl = "https://api.github.com/repos/eldersouza/CapturaScreen/releases/latest";

        public async Task<Version> Check()
        {
            using (var w = new WebClient { Proxy = _proxySettings.GetWebProxy() })
            {
                w.Headers.Add("user-agent", "CapturaScreen");

                var result = await w.DownloadStringTaskAsync(LatestReleaseUrl);
                var jObj = JObject.Parse(result);

                var tagName = jObj["tag_name"]?.ToString();
                if (string.IsNullOrWhiteSpace(tagName))
                    return null;

                _buildName = GetBuildNameFromTag(tagName);

                var baseTag = tagName.Trim();
                if (baseTag.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                    baseTag = baseTag.Substring(1);

                var separatorIndex = baseTag.IndexOf('-');
                if (separatorIndex >= 0)
                    baseTag = baseTag.Substring(0, separatorIndex);

                var version = Version.Parse(baseTag);

                if (version > _currentVersion)
                    return version;

                return null;
            }
        }

        public string BuildName => _buildName;

        static string GetBuildNameFromVersion(Version Version)
        {
            if (Version == null)
                return "STABLE";

            return "STABLE";
        }

        static string GetBuildNameFromTag(string TagName)
        {
            if (string.IsNullOrWhiteSpace(TagName))
                return "STABLE";

            var normalized = TagName.Trim();
            if (normalized.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring(1);

            var separatorIndex = normalized.IndexOf('-');
            if (separatorIndex < 0)
                return "STABLE";

            var stage = normalized.Substring(separatorIndex + 1).Split('.')[0].Trim();

            switch (stage.ToUpperInvariant())
            {
                case "DEV":
                    return "DEV";
                case "CI":
                    return "CI";
                case "NIGHTLY":
                    return "CI";
                case "ALPHA":
                    return "ALPHA";
                case "BETA":
                    return "BETA";
                case "RC":
                    return "RC";
                default:
                    return "STABLE";
            }
        }
    }
}