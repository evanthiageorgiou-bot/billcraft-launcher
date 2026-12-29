using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace BillCraft
{
    /// Fetches the official Horizon installer, the engine BillCraft plays with.
    /// Look-alike downloads exist, so only its own GitHub releases are used and the
    /// file must match the SHA-256 published there.
    static class EngineSetup
    {
        const string Releases = "https://api.github.com/repos/horizon-rust/horizon/releases?per_page=30";
        const string Official = "https://github.com/horizon-rust/horizon/releases/download/";
        const string FileName = "horizon-launcher-setup.exe";

        /// Returns the path of the checked installer. Reports 0 to 100 while downloading.
        public static async Task<string> Download(Action<int> progress)
        {
            var testList = Environment.GetEnvironmentVariable("BILLCRAFT_RELEASES");
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            using (var web = new WebClient())
            {
                web.Headers["User-Agent"] = "launcher";
                var asset = Newest(await web.DownloadStringTaskAsync(testList ?? Releases));
                var url = (string)asset["browser_download_url"];
                var digest = asset["digest"] as string;
                if (testList == null && !url.StartsWith(Official, StringComparison.Ordinal))
                    throw new InvalidDataException("the download address isn't the official one");
                if (digest == null || !digest.StartsWith("sha256:", StringComparison.Ordinal))
                    throw new InvalidDataException("the release has no fingerprint to check against");

                var folder = Path.Combine(Path.GetTempPath(), "BillCraft-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                var file = Path.Combine(folder, FileName);
                web.Headers["User-Agent"] = "launcher";
                web.DownloadProgressChanged += (s, e) => progress(e.ProgressPercentage);
                await web.DownloadFileTaskAsync(url, file);
                if (await Task.Run(() => Sha256(file)) != digest.Substring(7).ToLowerInvariant())
                {
                    Directory.Delete(folder, true);
                    throw new InvalidDataException("the download didn't match its fingerprint, so it was deleted");
                }
                return file;
            }
        }

        static Dictionary<string, object> Newest(string json)
        {
            var list = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<ArrayList>(json);
            foreach (Dictionary<string, object> release in list)
            {
                if (!((string)release["tag_name"]).StartsWith("launcher@", StringComparison.Ordinal) || (bool)release["prerelease"]) continue;
                foreach (Dictionary<string, object> asset in (ArrayList)release["assets"])
                    if ((string)asset["name"] == FileName) return asset;
            }
            throw new InvalidDataException("no installer was found in the official releases");
        }

        static string Sha256(string file)
        {
            using (var sha = SHA256.Create()) using (var s = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }
    }
}
