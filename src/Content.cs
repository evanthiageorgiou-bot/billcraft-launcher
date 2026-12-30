using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.VisualBasic.FileIO;

namespace BillCraft
{
    /// Mods, resource packs, shader packs and data packs: what a version has, and where to get more.
    partial class Launcher
    {
        string kind = "mod";
        bool settingUp, ownedFresh;
        List<Mod> added = new List<Mod>();
        HashSet<string> brought = new HashSet<string>(); // projects of mods that came with a modpack or by hand

        string From { get { return Find<RadioButton>("FromCurseForge").IsChecked == true ? "curseforge" : Find<RadioButton>("FromHorizon").IsChecked == true ? "horizon" : "modrinth"; } }
        World PackWorld { get { return Find<ComboBox>("PackWorld").SelectedItem as World; } }
        static string KindName(string k) { return k == "mod" ? "mod" : k == "resource" ? "resource pack" : k == "shader" ? "shader pack" : "data pack"; }

        void SetUpContent()
        {
            Click("ContentBack", () => Open("HomePage"));
            foreach (var k in new[] { "Mod", "Resource", "Shader", "Datapack" })
            {
                var name = k.ToLower();
                Find<RadioButton>("Kind" + k).Checked += delegate { if (!settingUp) OpenContent(name); };
            }
            foreach (var f in new[] { "FromModrinth", "FromCurseForge", "FromHorizon" }) Find<RadioButton>(f).Checked += delegate { if (!settingUp) ShowFound(0); };
            Find<TextBox>("ContentText").KeyDown += (s, e) => { if (e.Key == Key.Enter) ShowFound(0); };
            Click("FoundMore", () => ShowFound(Find<ItemsControl>("Found").Items.Count));
            Find<ComboBox>("PackWorld").DisplayMemberPath = "Name";
            Find<ComboBox>("PackWorld").SelectionChanged += delegate { if (!settingUp) ShowOwned(); };
            Click("AddFile", () =>
            {
                var pick = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Add files", Filter = kind == "mod" ? "Mods (*.jar)|*.jar" : "Packs (*.zip;*.hshader)|*.zip;*.hshader" };
                if (pick.ShowDialog(Window) == true) AddFiles(pick.FileNames);
            });
            Click("UpdateAll", () =>
            {
                var v = current;
                Work(async () => { Say("Looking for updates..."); var said = (await engine.UpdateMods(v.Id)).Trim(); ShowOwned(); return said == "" ? "Everything is up to date." : said.Split('\n').Last().Trim(); });
            });
            Click("OpenCurseForge", OpenCurseForge);
            OnRow("Owned", OwnedPressed);
            OnRow("Found", FoundPressed);
        }

        public void OpenContent(string which)
        {
            if (current == null) { Say("Press Set up and play first."); return; }
            kind = which;
            Open("ContentPage");
            settingUp = true;
            Find<RadioButton>("Kind" + char.ToUpper(which[0]) + which.Substring(1)).IsChecked = true;
            var fast = current.Minecraft == null;
            Show("FromHorizon", fast && which != "datapack");
            if (!fast && From == "horizon") Find<RadioButton>("FromModrinth").IsChecked = true;
            if (fast && which != "resource" && which != "datapack") Find<RadioButton>("FromHorizon").IsChecked = true; // made for its engine
            else if (From == "horizon") Find<RadioButton>("FromModrinth").IsChecked = true;
            settingUp = false;
            Find<TextBlock>("ContentTitle").Text = current.Name;
            Show("PackWorld", which == "datapack");
            Show("UpdateAll", which != "datapack");
            ownedFresh = true;
            ShowOwned();
            ShowFound(0);
        }

        // What the version has

        void ShowOwned()
        {
            var v = current;
            var k = kind;
            var count = Find<TextBlock>("OwnedCount");
            count.Text = "Loading...";
            Load("owned", async () =>
            {
                var still = Newest("owned");
                List<Row> rows;
                if (k == "datapack")
                {
                    var worlds = await engine.Worlds(v.Id);
                    if (!still()) return;
                    var last = PackWorld;
                    settingUp = true;
                    Find<ComboBox>("PackWorld").ItemsSource = worlds;
                    Find<ComboBox>("PackWorld").SelectedItem = worlds.FirstOrDefault(w => last != null && w.Folder == last.Folder) ?? worlds.FirstOrDefault();
                    settingUp = false;
                    if (worlds.Count == 0) { Find<ItemsControl>("Owned").ItemsSource = null; count.Text = "Data packs go into a world. Make one in the game first."; return; }
                    var packs = await engine.DataPacks(v.Id, PackWorld.Folder);
                    rows = packs.Select(p => new Row { Title = p.Title, Detail = "In " + PackWorld.Name, Item = p }).ToList();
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
                        Icon = k == "resource" && p.Path != null ? Directory.Exists(p.Path) ? Art.ReadFile(Path.Combine(p.Path, "pack.png"), 80) : Art.Read(Jars.Look(p.Path).Picture, 80) : null,
                    }).ToList());
                }
                if (!still()) return;
                Find<ItemsControl>("Owned").ItemsSource = rows;
                if (ownedFresh) Motion.Cascade(Find<ItemsControl>("Owned"), 0, 24); // not again after each change
                ownedFresh = false;
                count.Text = Many(rows.Count, KindName(k));
                brought = new HashSet<string>();
                MarkAdded();
                var loose = rows.Select(r => r.Item as string).Where(f => f != null).ToList();
                if (loose.Count == 0) return;
                var hashes = await Task.Run(() => loose.Select(Modrinth.Hash).ToList());
                var projects = await Modrinth.Projects(hashes);
                if (!still()) return;
                brought = new HashSet<string>(projects);
                MarkAdded();
            }, count);
        }

        /// Mods the engine added, then ones put in the folder by hand or by a modpack.
        static List<Row> ModRows(GameVersion v, List<Mod> added)
        {
            var mods = added.Where(m => m.File == null || !(m.File.StartsWith("resourcepacks/") || m.File.StartsWith("shaderpacks/"))).ToList();
            if (v.Minecraft == null) return mods.Select(m => new Row { Title = m.Title, Detail = m.Number, Item = m }).ToList();
            var folder = Path.Combine(v.Home, "mods");
            if (!Directory.Exists(folder)) return new List<Row>();
            var known = mods.Where(m => m.File != null).GroupBy(m => Path.GetFileName(m.File)).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            return Directory.GetFiles(folder).Where(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)).Select(f =>
            {
                var on = f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
                var name = Path.GetFileName(on ? f : f.Substring(0, f.Length - 9));
                Mod m;
                known.TryGetValue(name, out m);
                var about = Jars.Look(f);
                return new Row { Title = m != null ? m.Title : about.Name ?? Path.GetFileNameWithoutExtension(name), Detail = m != null ? m.Number : name, On = on, CanSwitch = true, Item = (object)m ?? f, Icon = Art.Read(about.Picture, 80) };
            }).OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        void OwnedPressed(Row row, string action)
        {
            var v = current;
            var world = PackWorld;
            WorkOn(v, async () =>
            {
                var file = row.Item as string;
                var pack = row.Item as Pack;
                var mod = row.Item as Mod;
                try
                {
                    if (action == "switch")
                    {
                        if (file != null) File.Move(file, row.On ? file + ".disabled" : file.Substring(0, file.Length - 9));
                        else if (pack != null) await engine.SwitchPack(v.Id, pack, !row.On);
                        else await engine.Switch(v.Id, mod.Id, !row.On);
                        return row.Title + " is " + (row.On ? "off." : "on.");
                    }
                    if (file != null) FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    else if (pack == null) await engine.Remove(v.Id, mod.Id);
                    else if (pack.Kind == "datapack") await engine.RemoveDataPack(v.Id, world.Folder, pack.File);
                    else await engine.RemovePack(v.Id, pack);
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
            var info = Find<TextBlock>("FoundText");
            var list = Find<ItemsControl>("Found");
            Show("CurseForge", from == "curseforge");
            Show("FoundMore", false);
            if (skip == 0) list.ItemsSource = null;
            info.Text = "";
            if (k == "mod" && v.Minecraft != null && v.Loader == null)
            {
                Show("CurseForge", false);
                info.Text = "This version has no mod loader, so it can't use mods. Make a new version and pick Fabric, Quilt, Forge or NeoForge.";
                Load("found", () => Task.FromResult(0), null); // drops a search still on its way
                return;
            }
            if (from == "curseforge")
            {
                Find<TextBlock>("CurseForgeText").Text = v.Minecraft == null
                    ? "CurseForge files need a version you made yourself. Press + on the left to make one."
                    : "BillCraft can't search CurseForge itself. Open it, download a " + KindName(k) + " for Minecraft " + v.Minecraft + (k == "mod" ? " with " + GameVersion.LoaderName(v.Loader) : "") + ", then drag the file onto this window.";
                Find<Button>("OpenCurseForge").IsEnabled = v.Minecraft != null;
                Load("found", () => Task.FromResult(0), null);
                return;
            }
            if (skip == 0) info.Text = "Loading...";
            Load("found", async () =>
            {
                var still = Newest("found");
                var text = Find<TextBox>("ContentText").Text.Trim();
                List<Mod> mods;
                var total = 0;
                // The fast engine knows which Java mods it can carry over, so it is asked instead.
                if (v.Minecraft == null) mods = await engine.Search(v.Id, k, k == "shader" ? "horizon" : from, text);
                else
                {
                    var found = await Modrinth.Search(k == "resource" ? "resourcepack" : k, text, v.Minecraft, k == "mod" ? v.Loader : null, null, text == "" ? "downloads" : "relevance", skip);
                    mods = found.Mods;
                    total = found.Total;
                }
                if (!still()) return;
                var rows = mods.Select(m =>
                {
                    var row = new Row { Title = m.Title, Text = m.Problem == null || m.Problem.StartsWith("Not checked yet") ? m.Summary : m.Problem, Detail = Count(m.Downloads) + " downloads, by " + m.Author, Item = m, First = "Install", Second = "Details" };
                    Modrinth.Picture(m.Picture, 100, i => row.Icon = i);
                    return row;
                }).ToList();
                var all = (skip == 0 ? new List<Row>() : list.ItemsSource.Cast<Row>()).Concat(rows).ToList();
                list.ItemsSource = all;
                Motion.Cascade(list, skip);
                if (skip == 0) Find<ScrollViewer>("FoundScroll").ScrollToTop();
                info.Text = all.Count == 0 ? "Nothing found for " + v.Name + "." : "";
                Show("FoundMore", all.Count < total);
                MarkAdded();
                if (v.Minecraft != null || from != "modrinth" || rows.Count == 0) return;
                var icons = await Modrinth.Icons(mods.Select(m => m.Id));
                foreach (var row in rows)
                {
                    string icon;
                    if (icons.TryGetValue(((Mod)row.Item).Id, out icon)) Modrinth.Picture(icon, 100, i => row.Icon = i);
                }
            }, info);
        }

        void MarkAdded()
        {
            var have = new HashSet<string>(added.Select(m => m.Id).Concat(brought));
            foreach (var row in Find<ItemsControl>("Found").Items.OfType<Row>().Where(r => r.FirstOn == have.Contains(((Mod)r.Item).Id)))
            {
                row.FirstOn = !row.FirstOn;
                row.First = row.FirstOn ? "Install" : "Installed";
            }
        }

        static string Count(long n) { return n >= 1000000 ? n / 1000000 + "M" : n >= 1000 ? n / 1000 + "K" : n.ToString(); }

        void FoundPressed(Row row, string action)
        {
            var mod = (Mod)row.Item;
            if (action == "2") { Browse(mod.Page); return; }
            var v = current;
            var k = kind;
            var world = PackWorld;
            var source = v.Minecraft == null && (k == "shader" || From == "horizon") ? "horizon" : "modrinth";
            if (launching && launched == v.Id) { WorkOn(v, null); return; }
            row.First = "Installing";
            row.FirstOn = false;
            Work(async () =>
            {
                try
                {
                    Say("Installing " + mod.Title + " and what it needs...");
                    if (k == "datapack" && world == null) world = (await engine.Worlds(v.Id)).FirstOrDefault(); // the list was still loading
                    if (k == "datapack" && world == null) throw new InvalidOperationException("data packs go into a world. Make one in the game first.");
                    await engine.Add(v.Id, mod.Id, source, k == "datapack" ? world.Folder : null);
                }
                catch { row.First = "Install"; row.FirstOn = true; throw; }
                row.First = "Installed";
                if (k != "datapack") added.Add(mod);
                if (page == "ContentPage" && current == v) ShowOwned();
                return "Installed " + mod.Title + " in " + v.Name + "." + (k == "resource" || k == "shader" ? " Switch it on in the list on the left." : "");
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
                    var type = Path.GetExtension(f).ToLowerInvariant();
                    Say("Adding " + Path.GetFileName(f) + "...");
                    if (type == ".mrpack") { await ImportPack(f); continue; }
                    if (v == null) throw new InvalidOperationException("set up BillCraft first.");
                    if (type == ".jar")
                    {
                        if (v.Loader == null) throw new InvalidOperationException("mod files need a version you made with a mod loader.");
                        await Task.Run(() => Jars.Add(v.Home, v.Loader, f));
                    }
                    else if (type != ".zip" && type != ".hshader") throw new InvalidOperationException("BillCraft doesn't know what to do with " + Path.GetFileName(f) + ".");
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
            var type = new Dictionary<string, string> { { "mod", "mc-mods" }, { "resource", "texture-packs" }, { "shader", "shaders" }, { "datapack", "data-packs" } }[kind];
            var loader = v.Loader == null || kind != "mod" ? "" : "&gameVersionTypeId=" + new Dictionary<string, int> { { "forge", 1 }, { "fabric", 4 }, { "quilt", 5 }, { "neoforge", 6 } }[v.Loader];
            Browse("https://www.curseforge.com/minecraft/search?class=" + type + "&version=" + Uri.EscapeDataString(v.Minecraft) + loader + "&search=" + Uri.EscapeDataString(Find<TextBox>("ContentText").Text.Trim()));
        }
    }
}
