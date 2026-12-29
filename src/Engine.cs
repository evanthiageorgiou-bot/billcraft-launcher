using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace BillCraft
{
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

        Process running;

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
                running = null;
                done.TrySetResult(result);
            };
            running = p;
            p.Start();
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            return done.Task;
        }

        /// Ends the command that is running, such as a sign-in nobody finished.
        public void Stop()
        {
            var p = running;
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
