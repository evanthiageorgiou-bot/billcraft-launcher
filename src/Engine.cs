using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace BillCraft
{
    /// One version the player can play.
    class GameVersion
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Home { get; set; }
        public string Minecraft { get; set; } // null: played by the fast engine
        public string Loader { get; set; }
        public bool Selected { get; set; }
        public bool BuiltIn { get; set; }

        public string Detail
        {
            get
            {
                if (Minecraft == null) return "Fast engine";
                return "Java " + Minecraft + (Loader == null ? "" : " with " + LoaderName(Loader));
            }
        }

        public static string LoaderName(string id) { return id == "neoforge" ? "NeoForge" : char.ToUpper(id[0]) + id.Substring(1); }
        public override string ToString() { return Name; }
    }

    class Mod { public string Id, Title, Summary, Author, Number, File, Page, Problem; public long Downloads; }

    /// Horizon's own command-line program, kept beside BillCraft and run without its window.
    /// It signs the player in, checks that they own Minecraft, and installs and starts the game.
    class Engine
    {
        const string Releases = "https://api.github.com/repos/horizon-rust/horizon/releases?per_page=30";
        const string Official = "https://github.com/horizon-rust/horizon/releases/download/";
        const string ZipName = "horizon-launcher-windows-x64.zip", ExeName = "horizon-launcher.exe";

        // The BILLCRAFT_ variables point the app at stand-ins for testing.
        static readonly string Folder = Environment.GetEnvironmentVariable("BILLCRAFT_ENGINE")
            ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "engine");
        static readonly string Exe = Path.Combine(Folder, ExeName);

        Process signIn;

        public class Result { public int Code; public string Output = "", LastLine = ""; }

        public bool Present { get { return File.Exists(Exe); } }

        /// Runs one command to its end, passing on each line it says.
        public Task<Result> Run(string arguments, Action<string> says = null)
        {
            var done = new TaskCompletionSource<Result>();
            var result = new Result();
            var p = new Process { EnableRaisingEvents = true };
            p.StartInfo = new ProcessStartInfo(Exe, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Folder,
                RedirectStandardError = true, RedirectStandardOutput = true,
                StandardErrorEncoding = System.Text.Encoding.UTF8, StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            DataReceivedEventHandler line = (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                lock (result) result.LastLine = e.Data.Trim();
                if (says != null) says(e.Data.Trim());
            };
            p.ErrorDataReceived += line;
            p.OutputDataReceived += (s, e) => { lock (result) result.Output += e.Data + "\n"; line(s, e); };
            p.Exited += delegate
            {
                p.WaitForExit(); // lets the last lines arrive
                result.Code = p.ExitCode;
                if (signIn == p) signIn = null;
                done.TrySetResult(result);
            };
            if (arguments.StartsWith("account sign-in", StringComparison.Ordinal)) signIn = p;
            p.Start();
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            return done.Task;
        }

        /// Ends a sign-in nobody finished. Other commands are left to end by themselves.
        public void StopSignIn()
        {
            var p = signIn;
            try { if (p != null) p.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        /// The name the game plays as, or null when nobody who owns the game is signed in.
        public async Task<string> Player()
        {
            var r = await Run("account list --json");
            if (r.Code != 0) throw new InvalidOperationException(r.LastLine);
            var state = Json<Dictionary<string, object>>(r.Output);
            if (!(state["owner"] is bool) || !(bool)state["owner"]) return null;
            var chosen = ((ArrayList)state["accounts"]).Cast<Dictionary<string, object>>().FirstOrDefault(a => (bool)a["selected"]);
            return chosen == null ? null : (string)chosen["name"];
        }

        /// The game version that plays, or null when none is installed.
        public async Task<string> Version()
        {
            var r = await Run("versions --installed --json");
            if (r.Code != 0) throw new InvalidOperationException(r.LastLine);
            var state = Json<Dictionary<string, object>>(r.Output);
            return ((ArrayList)state["installed"]).Count == 0 ? null : state["selected"] as string;
        }

        /// Runs a command that must work, and returns what it printed.
        async Task<string> Ask(string arguments)
        {
            var r = await Run(arguments);
            if (r.Code != 0) throw new InvalidOperationException(r.LastLine.StartsWith("error: ") ? r.LastLine.Substring(7) : r.LastLine);
            return r.Output;
        }

        async Task<List<Dictionary<string, object>>> Rows(string arguments)
        {
            return Json<ArrayList>(await Ask(arguments)).Cast<Dictionary<string, object>>().ToList();
        }

        /// One argument, quoted the way Windows programs read their command line.
        static string Quote(string text)
        {
            return "\"" + Regex.Replace(Regex.Replace(text, @"(\\*)""", "$1$1\\\""), @"(\\+)$", "$1$1") + "\"";
        }

        // The engine leaves out what a version or mod doesn't have.
        static string Text(Dictionary<string, object> from, string key) { object v; return from.TryGetValue(key, out v) ? v as string : null; }
        static Dictionary<string, object> Part(Dictionary<string, object> from, string key) { object v; return from.TryGetValue(key, out v) ? v as Dictionary<string, object> : null; }

        /// The player's versions: BillCraft's own fast one and any they made.
        public async Task<List<GameVersion>> GameVersions()
        {
            return (await Rows("instance list --json")).Select(i =>
            {
                var java = Part(i, "java");
                var loader = java == null ? null : Part(java, "loader");
                var own = java == null && Text(i, "kind") == "default";
                return new GameVersion
                {
                    Id = Text(i, "id"), Name = own ? "BillCraft 26.4" : Text(i, "name"), Home = Text(i, "home"), Selected = (i.ContainsKey("selected") && true.Equals(i["selected"])),
                    Minecraft = java == null ? null : Text(java, "minecraft"), Loader = loader == null ? null : Text(loader, "kind"), BuiltIn = own,
                };
            }).ToList();
        }

        /// Minecraft releases a custom version can use, the newest first.
        public async Task<List<string>> Minecrafts(bool all)
        {
            return (await Rows("instance versions --json" + (all ? " --snapshots --old" : ""))).Select(v => Text(v, "id")).ToList();
        }

        public async Task<string> Create(string name, string minecraft, string loader)
        {
            var made = await Ask("instance create --json --minecraft " + Quote(minecraft) + (loader == null ? "" : " --loader " + loader) + " -- " + Quote(name));
            return (string)Json<Dictionary<string, object>>(made)["id"];
        }

        public Task Select(string version) { return Ask("instance select -- " + Quote(version)); }
        public Task Delete(string version) { return Ask("instance delete -- " + Quote(version)); }

        public async Task<List<Mod>> Search(string version, string text)
        {
            return (await Rows("mods search --json --kind mod --instance " + Quote(version) + " -- " + Quote(text))).Select(m => new Mod
            {
                Id = Text(m, "id"), Title = Text(m, "title"), Summary = Text(m, "summary"), Author = Text(m, "author"),
                Downloads = m.ContainsKey("downloads") ? Convert.ToInt64(m["downloads"]) : 0, Page = Text(m, "page"),
                Problem = Text(m, "blocked") ?? Text(m, "reason"),
            }).ToList();
        }

        public async Task<List<Mod>> Added(string version)
        {
            return (await Rows("mods list --json --instance " + Quote(version))).Select(m => new Mod
            {
                Id = Text(m, "project"), Title = Text(m, "title"), Number = Text(m, "number"), File = Text(m, "file"), Page = Text(m, "page"),
            }).ToList();
        }

        public Task Add(string version, string mod) { return Ask("mods install --json --instance " + Quote(version) + " -- " + Quote(mod)); }
        public Task Remove(string version, string mod) { return Ask("mods remove --instance " + Quote(version) + " -- " + Quote(mod)); }
        public Task Switch(string version, string mod, bool on) { return Ask("mods " + (on ? "enable" : "disable") + " --instance " + Quote(version) + " -- " + Quote(mod)); }

        /// Gets the engine from its official releases. Look-alike downloads exist, so nothing
        /// else is accepted and the file must match the SHA-256 published there.
        public async Task Download(Action<int> progress)
        {
            var testList = Environment.GetEnvironmentVariable("BILLCRAFT_RELEASES");
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            Directory.CreateDirectory(Folder);
            var zip = Path.Combine(Folder, ZipName);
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
                web.Headers["User-Agent"] = "launcher";
                web.DownloadProgressChanged += (s, e) => progress(e.ProgressPercentage);
                await web.DownloadFileTaskAsync(url, zip);
                if (await Task.Run(() => Sha256(zip)) != digest.Substring(7).ToLowerInvariant())
                {
                    File.Delete(zip);
                    throw new InvalidDataException("the download didn't match its fingerprint, so it was deleted");
                }
            }
            await Task.Run(() =>
            {
                using (var archive = ZipFile.OpenRead(zip))
                {
                    var entry = archive.Entries.FirstOrDefault(e => e.Name == ExeName);
                    if (entry == null) throw new InvalidDataException("the download has no " + ExeName);
                    entry.ExtractToFile(Exe + ".new", true);
                }
                File.Move(Exe + ".new", Exe);
                File.Delete(zip);
            });
        }

        static Dictionary<string, object> Newest(string json)
        {
            foreach (Dictionary<string, object> release in Json<ArrayList>(json))
            {
                if (!((string)release["tag_name"]).StartsWith("launcher@", StringComparison.Ordinal) || (bool)release["prerelease"]) continue;
                foreach (Dictionary<string, object> asset in (ArrayList)release["assets"])
                    if ((string)asset["name"] == ZipName) return asset;
            }
            throw new InvalidDataException("the official releases have no download for this PC");
        }

        static T Json<T>(string text) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(text); }

        static string Sha256(string file)
        {
            using (var sha = SHA256.Create()) using (var s = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }
    }
}
