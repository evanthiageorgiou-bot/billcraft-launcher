using Avalonia.Controls;
using Avalonia.Input;

namespace BillCraft;

/// Mods, resource packs, shader packs and data packs: what a version has, and where to get more.
public partial class MainWindow
{
    string kind = "mod";
    bool settingUp, ownedFresh;
    List<Mod> added = [];
    HashSet<string> brought = []; // projects of mods that came with a modpack or by hand

    string From => FromCurseForge.IsChecked == true ? "curseforge" : FromHorizon.IsChecked == true ? "horizon" : "modrinth";
    World PackWorld => PackWorldBox.SelectedItem as World;
    static string KindName(string k) => k switch { "mod" => "mod", "resource" => "resource pack", "shader" => "shader pack", _ => "data pack" };

    void SetUpContent()
    {
        Press(ContentBack, () => Open(HomePage));
        foreach (var (tab, name) in new[] { (KindMod, "mod"), (KindResource, "resource"), (KindShader, "shader"), (KindDatapack, "datapack") })
            tab.IsCheckedChanged += (_, _) => { if (!settingUp && tab.IsChecked == true) OpenContent(name); };
        foreach (var tab in new[] { FromModrinth, FromCurseForge, FromHorizon }) tab.IsCheckedChanged += (_, _) => { if (!settingUp && tab.IsChecked == true) ShowFound(0); };
        ContentText.KeyDown += (_, e) => { if (e.Key == Key.Enter) ShowFound(0); };
        Press(FoundMore, () => ShowFound(Found.ItemCount));
        PackWorldBox.SelectionChanged += (_, _) => { if (!settingUp) ShowOwned(); };
        Press(AddFile, () => PickFiles("Add files", kind == "mod" ? "Mods" : "Packs", kind == "mod" ? ["*.jar"] : ["*.zip", "*.hshader"], AddFiles));
        Press(UpdateAll, () =>
        {
            var v = current;
            WorkOn(v, async () => { Say("Looking for updates..."); var said = (await engine.UpdateMods(v.Id)).Trim(); ShowOwned(); return said == "" ? "Everything is up to date." : said.Split('\n').Last().Trim(); });
        });
        Press(CurseForgeOpen, OpenCurseForge);
        OnRow(Owned, OwnedPressed);
        OnRow(Found, FoundPressed);
    }

    void OpenContent(string which)
    {
        if (current == null) { Say("Press Set up and play first."); return; }
        kind = which;
        Open(ContentPage);
        settingUp = true;
        (which switch { "mod" => KindMod, "resource" => KindResource, "shader" => KindShader, _ => KindDatapack }).IsChecked = true;
        var fast = current.Minecraft == null;
        FromHorizon.IsVisible = fast && which != "datapack";
        if (fast && (which == "mod" || which == "shader")) FromHorizon.IsChecked = true; // made for its engine
        else if (From == "horizon") FromModrinth.IsChecked = true;
        settingUp = false;
        ContentTitle.Text = current.Name;
        PackWorldBox.IsVisible = which == "datapack";
        UpdateAll.IsVisible = which != "datapack";
        ownedFresh = true;
        ShowOwned();
        ShowFound(0);
    }

    // What the version has

    void ShowOwned()
    {
        var v = current;
        var k = kind;
        OwnedCount.Text = "Loading...";
        Load("owned", async () =>
        {
            var still = Newest("owned");
            List<Row> rows;
            if (k == "datapack")
            {
                var worlds = await engine.Worlds(v.Id);
                if (!still()) return;
                var last = PackWorld?.Folder;
                settingUp = true;
                PackWorldBox.ItemsSource = worlds;
                PackWorldBox.SelectedItem = worlds.FirstOrDefault(w => w.Folder == last) ?? worlds.FirstOrDefault();
                settingUp = false;
                if (PackWorld is not { } world) { Owned.ItemsSource = null; OwnedCount.Text = "Data packs go into a world. Make one in the game first."; return; }
                rows = (await engine.DataPacks(v.Id, world.Folder)).Select(p => new Row { Title = p.Title, Detail = "In " + world.Name, Item = p }).ToList();
            }
            else if (k == "mod")
            {
                added = await engine.Added(v.Id);
                rows = await Task.Run(() => ModRows(v, added));
            }
            else
            {
                var list = engine.Added(v.Id);
                var packs = await engine.Packs(v.Id, k);
                added = await list;
                rows = await Task.Run(() => packs.Select(p => new Row
                {
                    Title = Path.GetFileNameWithoutExtension(p.Title), Detail = p.On ? "On" : "Off", On = p.On, CanSwitch = true, Item = p,
                    Icon = k != "resource" || p.Path == null ? null : Directory.Exists(p.Path) ? Art.ReadFile(Path.Combine(p.Path, "pack.png"), 80) : Art.Read(Jars.Look(p.Path).Picture, 80),
                }).ToList());
            }
            if (!still()) return;
            Owned.ItemsSource = rows;
            if (ownedFresh) Motion.Cascade(Owned, 0, 24); // not again after each change
            ownedFresh = false;
            OwnedCount.Text = Many(rows.Count, KindName(k));
            brought = [];
            MarkAdded();
            var loose = rows.Select(r => r.Item as string).Where(f => f != null).ToList();
            if (loose.Count == 0) return;
            var projects = await Modrinth.Projects(await Task.Run(() => loose.Select(Modrinth.Hash).ToList()));
            if (!still()) return;
            brought = [.. projects];
            MarkAdded();
        }, OwnedCount);
    }

    /// Mods the engine added, then ones put in the folder by hand or by a modpack.
    static List<Row> ModRows(GameVersion v, List<Mod> added)
    {
        var mods = added.Where(m => m.File == null || !(m.File.StartsWith("resourcepacks/") || m.File.StartsWith("shaderpacks/"))).ToList();
        if (v.Minecraft == null) return mods.Select(m => new Row { Title = m.Title, Detail = m.Number, Item = m }).ToList();
        var folder = Path.Combine(v.Home, "mods");
        if (!Directory.Exists(folder)) return [];
        var known = mods.Where(m => m.File != null).GroupBy(m => Path.GetFileName(m.File)).ToDictionary(g => g.Key, g => g.First());
        return Directory.GetFiles(folder).Where(f => Ends(f, ".jar") || Ends(f, ".jar.disabled")).Select(f =>
        {
            var on = Ends(f, ".jar");
            var name = Path.GetFileName(on ? f : f[..^9]);
            var m = known.GetValueOrDefault(name);
            var about = Jars.Look(f);
            return new Row { Title = m?.Title ?? about.Name ?? Path.GetFileNameWithoutExtension(name), Detail = m != null ? m.Number : name, On = on, CanSwitch = true, Item = (object)m ?? f, Icon = Art.Read(about.Picture, 80) };
        }).OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    void OwnedPressed(Row row, string action)
    {
        var v = current;
        var world = PackWorld;
        if (InUse(v)) { ShowOwned(); return; }
        Work(async () =>
        {
            try
            {
                if (action == "switch")
                {
                    if (row.Item is string f) File.Move(f, row.On ? f + ".disabled" : f[..^9]);
                    else if (row.Item is Pack p) await engine.SwitchPack(v.Id, p, !row.On);
                    else await engine.Switch(v.Id, ((Mod)row.Item).Id, !row.On);
                    return row.Title + " is " + (row.On ? "off." : "on.");
                }
                if (row.Item is string file) Places.Trash(file);
                else if (row.Item is Mod mod) await engine.Remove(v.Id, mod.Id);
                else if (row.Item is Pack { Kind: "datapack" } d) await engine.RemoveDataPack(v.Id, world.Folder, d.File);
                else await engine.RemovePack(v.Id, (Pack)row.Item);
                return "Removed " + row.Title + ".";
            }
            finally { ShowOwned(); }
        });
    }

    // Where to get more

    void ShowFound(int skip)
    {
        var v = current;
        var k = kind;
        var from = From;
        var noLoader = k == "mod" && v.Minecraft != null && v.Loader == null;
        CurseForge.IsVisible = from == "curseforge" && !noLoader;
        FoundMore.IsVisible = false;
        if (skip == 0) Found.ItemsSource = null;
        FoundText.Text = "";
        if (noLoader || from == "curseforge")
        {
            Load("found", () => Task.CompletedTask, null); // drops a search still on its way
            if (noLoader) { FoundText.Text = "This version has no mod loader, so it can't use mods. Make a new version and pick Fabric, Quilt, Forge or NeoForge."; return; }
            CurseForgeText.Text = v.Minecraft == null ? "CurseForge files need a version you made yourself. Press + on the left to make one."
                : "BillCraft can't search CurseForge itself. Open it, download a " + KindName(k) + " for Minecraft " + v.Minecraft + (k == "mod" ? " with " + GameVersion.LoaderName(v.Loader) : "") + ", then drag the file onto this window.";
            CurseForgeOpen.IsEnabled = v.Minecraft != null;
            return;
        }
        if (skip == 0) FoundText.Text = "Loading...";
        Load("found", async () =>
        {
            var still = Newest("found");
            var text = (ContentText.Text ?? "").Trim();
            List<Mod> mods;
            var total = 0;
            // The fast engine knows which Java mods it can carry over, so it is asked instead.
            if (v.Minecraft == null) mods = await engine.Search(v.Id, k, k == "shader" ? "horizon" : from, text);
            else
            {
                var found = await Modrinth.Search(k == "resource" ? "resourcepack" : k, text, v.Minecraft, k == "mod" ? v.Loader : null, null, text == "" ? "downloads" : "relevance", skip);
                (mods, total) = (found.Mods, found.Total);
            }
            if (!still()) return;
            var rows = mods.Select(m =>
            {
                var row = new Row { Title = m.Title, Text = m.Problem == null || m.Problem.StartsWith("Not checked yet") ? m.Summary : m.Problem, Detail = Count(m.Downloads) + " downloads, by " + m.Author, Item = m, First = "Install", Second = "Details" };
                Picture(m.Picture, 100, i => row.Icon = i);
                return row;
            }).ToList();
            var all = (skip == 0 ? [] : Found.Items.OfType<Row>()).Concat(rows).ToList();
            Found.ItemsSource = all;
            if (skip == 0) FoundScroll.Offset = default;
            Motion.Cascade(Found, skip);
            FoundText.Text = all.Count == 0 ? "Nothing found for " + v.Name + "." : "";
            FoundMore.IsVisible = all.Count < total;
            MarkAdded();
            if (v.Minecraft != null || from != "modrinth" || rows.Count == 0) return;
            var icons = await Modrinth.Icons(mods.Select(m => m.Id));
            foreach (var row in rows) Picture(icons.GetValueOrDefault(((Mod)row.Item).Id), 100, i => row.Icon = i);
        }, FoundText);
    }

    /// Shows a picture from the internet when it arrives. One that can't be had leaves the initials.
    static async void Picture(string url, int width, Action<Avalonia.Media.Imaging.Bitmap> show)
    {
        var bytes = await Modrinth.Picture(url);
        if (bytes != null) show(await Task.Run(() => Art.Read(bytes, width)));
    }

    void MarkAdded()
    {
        var have = added.Select(m => m.Id).Concat(brought).ToHashSet();
        foreach (var row in Found.Items.OfType<Row>().Where(r => r.FirstOn == have.Contains(((Mod)r.Item).Id)))
        {
            row.FirstOn = !row.FirstOn;
            row.First = row.FirstOn ? "Install" : "Installed";
        }
    }

    void FoundPressed(Row row, string action)
    {
        var mod = (Mod)row.Item;
        if (action == "2") { Places.Browse(mod.Page); return; }
        var v = current;
        var k = kind;
        var world = PackWorld;
        var source = v.Minecraft == null && (k == "shader" || From == "horizon") ? "horizon" : "modrinth";
        if (InUse(v)) return;
        row.First = "Installing";
        row.FirstOn = false;
        Work(async () =>
        {
            try
            {
                Say("Installing " + mod.Title + " and what it needs...");
                if (k == "datapack") world ??= (await engine.Worlds(v.Id)).FirstOrDefault() // the list was still loading
                    ?? throw new InvalidOperationException("data packs go into a world. Make one in the game first.");
                await engine.Add(v.Id, mod.Id, source, k == "datapack" ? world.Folder : null);
            }
            catch { row.First = "Install"; row.FirstOn = true; throw; }
            row.First = "Installed";
            if (k != "datapack") added.Add(mod);
            if (page == "ContentPage" && current == v) ShowOwned();
            return "Installed " + mod.Title + " in " + v.Name + "." + (k is "resource" or "shader" ? " Switch it on in the list on the left." : "");
        });
    }

    /// Files dropped on the window or picked: each goes where its type belongs.
    void AddFiles(string[] files)
    {
        var v = current;
        var world = page == "ContentPage" && kind == "datapack" ? PackWorld : null;
        Work(async () =>
        {
            await GetEngine();
            foreach (var f in files)
            {
                var name = Path.GetFileName(f);
                Say("Adding " + name + "...");
                if (Ends(f, ".mrpack")) { await ImportPack(f); continue; }
                if (v == null) throw new InvalidOperationException("set up BillCraft first.");
                if (launching && launched == v.Id) throw new InvalidOperationException("close " + v.Name + " first.");
                if (Ends(f, ".jar"))
                {
                    if (v.Loader == null) throw new InvalidOperationException("mod files need a version you made with a mod loader.");
                    await Task.Run(() => Jars.Add(v.Home, v.Loader, f));
                }
                else if (!Ends(f, ".zip") && !Ends(f, ".hshader")) throw new InvalidOperationException("BillCraft doesn't know what to do with " + name + ".");
                else if (world != null) await engine.AddDataPack(v.Id, world.Folder, f);
                else await engine.AddPack(v.Id, f);
            }
            if (page == "ContentPage") ShowOwned(); else if (page == "HomePage") ShowHome();
            return "Added " + (files.Length == 1 ? Path.GetFileName(files[0]) : files.Length + " files") + ".";
        });
    }

    void OpenCurseForge()
    {
        var v = current;
        var type = kind switch { "mod" => "mc-mods", "resource" => "texture-packs", "shader" => "shaders", _ => "data-packs" };
        var loader = kind != "mod" ? "" : "&gameVersionTypeId=" + v.Loader switch { "forge" => 1, "fabric" => 4, "quilt" => 5, _ => 6 };
        Places.Browse("https://www.curseforge.com/minecraft/search?class=" + type + "&version=" + Uri.EscapeDataString(v.Minecraft) + loader + "&search=" + Uri.EscapeDataString((ContentText.Text ?? "").Trim()));
    }
}
