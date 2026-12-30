using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;

namespace BillCraft.Checks;

/// Checks SCENARIO FOLDER ENGINE: runs one scenario in a fresh folder with the engine program given.
static class Entry
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont();

    public static int Main(string[] args)
    {
        var (scenario, folder, engine) = (args[0], Path.GetFullPath(args[1]), Path.GetFullPath(args[2]));
        Report.Scenario = scenario;
        var s = new Scene(scenario, folder, engine);
        s.Prepare();
        if (scenario == "files") return Files.Check(folder) ? 0 : 1;
        using var session = HeadlessUnitTestSession.StartNew(typeof(Entry));
        return session.Dispatch(s.Play, CancellationToken.None).GetAwaiter().GetResult();
    }
}

class Scene(string scenario, string folder, string engine)
{
    readonly string state = Path.Combine(folder, "state");
    string Engine => Path.Combine(folder, "engine");
    void Touch(params string[] files) { foreach (var f in files) File.WriteAllText(Path.Combine(state, f), ""); }
    string[] Log
    {
        get
        {
            var file = Path.Combine(state, "log.txt");
            if (!File.Exists(file)) return [];
            using var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); // it may be writing
            return r.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
    }
    static bool Real(string s) => s.StartsWith("real");

    public void Prepare()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        foreach (var d in new[] { state, Engine, Path.Combine(state, "home"), Path.Combine(state, "own") }) Directory.CreateDirectory(d);
        void Env(string k, string v) => Environment.SetEnvironmentVariable(k, v);
        Env("BILLCRAFT_DATA", Path.Combine(folder, "data"));
        Env("BILLCRAFT_ENGINE", Engine);
        Env("STUB_STATE", state);
        Env("BILLCRAFT_STILL", "1"); // without a graphics card every frame of it is slow
        // A list with nothing in it: a test must never fetch the real engine by accident.
        File.WriteAllText(Path.Combine(folder, "none.json"), "[]");
        Env("BILLCRAFT_RELEASES", new Uri(Path.Combine(folder, scenario is "newplayer" or "badfile" ? "rel.json" : "none.json")).AbsoluteUri);
        // The real engine keeps everything in throwaway folders.
        Env("HORIZON_LAUNCHER_NO_SELF_UPDATE", "1");
        Env("HORIZON_LAUNCHER_HOME", Path.Combine(folder, "hl"));
        Env("HORIZON_HOME", Path.Combine(folder, "hg"));
        Env("HORIZON_LAUNCHER_LOCATION_FILE", Path.Combine(folder, "location.json"));
        Directory.CreateDirectory(Path.Combine(folder, "hl"));
        Directory.CreateDirectory(Path.Combine(folder, "hg"));

        File.WriteAllText(Path.Combine(state, "home", "options.txt"), "renderDistance:16\nrenderClouds:\"true\"\nmaxFps:120\nlang:en_us\n");
        if (scenario is "newplayer") Release(true);
        else if (scenario is "badfile") Release(false);
        else if (scenario is "realdownload") Env("BILLCRAFT_RELEASES", "");
        else if (scenario != "files") Install();
        if (scenario is "rows" or "meanwhile") Touch("two", "signedin");
        if (scenario is "rows") Touch("installed", "ready");
        if (scenario is "meanwhile") Touch("slowprep");
        if (scenario is "signin") Touch("installed");
    }

    void Install()
    {
        // A real Mac engine is a whole app; the stand-in is one program at the same place.
        if (Directory.Exists(engine)) { Copy(engine, Path.Combine(Engine, Path.GetFileName(engine))); return; }
        var to = Path.Combine(Engine, Places.EngineProgram);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(engine, to);
    }

    static void Copy(string from, string to)
    {
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var into = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(into)!);
            File.Copy(f, into);
        }
    }

    /// A release list like the official one, whose download has this system's own shape.
    void Release(bool right)
    {
        var tree = Path.Combine(folder, "tree");
        var program = Path.Combine(tree, Places.EngineProgram);
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.Copy(engine, program);
        var file = Path.Combine(folder, Places.EngineDownload);
        if (file.EndsWith(".zip")) ZipFile.CreateFromDirectory(tree, file);
        else { using var gz = new GZipStream(File.Create(file), CompressionLevel.Fastest); TarFile.CreateFromDirectory(tree, gz, false); }
        var hash = right ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) : new string('0', 64);
        File.WriteAllText(Path.Combine(folder, "rel.json"), JsonSerializer.Serialize(new object[]
        {
            new { tag_name = "nightly", prerelease = false, assets = Array.Empty<object>() },
            new { tag_name = "launcher@9", prerelease = false, assets = new[] { new { name = Places.EngineDownload, digest = "sha256:" + hash, browser_download_url = new Uri(file).AbsoluteUri } } },
        }));
    }

    public async Task<int> Play()
    {
        var window = new MainWindow();
        window.Show();
        var h = new Hand(window, Path.Combine(folder, "pictures"));
        await Hand.Rest(500);
        try
        {
            await (scenario switch
            {
                "newplayer" => NewPlayer(h), "signin" => SignIn(h), "badfile" => BadFile(h), "rows" => Rows(h), "meanwhile" => Meanwhile(h),
                "realdownload" => RealDownload(h), "realmods" => RealMods(h), "realpack" => RealPack(h), _ => throw new Exception("no such scenario"),
            });
        }
        catch (Exception e) { Report.Say(true, e + "\nasked: " + string.Join(" > ", Log.TakeLast(8))); h.Failed++; Console.WriteLine("FAIL " + e.Message); h.Picture("stopped"); }
        window.Close();
        Console.WriteLine($"{scenario}: {h.Passed} passed, {h.Failed} failed");
        Report.Say(h.Failed > 0, $"{h.Passed} passed, {h.Failed} failed");
        return h.Failed;
    }

    bool Asked(string line) => Log.Contains(line);

    async Task NewPlayer(Hand h)
    {
        await h.Expect("one button sets up and plays", () => h.Text("PlayText") == "Set up and play");
        h.Picture("first-start");
        await h.Click("Play");
        await h.Expect("downloads, then shows the sign-in code", () => h.Get<SelectableTextBlock>("Code").Text == "ABCD1234" && h.Shown("SignInPanel"));
        await Hand.Rest(500);
        h.Picture("sign-in");
        Touch("approve");
        await h.Expect("the game starts", () => h.Text("Badge") == "Playing", 25);
        await h.Expect("the window makes room", () => h.Get<Button>("Play").FindWindow().WindowState == WindowState.Minimized);
        await h.Expect("the game closes: Ready, window back", () => h.Text("Badge") == "Ready" && h.Get<Button>("Play").FindWindow().WindowState == WindowState.Normal);
        var options = Path.Combine(state, "home", "options.txt");
        await h.Expect("the mode was applied", () => File.ReadAllText(options) == "renderDistance:8\nrenderClouds:\"false\"\nmaxFps:60\nlang:en_us\n");
        File.Delete(Path.Combine(state, "log.txt"));
        await h.Click("Play");
        await h.Expect("plays again", () => h.Text("Badge") == "Playing");
        await h.Expect("and is Ready after", () => h.Text("Badge") == "Ready");
        await h.Expect("without setting up again", () => !Log.Any(l => l.StartsWith("install") || l.StartsWith("prepare") || l == "account|sign-in"), 1);
        await h.Click("Restore");
        await h.Expect("restore gives the original settings", () => File.ReadAllText(options) == "renderDistance:16\nrenderClouds:\"true\"\nmaxFps:120\nlang:en_us\n");
    }

    async Task SignIn(Hand h)
    {
        await h.Click("Play");
        await h.Expect("code shown", () => h.Shown("SignInPanel"));
        await h.Click("CancelSignIn");
        await h.Expect("cancel works", () => h.Text("Status") == "Sign-in cancelled." && h.Get<Button>("Play").IsEnabled);
        Touch("badlink");
        await h.Click("Play");
        await h.Expect("look-alike sign-in page refused", () => h.Text("Badge") == "Problem" && !h.Shown("SignInPanel") && h.Text("Status")!.Contains("wasn't Microsoft's"));
        File.Delete(Path.Combine(state, "badlink"));
        Touch("signedin");
        await h.Click("Play");
        await h.Expect("an unprepared game is prepared, then plays", () => h.Text("Badge") == "Playing", 25);
        await h.Expect("in that order", () => Log.SkipWhile(l => !l.StartsWith("play")).Select(l => l.Split('|')[0]).Take(3).SequenceEqual(["play", "prepare", "play"]), 1);
        await h.Expect("ends Ready", () => h.Text("Badge") == "Ready");
    }

    async Task BadFile(Hand h)
    {
        await h.Click("Play");
        await h.Expect("a wrong fingerprint is refused", () => h.Text("Badge") == "Problem" && h.Text("Status")!.Contains("didn't match its fingerprint"));
        await h.Expect("nothing is kept", () => !Directory.EnumerateFileSystemEntries(Engine).Any(), 2);
        await h.Expect("nothing was run", () => Log.Length == 0, 1);
    }

    async Task Rows(Hand h)
    {
        await h.Expect("the rail lists both versions", () => h.Named("My own") != null && h.Named("BillCraft 26.4") != null);
        await h.Expect("the account shows", () => h.Text("Face") == "T");
        await h.ClickNamed("My own");
        await h.Expect("choosing one shows it", () => h.Text("VersionName") == "My own" && h.Text("VersionDetail") == "1.21.11, Fabric" && h.Text("Playtime") == "1 h 6 min");
        await h.Click("CardWorlds");
        await h.Expect("worlds listed", () => h.Named("Back up World one") != null);
        await Hand.Rest(500);
        h.Picture("worlds");
        await h.ClickNamed("Back up World one");
        await h.Expect("backs up the right world", () => Asked("worlds|backup|--instance|own|--|W 1"));
        await h.ClickNamed("Delete World one");
        await h.Expect("deleting asks first", () => h.Text("AskTitle") == "Delete World one?" && !Asked("worlds|delete|--instance|own|--|W 1"));
        await Hand.Rest(400);
        h.Picture("ask");
        await h.Click("AskNo");
        await Hand.Rest(500);
        await h.Expect("cancelling deletes nothing", () => !Asked("worlds|delete|--instance|own|--|W 1"), 1);
        await h.ClickNamed("Delete World one");
        await Hand.Rest(400);
        await h.Click("AskYes");
        await h.Expect("yes deletes it", () => Asked("worlds|delete|--instance|own|--|W 1"));
        await Hand.Rest(500);
        await h.Click("ListBack");
        await h.Click("CardServers");
        await h.Expect("servers listed", () => h.Named("Join Pals") != null);
        await h.Type("ServerAddress", "mc.example.net");
        await h.Click("AddServerButton");
        await h.Expect("adds a server", () => Asked("multiplayer|add|--instance|own|--name|mc.example.net|--|mc.example.net"));
        await h.Click("GoSettings");
        await h.Type("RenameText", "New \"name\" $x");
        await h.Click("Rename");
        await h.Expect("renames, odd characters and all", () => Asked("instance|rename|--json|--|own|New \"name\" $x"));
        await Hand.Rest(500);
        h.Picture("settings");
        await h.Click("DeleteVersion");
        await h.Expect("deleting a version asks first", () => h.Text("AskTitle") == "Delete My own?");
        await Hand.Rest(400);
        await h.Click("AskYes");
        await h.Expect("then deletes it", () => Asked("instance|delete|--|own"));
        await Hand.Rest(600);
        await h.Click("GoSettings");
        await h.Expect("BillCraft's own version can't be deleted", () => !h.Shown("DeleteVersion") && h.Text("SettingsVersion") == "BillCraft 26.4", 3);
        await h.Click("GoCreate");
        await Hand.Rest(500);
        await h.Click("Create");
        await h.Expect("a new version needs a name", () => h.Text("CreateText") == "Give your version a name first.");
        h.Picture("create");
    }

    async Task Meanwhile(Hand h)
    {
        await h.Expect("ready", () => h.Named("My own") != null);
        await h.Click("Play");
        await h.Expect("setting up shows its step", () => h.Text("SetupText") == "Getting the game files ready");
        await h.Expect("and how long it has taken", () => h.Text("SetupTime") is "0:03" or "0:04");
        h.Picture("setup");
        await h.ClickNamed("My own");
        await h.Click("GoSettings");
        await h.Click("DeleteVersion");
        await Hand.Rest(400);
        await h.Click("AskYes");
        await h.Expect("deleting works during setup", () => Asked("instance|delete|--|own") && !Log.Any(l => l.StartsWith("play")));
        await h.ClickNamed("BillCraft 26.4");
        await h.Expect("the game then starts", () => h.Text("Badge") == "Playing", 40);
        await h.Click("CardWorlds");
        await h.Expect("worlds listed while playing", () => h.Named("Delete World one") != null);
        await h.ClickNamed("Delete World one");
        await h.Expect("a playing world is protected", () => h.Text("Status") == "Close BillCraft 26.4 first.");
        await h.Expect("ends Ready", () => h.Text("Badge") == "Ready");
    }

    // With the real engine, which downloads real things into the throwaway folder.

    async Task RealDownload(Hand h)
    {
        await h.Click("GoCreate");
        await h.Expect("the official engine downloads, unpacks and answers", () => h.Get<ComboBox>("NewMinecraft").ItemCount > 50, 120);
    }

    async Task RealMods(Hand h)
    {
        await h.Click("GoCreate");
        await h.Expect("Minecraft versions listed", () => h.Get<ComboBox>("NewMinecraft").ItemCount > 50, 40);
        await h.Type("NewName", "Fresh \"one\"");
        h.Get<ComboBox>("NewMinecraft").SelectedItem = "1.21.11";
        await h.Click("Create");
        await h.Expect("a version is made with speed mods", () => h.Text("Status") == "Fresh \"one\" is ready with 5 speed mods. Press Launch to play it.", 90);
        await h.Click("CardMods");
        await h.Expect("its mods are listed and known", () => h.Named("Installed Sodium") != null && h.Named("Install Mod Menu") != null, 40);
        await Hand.Rest(2500);
        h.Picture("mods");
        await h.ClickNamed("Install Mod Menu");
        await h.Expect("a mod installs", () => h.Text("Status") == "Installed Mod Menu in Fresh \"one\".", 60);
        await h.Expect("and shows", () => h.Named("Mod Menu") is ToggleSwitch { IsChecked: true }, 20);
        await h.ClickNamed("Mod Menu");
        await h.Expect("a mod switches off", () => h.Text("Status") == "Mod Menu is off." && h.Named("Mod Menu") is ToggleSwitch { IsChecked: false }, 30);
        await h.Click("KindResource");
        await h.Expect("resource packs listed", () => h.Named("Install Fresh Animations") != null, 30);
        await h.ClickNamed("Install Fresh Animations");
        await h.Expect("a resource pack installs", () => h.Text("Status")?.StartsWith("Installed Fresh Animations") == true && h.Text("OwnedCount") == "1 resource pack", 60);
    }

    async Task RealPack(Hand h)
    {
        await h.Click("GoStore");
        await h.Expect("modpacks listed", () => h.Named("Install Fabulously Optimized") != null, 40);
        await Hand.Rest(4000);
        h.Picture("store");
        await h.ClickNamed("Install Fabulously Optimized");
        await h.Expect("asks, or goes ahead when there is only one build", () => h.Shown("AskPanel") || h.Text("Badge") == "Working", 30);
        if (h.Shown("AskPanel")) { await Hand.Rest(400); h.Picture("which"); await h.Click("AskYes"); }
        await h.Expect("the whole modpack installs", () => h.Text("VersionName") == "Fabulously Optimized" && h.Text("Status")?.EndsWith("is ready to play.") == true, 150);
        await h.Expect("with its mods", () => h.Text("ModsCount") is { } t && int.TryParse(t.Split(' ')[0], out var n) && n > 20, 20);
        await Hand.Rest(1500);
        h.Picture("home");
        var home = Directory.GetDirectories(Path.Combine(folder, "hg", "instances")).Single(d => Path.GetFileName(d).StartsWith("fabulously"));
        var mods = Directory.GetFiles(Path.Combine(home, "mods")).Length;
        var v = (await new BillCraft.Engine().GameVersions()).Single(x => x.Name == "Fabulously Optimized");
        var file = Path.Combine(folder, "shared.mrpack");
        await PackExport.Write(v, file);
        var id = await new BillCraft.Engine().Import(file, null);
        var again = (await new BillCraft.Engine().GameVersions()).Single(x => x.Id == id).Home;
        await h.Expect($"exported and imported again with all {mods} mods", () => Directory.GetFiles(Path.Combine(again, "mods")).Length == mods, 1);
    }
}

static class Extra { public static Window FindWindow(this Control c) => (Window)TopLevel.GetTopLevel(c)!; }

/// Things that need no window: dropped mod files, settings files and the trash.
static class Files
{
    public static bool Check(string folder)
    {
        var good = true;
        void Expect(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "PASS " : "FAIL ") + what); }
        string Jar(string name, string entry) { var f = Path.Combine(folder, name); using (var z = ZipFile.Open(f, ZipArchiveMode.Create)) z.CreateEntry(entry); return f; }
        var home = Path.Combine(folder, "v");
        string Add(string loader, string file) { try { Jars.Add(home, loader, file); return null; } catch (InvalidDataException e) { return e.Message; } }
        var fab = Jar("fab.jar", "fabric.mod.json");
        var forge = Jar("forge.jar", "META-INF/mods.toml");
        File.WriteAllText(Path.Combine(folder, "junk.jar"), "junk");
        Expect("fabric mod into fabric", Add("fabric", fab) == null);
        Expect("fabric mod into quilt", Add("quilt", fab) == null);
        Expect("forge mod into fabric refused", Add("fabric", forge) == "forge.jar is for Forge, but this version uses Fabric.");
        Expect("a damaged file refused", Add("fabric", Path.Combine(folder, "junk.jar")) != null);
        var options = Path.Combine(home, "options.txt");
        File.WriteAllText(options, "renderDistance:16\r\nrenderClouds:true\r\nlang:x\r\n");
        var s = new GameSettings(home);
        s.Apply(Mode.Find("max"), false);
        Expect("an old game's settings keep their style", File.ReadAllText(options) == "renderDistance:6\r\nrenderClouds:false\r\nlang:x\r\n");
        s.Restore();
        Expect("restore is exact", File.ReadAllText(options) == "renderDistance:16\r\nrenderClouds:true\r\nlang:x\r\n" && !s.HasBackup);
        Expect("a missing system library is named", BillCraft.Engine.Reason(new BillCraft.Engine.Result { Code = 127, LastLine = "/x/horizon-launcher: error while loading shared libraries: libxkbcommon-x11.so.0: cannot open" }).StartsWith("the game engine needs libxkbcommon-x11.so.0, which"));
        if (!OperatingSystem.IsWindows())
        {
            var gone = Path.Combine(folder, "billcraft-check " + Guid.NewGuid() + ".jar");
            File.WriteAllText(gone, "bye");
            Places.Trash(gone);
            var bin = OperatingSystem.IsMacOS() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".Trash") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Trash", "files");
            var there = Path.Combine(bin, Path.GetFileName(gone));
            Expect("a removed file is in the trash", !File.Exists(gone) && File.ReadAllText(there) == "bye");
        }
        return good;
    }
}
