using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace BillCraft;

/// Horizon's own command-line program, kept in BillCraft's folder and run without its window.
/// It signs the player in, checks that they own Minecraft, and installs and starts the game.
class Engine
{
    const string Releases = "https://api.github.com/repos/horizon-rust/horizon/releases?per_page=30";
    const string Official = "https://github.com/horizon-rust/horizon/releases/download/";

    static readonly string Exe = Path.Combine(Places.Engine, Places.EngineProgram.Replace('/', Path.DirectorySeparatorChar));

    Process signIn;

    public class Result { public int Code; public string Output = "", LastLine = ""; }

    public bool Present => File.Exists(Exe);

    /// Runs one command to its end, passing on each line it says.
    public async Task<Result> Run(string[] arguments, Action<string> says = null)
    {
        var result = new Result();
        var start = new ProcessStartInfo(Exe)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Places.Engine,
            RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in arguments) start.ArgumentList.Add(a);
        var output = new StringBuilder();
        void Line(string text, bool printed)
        {
            if (text == null) return;
            lock (output)
            {
                if (printed) output.Append(text).Append('\n');
                if (string.IsNullOrWhiteSpace(text)) return;
                result.LastLine = text.Trim();
            }
            says?.Invoke(text.Trim());
        }
        using var p = new Process { StartInfo = start };
        p.ErrorDataReceived += (_, e) => Line(e.Data, false);
        p.OutputDataReceived += (_, e) => Line(e.Data, true);
        var signingIn = arguments is ["account", "sign-in", ..];
        if (signingIn) signIn = p;
        p.Start();
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        await p.WaitForExitAsync();
        if (signingIn) signIn = null;
        result.Code = p.ExitCode;
        result.Output = output.ToString();
        return result;
    }

    public Task<Result> Run(params string[] arguments) => Run(arguments, null);

    /// Ends a sign-in nobody finished. Other commands are left to end by themselves.
    public void StopSignIn()
    {
        try { signIn?.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    /// Runs a command that must work, and returns what it printed.
    async Task<string> Ask(params string[] arguments)
    {
        var r = await Run(arguments);
        if (r.Code != 0) throw new InvalidOperationException(Reason(r));
        return r.Output;
    }

    /// Why a command failed, in words that help.
    public static string Reason(Result r)
    {
        const string missing = "error while loading shared libraries: ";
        var at = r.LastLine.IndexOf(missing, StringComparison.Ordinal);
        if (at >= 0) return "the game engine needs " + r.LastLine[(at + missing.Length)..].Split(':')[0] + ", which this computer doesn't have. Install it with your system's software app and try again.";
        return r.LastLine == "" ? "the game engine stopped with code " + r.Code + "." : r.LastLine.StartsWith("error: ") ? r.LastLine[7..] : r.LastLine;
    }
    async Task<List<JsonNode>> Rows(params string[] arguments) => Json.Parse(await Ask(arguments)).Items().ToList();

    // Accounts

    /// The name the game plays as, or null when nobody who owns the game is signed in.
    public async Task<string> Player()
    {
        var state = Json.Parse(await Ask("account", "list", "--json"));
        return state.Flag("owner") ? state.Items("accounts").FirstOrDefault(a => a.Flag("selected"))?.Text("name") : null;
    }

    public async Task<List<Player>> Players() => Json.Parse(await Ask("account", "list", "--json")).Items("accounts")
        .Select(a => new Player { Name = a.Text("name"), Id = a.Text("uuid"), Selected = a.Flag("selected") }).ToList();

    public Task PlayAs(string player) => Ask("account", "select", "--", player);
    public Task SignOut(string player) => Ask("account", "sign-out", "--", player);

    // Versions

    /// The build of the fast engine that plays, or null when none is installed.
    public async Task<string> Version()
    {
        var state = Json.Parse(await Ask("versions", "--installed", "--json"));
        return state.Items("installed").Any() ? state.Text("selected") : null;
    }

    public async Task<List<GameVersion>> GameVersions() => (await Rows("instance", "list", "--json")).Select(i =>
    {
        var java = i["java"] as JsonObject;
        var loader = java?["loader"] as JsonObject;
        var own = java == null && i.Text("kind") == "default";
        return new GameVersion
        {
            Id = i.Text("id"), Name = own ? "BillCraft 26.4" : i.Text("name"), Home = i.Text("home"), Selected = i.Flag("selected"), BuiltIn = own,
            Minecraft = java?.Text("minecraft"), Loader = loader?.Text("kind"), LoaderVersion = loader?.Text("version"),
            MemoryMb = (int)(java?.Number("memory_mb") ?? 0), PlayedSeconds = i.Number("played_secs"), LastPlayed = i.Time("last_played_ms"),
        };
    }).ToList();

    /// Minecraft releases a version can use, the newest first.
    public async Task<List<string>> Minecrafts(bool all) =>
        (await Rows(all ? ["instance", "versions", "--json", "--snapshots", "--old"] : ["instance", "versions", "--json"])).Select(v => v.Text("id")).ToList();

    public async Task<string> Create(string name, string minecraft, string loader)
    {
        string[] with = loader == null ? [] : ["--loader", loader];
        return Json.Parse(await Ask(["instance", "create", "--json", "--minecraft", minecraft, .. with, "--", name])).Text("id");
    }

    public Task Delete(string version) => Ask("instance", "delete", "--", version);
    public Task Rename(string version, string name) => Ask("instance", "rename", "--json", "--", version, name);
    public Task Memory(string version, int megabytes) => Ask("instance", "java", "--json", "--memory", megabytes.ToString(), "--", version);
    public Task Export(string version, string file) => Ask("instance", "export", "--json", "--format", "mrpack", "--out", file, "--", version);

    /// Makes a Java version out of a whole modpack file.
    public async Task<string> Import(string file, Action<string> says)
    {
        var r = await Run(["instance", "import", "--java", "--json", "--", file], says);
        if (r.Code != 0) throw new InvalidOperationException(Reason(r));
        return Json.Parse(r.Output).Text("id");
    }

    public async Task<List<Elsewhere>> Others() => (await Rows("instance", "others", "--json"))
        .Select(o => new Elsewhere { Launcher = o.Text("launcher"), Name = o.Text("name"), Minecraft = o.Text("minecraft") }).ToList();

    public Task Copy(string name) => Ask("instance", "copy-from", "--json", "--", name);

    // Mods and packs

    public async Task<List<Mod>> Search(string version, string kind, string source, string text) =>
        (await Rows("mods", "search", "--json", "--kind", kind, "--source", source, "--instance", version, "--", text)).Select(m => new Mod
        {
            Id = m.Text("id"), Title = m.Text("title"), Summary = m.Text("summary"), Author = m.Text("author"),
            Downloads = m.Number("downloads"), Page = m.Text("page"), Problem = m.Text("blocked") ?? m.Text("reason"),
        }).ToList();

    public async Task<List<Mod>> Added(string version) => (await Rows("mods", "list", "--json", "--instance", version))
        .Select(m => new Mod { Id = m.Text("project"), Title = m.Text("title"), Number = m.Text("number"), File = m.Text("file"), Page = m.Text("page") }).ToList();

    public Task Add(string version, string mod, string source = "modrinth", string world = null)
    {
        string[] into = world == null ? [] : ["--world", world];
        return Ask(["mods", "install", "--json", "--source", source, .. into, "--instance", version, "--", mod]);
    }

    public Task Remove(string version, string mod) => Ask("mods", "remove", "--instance", version, "--", mod);
    public Task Switch(string version, string mod, bool on) => Ask("mods", on ? "enable" : "disable", "--instance", version, "--", mod);
    public Task<string> UpdateMods(string version) => Ask("mods", "update", "--instance", version);

    public async Task<List<Pack>> Packs(string version, string kind) => (await Rows("packs", "list", "--json", "--kind", kind, "--instance", version))
        .Select(p => new Pack { File = p.Text("file"), Title = p.Text("title"), Path = p.Text("path"), Kind = kind, On = p.Flag("enabled") }).ToList();

    public Task AddPack(string version, string file) => Ask("packs", "add", "--instance", version, "--", file);
    public Task RemovePack(string version, Pack p) => Ask("packs", "remove", "--kind", p.Kind, "--instance", version, "--", p.File);
    public Task SwitchPack(string version, Pack p, bool on) => Ask("packs", on ? "on" : "off", "--kind", p.Kind, "--instance", version, "--", p.File);

    // Worlds, servers and screenshots

    public async Task<List<World>> Worlds(string version) => (await Rows("worlds", "list", "--json", "--instance", version)).Select(w => new World
    {
        Folder = w.Text("folder"), Name = w.Text("name"), Mode = w.Text("mode"), Version = w.Text("version"), Path = w.Text("path"),
        Icon = w.Text("icon"), Played = w.Time("last_played_ms"), Size = w.Number("size"),
    }).ToList();

    /// What is backup, copy or delete.
    public Task DoWorld(string what, string version, string folder) => Ask("worlds", what, "--instance", version, "--", folder);

    public async Task<List<Pack>> DataPacks(string version, string world) => (await Rows("worlds", "datapack-list", "--json", "--instance", version, "--", world)).Select(p => new Pack
    {
        File = p.Text("file") ?? p.Text("name"), Title = p.Text("title") ?? p.Text("name") ?? p.Text("file"), Path = p.Text("path"), Kind = "datapack", On = true,
    }).ToList();

    public Task AddDataPack(string version, string world, string file) => Ask("worlds", "datapack-add", "--instance", version, "--", world, file);
    public Task RemoveDataPack(string version, string world, string file) => Ask("worlds", "datapack-remove", "--instance", version, "--", world, file);

    public async Task<List<Server>> Servers(string version) => (await Rows("multiplayer", "list", "--json", "--instance", version))
        .Select((s, n) => new Server { Name = s.Text("name"), Address = s.Text("address"), Position = n + 1 }).ToList();

    public Task AddServer(string version, string name, string address) => Ask("multiplayer", "add", "--instance", version, "--name", name, "--", address);
    public Task RemoveServer(string version, int position) => Ask("multiplayer", "remove", "--instance", version, "--", position.ToString());

    public async Task<List<Shot>> Shots(string version) => (await Rows("screenshots", "list", "--json", "--instance", version))
        .Select(s => new Shot { Name = s.Text("name"), Path = s.Text("path") }).ToList();

    public Task DeleteShot(string version, string name) => Ask("screenshots", "delete", "--instance", version, "--", name);

    // Getting the engine

    /// Downloads the engine from its official releases. Look-alike downloads exist, so nothing
    /// else is accepted and the file must match the SHA-256 published there.
    public async Task Download(Action<int> progress)
    {
        var name = Places.EngineDownload ?? throw new PlatformNotSupportedException("the game engine isn't made for this kind of computer.");
        Directory.CreateDirectory(Places.Engine);
        var asset = Newest(Json.Parse(await Web.Text(Places.Releases ?? Releases)), name);
        var url = asset.Text("browser_download_url");
        var digest = asset.Text("digest");
        if (Places.Releases == null && !url.StartsWith(Official, StringComparison.Ordinal)) throw new InvalidDataException("the download address isn't the official one.");
        if (digest == null || !digest.StartsWith("sha256:", StringComparison.Ordinal)) throw new InvalidDataException("the release has no fingerprint to check against.");
        var file = Path.Combine(Places.Engine, name);
        try
        {
            await Web.Download(url, file, progress);
            if (await Task.Run(() => Sha256(file)) != digest[7..].ToLowerInvariant())
                throw new InvalidDataException("the download didn't match its fingerprint, so it was deleted.");
            await Task.Run(() => Unpack(file));
        }
        finally { File.Delete(file); }
    }

    static JsonNode Newest(JsonNode releases, string name) =>
        releases.Items().Where(r => r.Text("tag_name")?.StartsWith("launcher@", StringComparison.Ordinal) == true && !r.Flag("prerelease"))
            .SelectMany(r => r.Items("assets")).FirstOrDefault(a => a.Text("name") == name)
        ?? throw new InvalidDataException("the official releases have no download for this computer.");

    /// Unpacks beside its final place first, so that a stop halfway never leaves a broken engine.
    static void Unpack(string file)
    {
        var temp = Path.Combine(Places.Engine, "new");
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);
        if (file.EndsWith(".zip")) ZipFile.ExtractToDirectory(file, temp);
        else
        {
            using var gzip = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
            TarFile.ExtractToDirectory(gzip, temp, false);
        }
        var program = Places.EngineProgram.Split('/');
        var inside = Path.Combine([temp, .. program]);
        if (!File.Exists(inside)) throw new InvalidDataException("the download has no " + program[^1] + ".");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(inside, (UnixFileMode)0b111_101_101);
        var final = Path.Combine(Places.Engine, program[0]);
        if (Directory.Exists(final)) Directory.Delete(final, true);
        File.Delete(final);
        if (program.Length > 1) Directory.Move(Path.Combine(temp, program[0]), final); else File.Move(inside, final);
        Directory.Delete(temp, true);
    }

    static string Sha256(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }
}
