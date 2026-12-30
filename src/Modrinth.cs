using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace BillCraft
{
    /// Modrinth's public catalogue: searching, pictures and whole modpacks.
    static class Modrinth
    {
        const string Api = "https://api.modrinth.com/v2/", Files = "https://cdn.modrinth.com/";
        public const int Page = 20;
        static readonly ConcurrentDictionary<string, Task<byte[]>> pictures = new ConcurrentDictionary<string, Task<byte[]>>();

        public class Found { public List<Mod> Mods; public int Total; }

        static Modrinth()
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            ServicePointManager.DefaultConnectionLimit = 16;
        }

        static WebClient Web()
        {
            var w = new WebClient { Encoding = Encoding.UTF8 };
            w.Headers["User-Agent"] = "BillCraft-Launcher";
            return w;
        }

        static T Json<T>(string text) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(text); }

        /// Kind is mod, resourcepack, shader, datapack or modpack. Anything null isn't filtered on.
        public static async Task<Found> Search(string kind, string text, string minecraft, string loader, string category, string sort, int skip)
        {
            var facets = new List<string[]> { new[] { "project_type:" + kind } };
            if (minecraft != null) facets.Add(new[] { "versions:" + minecraft });
            if (loader != null) facets.Add(loader == "quilt" ? new[] { "categories:quilt", "categories:fabric" } : new[] { "categories:" + loader });
            if (category != null) facets.Add(new[] { "categories:" + category });
            string reply;
            using (var w = Web())
                reply = await w.DownloadStringTaskAsync(Api + "search?limit=" + Page + "&offset=" + skip + "&index=" + sort
                    + "&query=" + Uri.EscapeDataString(text) + "&facets=" + Uri.EscapeDataString(new JavaScriptSerializer().Serialize(facets)));
            var all = Json<Dictionary<string, object>>(reply);
            return new Found
            {
                Total = Convert.ToInt32(all["total_hits"]),
                Mods = ((ArrayList)all["hits"]).Cast<Dictionary<string, object>>().Select(h => new Mod
                {
                    Id = (string)h["project_id"], Title = (string)h["title"], Summary = Text(h, "description"), Author = Text(h, "author"),
                    Downloads = Convert.ToInt64(h["downloads"]), Page = "https://modrinth.com/" + kind + "/" + h["slug"],
                    Picture = Text(h, "icon_url"), Banner = Text(h, "featured_gallery"),
                    Minecraft = ((ArrayList)h["versions"]).Cast<string>().LastOrDefault(),
                }).ToList(),
            };
        }

        static string Text(Dictionary<string, object> from, string key) { object v; return from.TryGetValue(key, out v) && (v as string) != "" ? v as string : null; }

        /// Shows a row's pictures as they arrive. One that can't be had leaves the initials.
        public static async void Picture(string url, int width, Action<ImageSource> show)
        {
            if (url == null || !url.StartsWith("https://", StringComparison.Ordinal)) return;
            try
            {
                var bytes = await pictures.GetOrAdd(url, u => Task.Run(async () => { using (var w = Web()) return await w.DownloadDataTaskAsync(u); }));
                show(await Task.Run(() => Art.Read(bytes, width)));
            }
            catch (Exception) { Task<byte[]> gone; pictures.TryRemove(url, out gone); }
        }

        /// One build of a modpack: which Minecraft it is for, and whether its makers call it finished.
        public class PackBuild { public string Minecraft; public bool Finished; public Dictionary<string, object> File; }

        /// The newest build, and the newest finished one when that is another. Newest first.
        public static async Task<List<PackBuild>> Builds(string project, string minecraft)
        {
            using (var w = Web())
            {
                var only = minecraft == null ? "" : "&game_versions=" + Uri.EscapeDataString("[\"" + minecraft + "\"]");
                var versions = Json<ArrayList>(await w.DownloadStringTaskAsync(Api + "project/" + Uri.EscapeDataString(project) + "/version?include_changelog=false" + only))
                    .Cast<Dictionary<string, object>>().ToList();
                var builds = versions.Select(v => new PackBuild
                {
                    Minecraft = ((ArrayList)v["game_versions"]).Cast<string>().LastOrDefault(), Finished = (string)v["version_type"] == "release",
                    File = ((ArrayList)v["files"]).Cast<Dictionary<string, object>>().FirstOrDefault(f => ((string)f["filename"]).EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase)),
                }).Where(b => b.File != null).ToList();
                if (builds.Count == 0) throw new InvalidDataException("this modpack has no file to download.");
                var finished = builds.FirstOrDefault(b => b.Finished);
                // A test build for the same Minecraft as the finished one isn't worth asking about.
                if (finished != null && finished.Minecraft == builds[0].Minecraft) return new List<PackBuild> { finished };
                return finished == null ? new List<PackBuild> { builds[0] } : new List<PackBuild> { builds[0], finished };
            }
        }

        /// Downloads a modpack and checks it against Modrinth's SHA-512.
        public static async Task<string> DownloadPack(PackBuild build, Action<int> progress)
        {
            using (var w = Web())
            {
                var file = build.File;
                var url = (string)file["url"];
                if (!url.StartsWith(Files, StringComparison.Ordinal)) throw new InvalidDataException("the download isn't on Modrinth's own address.");
                var folder = Path.Combine(Path.GetTempPath(), "BillCraft-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, "pack.mrpack");
                w.Headers["User-Agent"] = "BillCraft-Launcher";
                w.DownloadProgressChanged += (s, e) => progress(e.ProgressPercentage);
                await w.DownloadFileTaskAsync(url, path);
                if (await Task.Run(() => Hash(path)) != (string)((Dictionary<string, object>)file["hashes"])["sha512"])
                {
                    Directory.Delete(folder, true);
                    throw new InvalidDataException("the download didn't match its fingerprint, so it was deleted.");
                }
                return path;
            }
        }

        /// The projects these SHA-512s belong to.
        public static async Task<List<string>> Projects(IEnumerable<string> hashes)
        {
            using (var w = Web())
            {
                w.Headers["Content-Type"] = "application/json";
                var reply = await w.UploadStringTaskAsync(Api + "version_files", new JavaScriptSerializer().Serialize(new { hashes = hashes.ToArray(), algorithm = "sha512" }));
                return Json<Dictionary<string, object>>(reply).Values.Cast<Dictionary<string, object>>().Select(v => (string)v["project_id"]).ToList();
            }
        }

        /// Icon addresses for projects that were found without them.
        public static async Task<Dictionary<string, string>> Icons(IEnumerable<string> ids)
        {
            using (var w = Web())
            {
                var reply = await w.DownloadStringTaskAsync(Api + "projects?ids=" + Uri.EscapeDataString(new JavaScriptSerializer().Serialize(ids.ToArray())));
                return Json<ArrayList>(reply).Cast<Dictionary<string, object>>().ToDictionary(p => (string)p["id"], p => Text(p, "icon_url"));
            }
        }

        /// A picture's bytes, or null.
        public static async Task<byte[]> Bytes(string url)
        {
            if (url == null || !url.StartsWith("https://", StringComparison.Ordinal)) return null;
            try { using (var w = Web()) return await w.DownloadDataTaskAsync(url); }
            catch (WebException) { return null; }
        }

        /// Where Modrinth keeps files with these SHA-512s. Files it doesn't know are left out.
        public static async Task<Dictionary<string, Dictionary<string, object>>> Known(IEnumerable<string> hashes)
        {
            var found = new Dictionary<string, Dictionary<string, object>>();
            using (var w = Web())
            {
                w.Headers["Content-Type"] = "application/json";
                var reply = await w.UploadStringTaskAsync(Api + "version_files", new JavaScriptSerializer().Serialize(new { hashes = hashes.ToArray(), algorithm = "sha512" }));
                foreach (var pair in Json<Dictionary<string, object>>(reply))
                {
                    var file = ((ArrayList)((Dictionary<string, object>)pair.Value)["files"]).Cast<Dictionary<string, object>>()
                        .FirstOrDefault(f => (string)((Dictionary<string, object>)f["hashes"])["sha512"] == pair.Key);
                    if (file != null) found[pair.Key] = file;
                }
            }
            return found;
        }

        public static string Hash(string file)
        {
            using (var sha = SHA512.Create()) using (var s = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }
    }
}
