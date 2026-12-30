using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace BillCraft;

/// The home page of a version, and the graphics modes on it.
public partial class MainWindow
{
    void SetUpHome()
    {
        Press(Play, () => Launch());
        Press(PlaySettings, () => Open(SettingsPage));
        Press(OpenFolder, () => { if (current != null) Places.OpenFolder(current.Home); });
        Press(Export, ExportVersion);
        Press(CardMods, () => OpenContent("mod"));
        Press(CardPacks, () => OpenContent("resource"));
        Press(CardShaders, () => OpenContent("shader"));
        Press(CardShots, () => OpenList("shots"));
        Press(CardWorlds, () => OpenList("worlds"));
        Press(CardServers, () => OpenList("servers"));
        Press(Restore, RestoreSettings);
        Steady.IsCheckedChanged += (_, _) => SaveChoice();
        foreach (var m in Mode.All)
        {
            var words = new StackPanel { Spacing = 3, Children =
            {
                new TextBlock { Text = m.Title, FontWeight = FontWeight.SemiBold, FontSize = 15 },
                new TextBlock { Text = m.Blurb, FontSize = 12, Classes = { "soft" }, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = m.Value("renderDistance") + " chunks", FontSize = 12 },
            } };
            var choice = new RadioButton { Name = "Mode-" + m.Id, Classes = { "choice" }, Content = words, GroupName = "mode", IsChecked = m == mode, HorizontalContentAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(choice, m.Title + ". " + m.Blurb);
            choice.IsCheckedChanged += (_, _) => { if (choice.IsChecked == true) { mode = m; SaveChoice(); } };
            Modes.Children.Add(choice);
        }
    }

    void ShowHome()
    {
        var v = current;
        VersionName.Text = v == null ? "BillCraft 26.4" : v.Name;
        VersionDetail.Text = v == null ? "26.4, fast engine" : v.Detail;
        Playtime.Text = v == null || v.PlayedSeconds < 60 ? "Not played yet" : v.PlayedSeconds < 3600 ? v.PlayedSeconds / 60 + " min" : v.PlayedSeconds / 3600 + " h " + v.PlayedSeconds % 3600 / 60 + " min";
        LastPlayed.Text = v?.LastPlayed == null ? "Never" : Ago(v.LastPlayed.Value);
        Refresh();
        foreach (var t in new[] { ModsCount, WorldsCount, PacksCount, ShadersCount, ServersCount }) t.Text = "";
        ModFaces.ItemsSource = ShotFaces.ItemsSource = null;
        NoShots.IsVisible = true;
        if (v == null) return;
        Load("home", async () =>
        {
            var still = Newest("home");
            var seen = await Task.Run(() => LookAround(v));
            if (!still()) return;
            WorldsCount.Text = Many(seen.Worlds, "world");
            PacksCount.Text = Many(seen.Packs, "pack");
            ShadersCount.Text = Many(seen.Shaders, "shader pack");
            if (v.Minecraft != null) ModsCount.Text = v.Loader == null ? "This version has no mod loader" : Many(seen.Mods.Count, "mod");
            ShotFaces.ItemsSource = seen.Shots;
            NoShots.IsVisible = seen.Shots.Count == 0;
            ModFaces.ItemsSource = seen.Mods.Take(16).ToList();
            Motion.Cascade(ModFaces, 0, 22);
            Motion.Cascade(ShotFaces, 0, 60);
            var servers = engine.Servers(v.Id);
            if (v.Minecraft == null)
            {
                var mods = await engine.Added(v.Id);
                if (!still()) return;
                var rows = mods.Where(m => m.File?.StartsWith("resourcepacks/") != true).Select(m => new Row { Title = m.Title }).ToList();
                ModsCount.Text = Many(rows.Count, "mod");
                ModFaces.ItemsSource = rows;
            }
            var count = (await servers).Count;
            if (still()) ServersCount.Text = Many(count, "server");
        }, null);
    }

    class Around { public int Worlds, Packs, Shaders; public List<Row> Mods, Shots; }

    /// Counts what is in a version's folder. Reading files is quicker than asking the engine.
    static Around LookAround(GameVersion v)
    {
        string[] Files(string f) { var d = Path.Combine(v.Home, f); return Directory.Exists(d) ? Directory.GetFileSystemEntries(d) : []; }
        int Packs(string f) => Files(f).Count(p => Directory.Exists(p) || Ends(p, ".zip") || Ends(p, ".hshader"));
        return new Around
        {
            Worlds = Files("saves").Count(w => File.Exists(Path.Combine(w, "level.dat"))), Packs = Packs("resourcepacks"), Shaders = Packs("shaderpacks"),
            Mods = Files("mods").Where(m => Ends(m, ".jar")).Order().Select((m, n) =>
            {
                var about = n < 16 ? Jars.Look(m) : new Jars.About();
                return new Row { Title = about.Name ?? Path.GetFileNameWithoutExtension(m), Icon = Art.Read(about.Picture, 60) };
            }).ToList(),
            Shots = Files("screenshots").Where(s => Ends(s, ".png")).OrderByDescending(File.GetLastWriteTime).Take(3).Select(s => new Row { Title = Path.GetFileName(s), Icon = Art.ReadFile(s, 480) }).ToList(),
        };
    }

    static bool Ends(string file, string with) => file.EndsWith(with, StringComparison.OrdinalIgnoreCase);
    static string Many(int n, string what) => n == 0 ? "No " + what + "s yet" : n + " " + what + (n == 1 ? "" : "s");
    static string Count(long n) => n >= 1000000 ? n / 1000000 + "M" : n >= 1000 ? n / 1000 + "K" : n.ToString();

    static string Ago(DateTime then)
    {
        var t = DateTime.Now - then;
        return t.TotalMinutes < 2 ? "Just now" : t.TotalHours < 1 ? (int)t.TotalMinutes + " min ago" : t.TotalHours < 24 ? (int)t.TotalHours + " h ago" : t.TotalDays < 2 ? "Yesterday" : then.ToString("d MMM yyyy");
    }

    void RestoreSettings()
    {
        if (current == null || InUse(current)) return;
        SettingsOf(current).Restore();
        Refresh();
        Say("Your old settings are back. Pressing Launch applies a mode again.");
    }

    async void ExportVersion()
    {
        var v = current;
        if (v == null) return;
        var picked = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export " + v.Name, SuggestedFileName = string.Concat(v.Name.Split(Path.GetInvalidFileNameChars())) + ".mrpack", DefaultExtension = "mrpack",
            FileTypeChoices = [new FilePickerFileType("Modpack") { Patterns = ["*.mrpack"] }],
        });
        if (picked?.TryGetLocalPath() is { } file) ExportTo(v, file);
    }

    void ExportTo(GameVersion v, string file) => Work(async () =>
    {
        Say("Exporting " + v.Name + "...");
        if (v.Minecraft == null) await engine.Export(v.Id, file); else await PackExport.Write(v, file);
        return "Saved " + Path.GetFileName(file) + ". Worlds aren't included.";
    });
}
