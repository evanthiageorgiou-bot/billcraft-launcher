using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.VisualBasic.FileIO;

namespace BillCraft
{
    /// What a line in a list shows, and what its buttons act on.
    class Row
    {
        public string Title { get; set; }
        public string Detail { get; set; }
        public string Text { get; set; }
        public bool Chosen { get; set; }
        public bool FirstOn { get; set; }
        public string First { get; set; }
        public string Second { get; set; }
        public string Third { get; set; }
        public string FirstName { get { return First + " " + Title; } }
        public string SecondName { get { return Second + " " + Title; } }
        public string ThirdName { get { return Third + " " + Title; } }
        public GameVersion Version;
        public Mod Mod;
        public string LooseFile; // a mod file the engine didn't add
        public bool On;
        public Row() { FirstOn = true; }
    }

    /// The My versions and Mods pages.
    partial class Launcher
    {
        static readonly string[] Loaders = { null, "fabric", "quilt", "forge", "neoforge" };
        static readonly string[] SpeedModList = { "sodium", "lithium", "ferrite-core", "immediatelyfast", "entityculling" };

        List<GameVersion> versions = new List<GameVersion>();
        TextBlock versionsStatus, modsStatus;
        ComboBox modsFor, newLoader, newMinecraft;
        string deleting;
        bool filling;

        GameVersion Current { get { return versions.FirstOrDefault(v => v.Selected); } }
        GameVersion ModsVersion { get { return modsFor.SelectedItem as GameVersion; } }

        void SetUpPages()
        {
            versionsStatus = Find<TextBlock>("VersionsStatus");
            modsStatus = Find<TextBlock>("ModsStatus");
            modsFor = Find<ComboBox>("ModsFor");
            newLoader = Find<ComboBox>("NewLoader");
            newMinecraft = Find<ComboBox>("NewMinecraft");

            Find<RadioButton>("GoPlay").Checked += delegate { ShowPage("PlayPage"); };
            Find<RadioButton>("GoVersions").Checked += delegate { ShowPage("VersionsPage"); Work(OpenVersions, versionsStatus); };
            Find<RadioButton>("GoMods").Checked += delegate { ShowPage("ModsPage"); Work(OpenMods, modsStatus); };

            foreach (var l in Loaders) newLoader.Items.Add(l == null ? "None" : GameVersion.LoaderName(l));
            newLoader.SelectionChanged += delegate { Find<CheckBox>("SpeedMods").IsEnabled = HasSpeedMods(Loaders[newLoader.SelectedIndex]); };
            newLoader.SelectedIndex = 1;
            RoutedEventHandler list = delegate { Work(FillMinecrafts, versionsStatus); };
            Find<CheckBox>("ShowAll").Checked += list;
            Find<CheckBox>("ShowAll").Unchecked += list;
            Find<Button>("Create").Click += delegate { Work(CreateVersion, versionsStatus); };
            Find<ItemsControl>("VersionList").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(VersionClicked));

            foreach (var tab in new[] { "TabModrinth", "TabCurseForge", "TabAdded" })
                Find<RadioButton>(tab).Checked += delegate { Work(FillMods, modsStatus); };
            modsFor.SelectionChanged += delegate { if (!filling) Work(FillMods, modsStatus); };
            Find<Button>("SearchMods").Click += delegate { SearchModrinth(); };
            Find<TextBox>("ModText").KeyDown += (s, e) => { if (e.Key == Key.Enter) SearchModrinth(); };
            Find<ItemsControl>("ModList").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(ModClicked));
            Find<Button>("OpenCurseForge").Click += delegate { Guard(OpenCurseForge); };
            Find<Button>("AddFile").Click += delegate
            {
                var pick = new Microsoft.Win32.OpenFileDialog { Filter = "Mods (*.jar)|*.jar", Multiselect = true, Title = "Add downloaded mods" };
                if (pick.ShowDialog(Window) == true) AddFiles(pick.FileNames);
            };
            Window.AllowDrop = true;
            Window.Drop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && Find<FrameworkElement>("ModsPage").IsVisible) AddFiles(files);
            };
        }

        static bool HasSpeedMods(string loader) { return loader == "fabric" || loader == "quilt" || loader == "neoforge"; }

        void ShowPage(string name)
        {
            foreach (var page in new[] { "PlayPage", "VersionsPage", "ModsPage" })
                Find<FrameworkElement>(page).Visibility = page == name ? Visibility.Visible : Visibility.Collapsed;
        }

        async Task LoadVersions()
        {
            versions = await engine.GameVersions();
            var now = Current;
            if (now != null) settings = new GameSettings(now.BuiltIn && TestGameDir != null ? TestGameDir : now.Home);
            ShowMode();
        }

        // My versions

        async Task<string> OpenVersions()
        {
            await GetEngine();
            if (versions.Count > 0) ShowVersions(); // what is known, while it is checked
            await Task.WhenAll(FillVersions(), newMinecraft.Items.Count == 0 ? FillMinecrafts() : Task.FromResult(""));
            return "";
        }

        async Task FillVersions()
        {
            await LoadVersions();
            ShowVersions();
        }

        void ShowVersions()
        {
            Find<ItemsControl>("VersionList").ItemsSource = versions.Select(v => new Row
            {
                Title = v.Name, Detail = v.Detail, Chosen = v.Selected, Version = v,
                First = v.Selected ? "Chosen" : "Choose", FirstOn = !v.Selected, Second = "Mods",
                Third = v.BuiltIn ? null : deleting == v.Id ? "Really delete?" : "Delete",
            }).ToList();
        }

        async Task<string> FillMinecrafts()
        {
            var all = Find<CheckBox>("ShowAll").IsChecked == true;
            newMinecraft.ItemsSource = await engine.Minecrafts(all);
            newMinecraft.SelectedIndex = 0;
            return "";
        }

        async Task<string> CreateVersion()
        {
            var name = Find<TextBox>("NewName").Text.Trim();
            if (name == "") return "Give your version a name first.";
            if (versions.Any(v => string.Equals(v.Name, name, StringComparison.CurrentCultureIgnoreCase))) return "You already have a version called " + name + ".";
            var loader = Loaders[newLoader.SelectedIndex];
            versionsStatus.Text = "Making " + name + "...";
            var id = await engine.Create(name, (string)newMinecraft.SelectedItem, loader);
            var added = 0;
            if (HasSpeedMods(loader) && Find<CheckBox>("SpeedMods").IsChecked == true)
                foreach (var mod in SpeedModList)
                {
                    versionsStatus.Text = "Adding speed mods... " + (added + 1) + " of " + SpeedModList.Length;
                    try { await engine.Add(id, mod); added++; }
                    catch (InvalidOperationException) { } // not made for this Minecraft version
                }
            await engine.Select(id);
            await FillVersions();
            Find<TextBox>("NewName").Text = "";
            return name + " is ready" + (added > 0 ? " with " + added + " speed mods" : "") + ". Go to Play to start it.";
        }

        void VersionClicked(object sender, RoutedEventArgs e)
        {
            var button = (Button)e.OriginalSource;
            var v = ((Row)button.DataContext).Version;
            var action = (string)button.Tag;
            if (action == "1") Work(async () => { await engine.Select(v.Id); await FillVersions(); return v.Name + " will start when you press Play."; }, versionsStatus);
            else if (action == "2") { modsFor.Tag = v.Id; Find<RadioButton>("GoMods").IsChecked = true; }
            else if (deleting != v.Id) { deleting = v.Id; ShowVersions(); versionsStatus.Text = "Deleting " + v.Name + " also moves its worlds and mods to the Recycle Bin."; }
            else Work(async () =>
            {
                deleting = null;
                await engine.Delete(v.Id);
                await FillVersions();
                return v.Name + " is in the Recycle Bin.";
            }, versionsStatus);
        }

        // Mods

        async Task<string> OpenMods()
        {
            await GetEngine();
            if (versions.Count == 0) await LoadVersions();
            filling = true;
            var wanted = modsFor.Tag as string ?? (ModsVersion == null ? null : ModsVersion.Id);
            modsFor.Tag = null;
            modsFor.ItemsSource = versions;
            modsFor.SelectedItem = versions.FirstOrDefault(v => v.Id == wanted) ?? Current;
            filling = false;
            return await FillMods();
        }

        void SearchModrinth()
        {
            var tab = Find<RadioButton>("TabModrinth");
            if (tab.IsChecked == true) Work(FillMods, modsStatus); else tab.IsChecked = true;
        }

        static bool TakesMods(GameVersion v) { return v.Minecraft == null || v.Loader != null; }

        async Task<string> FillMods()
        {
            var v = ModsVersion;
            var list = Find<ItemsControl>("ModList");
            var curse = Find<RadioButton>("TabCurseForge").IsChecked == true;
            Find<Border>("CurseForge").Visibility = curse ? Visibility.Visible : Visibility.Collapsed;
            Find<ScrollViewer>("ModScroll").Visibility = curse ? Visibility.Collapsed : Visibility.Visible;
            if (v == null) return "";
            if (curse)
            {
                Find<TextBlock>("CurseForgeText").Text = v.Loader == null
                    ? "CurseForge mods need one of your own versions with a mod loader. Make one in My versions, or pick one at the top of this page."
                    : "BillCraft can't search CurseForge itself, so this takes two steps. Open CurseForge and download a mod for Minecraft " + v.Minecraft + " with "
                        + GameVersion.LoaderName(v.Loader) + ". Then add the file here, or drag it onto this window.";
                Find<Button>("OpenCurseForge").IsEnabled = Find<Button>("AddFile").IsEnabled = v.Loader != null;
                return "";
            }
            list.ItemsSource = null;
            if (!TakesMods(v)) return v.Name + " has no mod loader, so it can't use mods. Make a version with Fabric, Quilt, Forge or NeoForge.";
            modsStatus.Text = "Loading...";
            var adding = engine.Added(v.Id);
            if (Find<RadioButton>("TabAdded").IsChecked == true)
            {
                var added = await adding;
                var rows = added.Select(m => AddedRow(v, m)).Concat(LooseRows(v, added)).ToList();
                list.ItemsSource = rows;
                return rows.Count == 0 ? "No mods yet. Find some in Modrinth or CurseForge." : rows.Count + (rows.Count == 1 ? " mod" : " mods") + " in " + v.Name;
            }
            var searching = engine.Search(v.Id, Find<TextBox>("ModText").Text.Trim());
            await Task.WhenAll(adding, searching);
            var found = searching.Result;
            var have = new HashSet<string>(adding.Result.Select(m => m.Id));
            list.ItemsSource = found.Select(m => new Row
            {
                Title = m.Title, Detail = "by " + m.Author + ", " + Count(m.Downloads) + " downloads", Text = m.Problem ?? m.Summary, Mod = m,
                First = have.Contains(m.Id) ? "Added" : "Add", FirstOn = !have.Contains(m.Id), Second = "Details",
            }).ToList();
            Find<ScrollViewer>("ModScroll").ScrollToTop();
            return found.Count == 0 ? "Nothing on Modrinth matches that for " + v.Name + "." : "From Modrinth, made for " + v.Name;
        }

        static string Count(long n) { return n >= 1000000 ? n / 1000000 + "M" : n >= 1000 ? n / 1000 + "K" : n.ToString(); }

        static Row AddedRow(GameVersion v, Mod m)
        {
            var on = m.File == null || !File.Exists(Path.Combine(v.Home, m.File + ".disabled"));
            return new Row { Title = m.Title, Detail = (on ? "" : "Off. ") + m.Number, Mod = m, On = on, First = v.Minecraft == null ? null : on ? "Turn off" : "Turn on", Second = "Details", Third = "Remove" };
        }

        /// Mod files that were put in the folder by hand.
        static IEnumerable<Row> LooseRows(GameVersion v, List<Mod> added)
        {
            var folder = Path.Combine(v.Home, "mods");
            if (v.Minecraft == null || !Directory.Exists(folder)) return new Row[0];
            var known = new HashSet<string>(added.Select(m => Path.GetFileName(m.File ?? "")), StringComparer.OrdinalIgnoreCase);
            return Directory.GetFiles(folder).Where(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase))
                .Select(f => new { File = f, On = f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) })
                .Select(f => new { f.File, f.On, Name = Path.GetFileName(f.On ? f.File : f.File.Substring(0, f.File.Length - 9)) })
                .Where(f => !known.Contains(f.Name))
                .Select(f => new Row { Title = Path.GetFileNameWithoutExtension(f.Name), Detail = (f.On ? "" : "Off. ") + "Added from a file", LooseFile = f.File, On = f.On, First = f.On ? "Turn off" : "Turn on", Third = "Remove" });
        }

        void ModClicked(object sender, RoutedEventArgs e)
        {
            var button = (Button)e.OriginalSource;
            var row = (Row)button.DataContext;
            var v = ModsVersion;
            var action = (string)button.Tag;
            if (action == "2")
            {
                if (row.Mod.Page != null && row.Mod.Page.StartsWith("https://", StringComparison.Ordinal)) Guard(() => Process.Start(row.Mod.Page));
                return;
            }
            Work(async () =>
            {
                string done;
                if (action == "3")
                {
                    if (row.LooseFile != null) FileSystem.DeleteFile(row.LooseFile, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    else await engine.Remove(v.Id, row.Mod.Id);
                    done = "Removed " + row.Title + ".";
                }
                else if (row.First == "Add")
                {
                    modsStatus.Text = "Adding " + row.Title + " and what it needs...";
                    await engine.Add(v.Id, row.Mod.Id);
                    row.First = "Added";
                    row.FirstOn = false;
                    Find<ItemsControl>("ModList").Items.Refresh(); // keeps the place in the list
                    return "Added " + row.Title + " to " + v.Name + ".";
                }
                else
                {
                    if (row.LooseFile != null) File.Move(row.LooseFile, row.On ? row.LooseFile + ".disabled" : row.LooseFile.Substring(0, row.LooseFile.Length - 9));
                    else await engine.Switch(v.Id, row.Mod.Id, !row.On);
                    done = row.Title + " is " + (row.On ? "off." : "on.");
                }
                await FillMods();
                return done;
            }, modsStatus);
        }

        void AddFiles(string[] files)
        {
            var v = ModsVersion;
            Work(async () =>
            {
                if (v == null || v.Loader == null) throw new InvalidOperationException("mod files need one of your own versions with a mod loader.");
                foreach (var f in files) Jars.Add(v.Home, v.Loader, f);
                Find<RadioButton>("TabAdded").IsChecked = true;
                await FillMods();
                return "Added " + (files.Length == 1 ? Path.GetFileName(files[0]) : files.Length + " files") + " to " + v.Name + ".";
            }, modsStatus);
        }

        void OpenCurseForge()
        {
            var v = ModsVersion;
            var type = new Dictionary<string, int> { { "forge", 1 }, { "fabric", 4 }, { "quilt", 5 }, { "neoforge", 6 } }[v.Loader];
            Process.Start("https://www.curseforge.com/minecraft/search?class=mc-mods&version=" + Uri.EscapeDataString(v.Minecraft) + "&gameVersionTypeId=" + type
                + "&search=" + Uri.EscapeDataString(Find<TextBox>("ModText").Text.Trim()));
        }
    }
}
