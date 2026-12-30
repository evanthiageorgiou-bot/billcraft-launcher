using Avalonia.Controls;
using Avalonia.Input;

namespace BillCraft;

/// Modpacks from Modrinth. Each one becomes a version of its own.
public partial class MainWindow
{
    static readonly string[] Sorts = ["downloads", "follows", "newest", "updated"];
    static readonly string[] Categories = [null, "adventure", "challenging", "combat", "kitchen-sink", "lightweight", "magic", "multiplayer", "optimization", "quests", "technology"];
    bool storeReady, storeFilled;

    void SetUpStore()
    {
        Fill(StoreSort, "Most downloads", "Most followed", "Newest", "Recently updated");
        Fill(StoreLoader, ["Any", .. Loaders.Skip(1).Select(GameVersion.LoaderName)]);
        Fill(StoreCategory, Categories.Select(c => c == null ? "Any" : char.ToUpper(c[0]) + c[1..].Replace('-', ' ')).ToArray());
        Fill(StoreVersion, "Any");
        foreach (var box in new[] { StoreSort, StoreLoader, StoreCategory, StoreVersion }) box.SelectionChanged += (_, _) => { if (storeReady) ShowStore(0); };
        StoreText.KeyDown += (_, e) => { if (e.Key == Key.Enter) ShowStore(0); };
        Press(StoreMore, () => ShowStore(Store.ItemCount));
        Press(ImportFile, PickPack);
        OnRow(Store, (row, action) => { if (action == "2") Places.Browse(((Mod)row.Item).Page); else InstallPack(row, (Mod)row.Item); });
    }

    static void Fill(ComboBox box, params string[] items) { box.ItemsSource = items; box.SelectedIndex = 0; }

    void OpenStore()
    {
        if (!storeFilled && engine.Present)
        {
            storeFilled = true;
            Load("storeVersions", async () =>
            {
                try
                {
                    var all = await engine.Minecrafts(false);
                    storeReady = false; // filling the box isn't a choice
                    Fill(StoreVersion, ["Any", .. all]);
                    storeReady = true;
                }
                catch { storeFilled = false; throw; }
            }, null);
        }
        if (storeReady) return;
        storeReady = true;
        ShowStore(0);
    }

    string StoreMinecraft => StoreVersion.SelectedIndex < 1 ? null : (string)StoreVersion.SelectedItem;

    void ShowStore(int skip)
    {
        StoreMore.IsVisible = false;
        if (skip == 0) { Store.ItemsSource = null; StoreInfo.Text = "Loading..."; }
        Load("store", async () =>
        {
            var still = Newest("store");
            var found = await Modrinth.Search("modpack", (StoreText.Text ?? "").Trim(), StoreMinecraft, StoreLoader.SelectedIndex < 1 ? null : Loaders[StoreLoader.SelectedIndex],
                Categories[Math.Max(0, StoreCategory.SelectedIndex)], Sorts[Math.Max(0, StoreSort.SelectedIndex)], skip);
            if (!still()) return;
            var rows = found.Mods.Select(m =>
            {
                var row = new Row { Title = m.Title, Text = m.Summary, Detail = Count(m.Downloads) + " downloads, by " + m.Author, Badge = m.Minecraft, Item = m, First = "Install", Second = "Details" };
                Picture(m.Picture, 90, i => row.Icon = i);
                Picture(m.Banner ?? m.Picture, 350, i => row.Banner = i);
                return row;
            }).ToList();
            var all = (skip == 0 ? [] : Store.Items.OfType<Row>()).Concat(rows).ToList();
            Store.ItemsSource = all;
            Motion.Cascade(Store, skip, 45);
            if (skip == 0) StoreScroll.Offset = default;
            StoreInfo.Text = all.Count == 0 ? "No modpacks match that." : "";
            StoreMore.IsVisible = all.Count < found.Total;
        }, StoreInfo);
    }

    void InstallPack(Row row, Mod pack)
    {
        var minecraft = StoreMinecraft;
        void Ready() { row.First = "Install"; row.FirstOn = true; }
        row.First = "Checking";
        row.FirstOn = false;
        Load("pack " + pack.Id, async () =>
        {
            try
            {
                var builds = await Modrinth.Builds(pack.Id, minecraft);
                if (builds.Count == 1) { Work(() => InstallBuild(row, pack, builds[0])); return; }
                Ready();
                Ask("Which one do you want?", $"{pack.Title} for Minecraft {builds[0].Minecraft} is still a test build, so things may break. The finished one is for {builds[1].Minecraft}.",
                    builds[1].Minecraft + ", finished", () => InstallBuild(row, pack, builds[1]), builds[0].Minecraft + ", test build", () => InstallBuild(row, pack, builds[0]));
            }
            catch (Exception e) { Ready(); Tell("That didn't work: " + e.Message, true); }
        }, null);
    }

    async Task<string> InstallBuild(Row row, Mod pack, Modrinth.PackBuild build)
    {
        row.First = "Installing";
        row.FirstOn = false;
        try
        {
            await GetEngine();
            Say("Downloading " + pack.Title + "...");
            var file = await Modrinth.DownloadPack(build);
            try { await ImportPack(file, await Modrinth.Picture(pack.Picture)); }
            finally { Directory.Delete(Path.GetDirectoryName(file), true); }
        }
        finally { row.First = "Install"; row.FirstOn = true; }
        return pack.Title + " for Minecraft " + build.Minecraft + " is ready to play.";
    }

    void PickPack() => PickFiles("Import a modpack", "Modpacks", ["*.mrpack"], AddFiles, false);

    /// Turns a modpack file into a version and goes to it.
    async Task ImportPack(string file, byte[] picture = null)
    {
        var id = await engine.Import(file, line => Post(() => { if (busy) Say(line); }));
        if (picture != null) await File.WriteAllBytesAsync(Path.Combine((await engine.GameVersions()).First(v => v.Id == id).Home, IconFile), picture);
        await GoTo(id);
    }

    async Task GoTo(string id)
    {
        wanted = id;
        await LoadVersions();
        SaveChoice();
        Open(HomePage);
    }
}
