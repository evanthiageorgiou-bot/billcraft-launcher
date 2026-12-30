using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Input;

namespace BillCraft
{
    /// Modpacks from Modrinth. Each one becomes a version of its own.
    partial class Launcher
    {
        static readonly string[] Sorts = { "downloads", "follows", "newest", "updated" };
        static readonly string[] Categories = { null, "adventure", "challenging", "combat", "kitchen-sink", "lightweight", "magic", "multiplayer", "optimization", "quests", "technology" };
        bool storeReady;

        void SetUpStore()
        {
            Fill("StoreSort", "Most downloads", "Most followed", "Newest", "Recently updated");
            Fill("StoreLoader", new[] { "Any" }.Concat(Loaders.Skip(1).Select(GameVersion.LoaderName)).ToArray());
            Fill("StoreCategory", Categories.Select(c => c == null ? "Any" : char.ToUpper(c[0]) + c.Substring(1).Replace('-', ' ')).ToArray());
            Fill("StoreVersion", "Any");
            foreach (var box in new[] { "StoreSort", "StoreLoader", "StoreCategory", "StoreVersion" }) Find<ComboBox>(box).SelectionChanged += delegate { if (storeReady) ShowStore(0); };
            Find<TextBox>("StoreText").KeyDown += (s, e) => { if (e.Key == Key.Enter) ShowStore(0); };
            Click("StoreMore", () => ShowStore(Find<ItemsControl>("Store").Items.Count));
            Click("ImportPack", PickPack);
            OnRow("Store", (row, action) =>
            {
                var pack = (Mod)row.Item;
                if (action == "2") Browse(pack.Page); else InstallPack(row, pack);
            });
        }

        void Fill(string box, params string[] items)
        {
            Find<ComboBox>(box).ItemsSource = items;
            Find<ComboBox>(box).SelectedIndex = 0;
        }

        void OpenStore()
        {
            if (storeReady) return;
            storeReady = true;
            ShowStore(0);
            if (!engine.Present) return;
            Load("storeVersions", async () =>
            {
                var all = await engine.Minecrafts(false);
                storeReady = false; // filling the box isn't a choice
                Fill("StoreVersion", new[] { "Any" }.Concat(all).ToArray());
                storeReady = true;
            }, null);
        }

        string StoreMinecraft { get { return Find<ComboBox>("StoreVersion").SelectedIndex < 1 ? null : (string)Find<ComboBox>("StoreVersion").SelectedItem; } }

        void ShowStore(int skip)
        {
            var info = Find<TextBlock>("StoreInfo");
            var list = Find<ItemsControl>("Store");
            Show("StoreMore", false);
            if (skip == 0) { list.ItemsSource = null; info.Text = "Loading..."; }
            Load("store", async () =>
            {
                var still = Newest("store");
                var loader = Find<ComboBox>("StoreLoader").SelectedIndex;
                var found = await Modrinth.Search("modpack", Find<TextBox>("StoreText").Text.Trim(), StoreMinecraft, loader < 1 ? null : Loaders[loader],
                    Categories[Math.Max(0, Find<ComboBox>("StoreCategory").SelectedIndex)], Sorts[Math.Max(0, Find<ComboBox>("StoreSort").SelectedIndex)], skip);
                if (!still()) return;
                var rows = found.Mods.Select(m =>
                {
                    var row = new Row { Title = m.Title, Text = m.Summary, Detail = Count(m.Downloads) + " downloads, by " + m.Author, Badge = m.Minecraft, Item = m, First = "Install", Second = "Details" };
                    Modrinth.Picture(m.Picture, 90, i => row.Icon = i);
                    Modrinth.Picture(m.Banner ?? m.Picture, 350, i => row.Banner = i);
                    return row;
                }).ToList();
                var all = (skip == 0 ? new List<Row>() : list.ItemsSource.Cast<Row>()).Concat(rows).ToList();
                list.ItemsSource = all;
                Motion.Cascade(list, skip, 45);
                if (skip == 0) Find<ScrollViewer>("StoreScroll").ScrollToTop();
                info.Text = all.Count == 0 ? "No modpacks match that." : "";
                Show("StoreMore", all.Count < found.Total);
            }, info);
        }

        void InstallPack(Row row, Mod pack)
        {
            var minecraft = StoreMinecraft;
            row.First = "Checking";
            row.FirstOn = false;
            Load("pack " + pack.Id, async () =>
            {
                try
                {
                    var builds = await Modrinth.Builds(pack.Id, minecraft);
                    if (builds.Count == 1) { Work(() => InstallBuild(row, pack, builds[0])); return; }
                    row.First = "Install";
                    row.FirstOn = true;
                    Ask("Which one do you want?", pack.Title + " for Minecraft " + builds[0].Minecraft + " is still a test build, so things may break. The finished one is for " + builds[1].Minecraft + ".",
                        builds[1].Minecraft + ", finished", () => InstallBuild(row, pack, builds[1]), builds[0].Minecraft + ", test build", () => InstallBuild(row, pack, builds[0]));
                }
                catch (Exception e) { row.First = "Install"; row.FirstOn = true; Tell("That didn't work: " + e.Message, true); }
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
                var file = await Modrinth.DownloadPack(build, p => { });
                try { await ImportPack(file, await Modrinth.Bytes(pack.Picture)); }
                finally { Directory.Delete(Path.GetDirectoryName(file), true); }
            }
            finally { row.First = "Install"; row.FirstOn = true; }
            return pack.Title + " for Minecraft " + build.Minecraft + " is ready to play.";
        }
        void PickPack()
        {
            var pick = new Microsoft.Win32.OpenFileDialog { Filter = "Modpacks (*.mrpack)|*.mrpack", Title = "Import a modpack" };
            if (pick.ShowDialog(Window) == true) AddFiles(new[] { pick.FileName });
        }

        /// Turns a modpack file into a version and goes to it.
        async Task ImportPack(string file, byte[] picture = null)
        {
            var id = await engine.Import(file, line => Window.Dispatcher.BeginInvoke(new Action(() => { if (busy) Say(line); })));
            var made = (await engine.GameVersions()).First(v => v.Id == id);
            if (picture != null) File.WriteAllBytes(Path.Combine(made.Home, IconFile), picture);
            await GoTo(id);
        }

        async Task GoTo(string id)
        {
            wanted = id;
            await LoadVersions();
            SaveChoice();
            Open("HomePage");
        }
    }
}
