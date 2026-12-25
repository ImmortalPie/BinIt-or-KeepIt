using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace BinItOrKeepIt
{
    internal enum UpdateCheckStatus
    {
        UpToDate,
        UpdateAvailable,
        Failed
    }

    internal sealed class UpdateCheckResult
    {
        public UpdateCheckStatus Status { get; set; }
        public string LatestVersion { get; set; }
        public string DownloadUrl { get; set; }
    }

    internal static class UpdateChecker
    {
        public const string AppVersion = "1.1.0";
        public const string GitHubRepo = "ImmortalPie/BinIt-or-KeepIt";

        private const int DefaultTimeoutMs = 4500;

        [DataContract]
        private sealed class GitHubReleaseAsset
        {
            [DataMember(Name = "name")]
            public string Name { get; set; }

            [DataMember(Name = "browser_download_url")]
            public string BrowserDownloadUrl { get; set; }
        }

        [DataContract]
        private sealed class GitHubReleaseInfo
        {
            [DataMember(Name = "tag_name")]
            public string TagName { get; set; }

            [DataMember(Name = "html_url")]
            public string HtmlUrl { get; set; }

            [DataMember(Name = "assets")]
            public List<GitHubReleaseAsset> Assets { get; set; }
        }

        public static UpdateCheckResult CheckForUpdates()
        {
            return CheckForUpdates(DefaultTimeoutMs);
        }

        public static UpdateCheckResult CheckForUpdates(int timeoutMs)
        {
            UpdateCheckResult failed = new UpdateCheckResult();
            failed.Status = UpdateCheckStatus.Failed;

            try
            {
                EnsureTlsSupport();

                string url = string.Format("https://api.github.com/repos/{0}/releases/latest", GitHubRepo);
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.UserAgent = "BinItOrKeepIt/" + AppVersion;
                request.Accept = "application/vnd.github+json";
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                request.KeepAlive = false;

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                    {
                        return failed;
                    }

                    using (Stream stream = response.GetResponseStream())
                    {
                        if (stream == null)
                        {
                            return failed;
                        }

                        DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(GitHubReleaseInfo));
                        GitHubReleaseInfo info = serializer.ReadObject(stream) as GitHubReleaseInfo;
                        if (info == null || string.IsNullOrWhiteSpace(info.TagName))
                        {
                            return failed;
                        }

                        Version currentVer;
                        Version remoteVer;
                        if (!TryParseVersion(AppVersion, out currentVer) || !TryParseVersion(info.TagName, out remoteVer))
                        {
                            return failed;
                        }

                        string cleanRemote = CleanVersionText(info.TagName);
                        string downloadUrl = ResolveDownloadUrl(info);

                        UpdateCheckResult result = new UpdateCheckResult();
                        result.LatestVersion = cleanRemote;
                        result.DownloadUrl = downloadUrl;
                        result.Status = remoteVer > currentVer
                            ? UpdateCheckStatus.UpdateAvailable
                            : UpdateCheckStatus.UpToDate;
                        return result;
                    }
                }
            }
            catch
            {
                return failed;
            }
        }

        public static bool TryParseVersion(string text, out Version parsed)
        {
            parsed = null;
            string clean = CleanVersionText(text);
            if (string.IsNullOrEmpty(clean)) return false;

            string[] parts = clean.Split('.');
            if (parts.Length == 1)
            {
                clean = clean + ".0.0";
            }
            else if (parts.Length == 2)
            {
                clean = clean + ".0";
            }

            Version v;
            if (Version.TryParse(clean, out v))
            {
                int major = Math.Max(0, v.Major);
                int minor = Math.Max(0, v.Minor);
                int build = Math.Max(0, v.Build);
                int rev = Math.Max(0, v.Revision);
                parsed = new Version(major, minor, build, rev);
                return true;
            }

            return false;
        }

        private static string CleanVersionText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(1);
            }
            int dash = s.IndexOf('-');
            if (dash >= 0)
            {
                s = s.Substring(0, dash);
            }
            int plus = s.IndexOf('+');
            if (plus >= 0)
            {
                s = s.Substring(0, plus);
            }
            return s.Trim();
        }

        private static string ResolveDownloadUrl(GitHubReleaseInfo info)
        {
            if (info != null && !string.IsNullOrWhiteSpace(info.HtmlUrl))
            {
                return info.HtmlUrl.Trim();
            }

            if (info != null && info.Assets != null)
            {
                for (int i = 0; i < info.Assets.Count; i++)
                {
                    GitHubReleaseAsset asset = info.Assets[i];
                    if (asset != null
                        && !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl)
                        && !string.IsNullOrWhiteSpace(asset.Name)
                        && asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        return asset.BrowserDownloadUrl.Trim();
                    }
                }
            }

            return string.Format("https://github.com/{0}/releases/latest", GitHubRepo);
        }

        private static void EnsureTlsSupport()
        {
            try
            {
                // TLS 1.2 (3072) and TLS 1.3 (12288) when supported by OS
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
            }
            catch
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                }
                catch
                {
                    // Fall back to system default
                }
            }
        }
    }
}
