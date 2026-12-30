using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace BillCraft
{
    /// The home page of a version, and the graphics modes on it.
    partial class Launcher
    {
        void SetUpHome()
        {
            Click("Play", () => Work(() => Play("")));
            Click("PlaySettings", () => Open("SettingsPage"));
            Click("OpenFolder", () => { if (current != null) OpenDirectory(current.Home); });
            Click("Export", ExportVersion);
            Click("CardMods", () => OpenContent("mod"));
            Click("CardPacks", () => OpenContent("resource"));
            Click("CardShaders", () => OpenContent("shader"));
            Click("CardShots", () => OpenList("shots"));
            Click("CardWorlds", () => OpenList("worlds"));
            Click("CardServers", () => OpenList("servers"));
            Click("Restore", RestoreSettings);
            Find<CheckBox>("Steady").Checked += delegate { SaveChoice(); };
            Find<CheckBox>("Steady").Unchecked += delegate { SaveChoice(); };
            foreach (var m in Mode.All)
            {
                var words = new StackPanel();
                words.Children.Add(new TextBlock { Text = m.Title, FontWeight = FontWeights.SemiBold, FontSize = 15 });
                words.Children.Add(new TextBlock { Text = m.Blurb, FontSize = 12, Foreground = (Brush)Window.FindResource("Soft"), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
                words.Children.Add(new TextBlock { Text = m.Value("renderDistance") + " chunks", FontSize = 12, Margin = new Thickness(0, 3, 0, 0) });
                var choice = new RadioButton { Style = (Style)Window.FindResource("Choice"), Content = words, GroupName = "mode", IsChecked = m == mode, HorizontalContentAlignment = HorizontalAlignment.Left };
                AutomationProperties.SetAutomationId(choice, "Mode-" + m.Id);
                AutomationProperties.SetName(choice, m.Title + ". " + m.Blurb);
                var picked = m;
                choice.Checked += delegate { mode = picked; SaveChoice(); };
                Find<Panel>("Modes").Children.Add(choice);
            }
        }

        void ShowHome()
        {
            var v = current;
            Find<TextBlock>("VersionName").Text = v == null ? "BillCraft 26.4" : v.Name;
            Find<TextBlock>("VersionDetail").Text = v == null ? "26.4, fast engine" : v.Detail;
            Find<TextBlock>("Playtime").Text = v == null || v.PlayedSeconds < 60 ? "Not played yet" : v.PlayedSeconds < 3600 ? v.PlayedSeconds / 60 + " min" : v.PlayedSeconds / 3600 + " h " + v.PlayedSeconds % 3600 / 60 + " min";
            Find<TextBlock>("LastPlayed").Text = v == null || v.LastPlayed == null ? "Never" : Ago(v.LastPlayed.Value);
            Refresh();
            foreach (var n in new[] { "ModsCount", "WorldsCount", "PacksCount", "ShadersCount", "ServersCount" }) Find<TextBlock>(n).Text = "";
            Find<ItemsControl>("ModFaces").ItemsSource = null;
            Find<ItemsControl>("ShotFaces").ItemsSource = null;
            Show("NoShots", true);
            if (v == null) return;
            Load("home", async () =>
            {
                var still = Newest("home");
                var seen = await Task.Run(() => LookAround(v));
                if (!still()) return;
                Find<TextBlock>("WorldsCount").Text = Many(seen.Worlds, "world");
                Find<TextBlock>("PacksCount").Text = Many(seen.Packs, "pack");
                Find<TextBlock>("ShadersCount").Text = Many(seen.Shaders, "shader pack");
                if (v.Minecraft != null) Find<TextBlock>("ModsCount").Text = v.Loader == null ? "This version has no mod loader" : Many(seen.Mods.Count, "mod");
                Find<ItemsControl>("ShotFaces").ItemsSource = seen.Shots;
                Show("NoShots", seen.Shots.Count == 0);
                Find<ItemsControl>("ModFaces").ItemsSource = seen.Mods.Take(18).ToList();
                Motion.Cascade(Find<ItemsControl>("ModFaces"), 0, 22);
                Motion.Cascade(Find<ItemsControl>("ShotFaces"), 0, 60);
                var servers = engine.Servers(v.Id);
                if (v.Minecraft == null)
                {
                    var mods = await engine.Added(v.Id);
                    if (!still()) return;
                    var rows = mods.Where(m => m.File == null || !m.File.StartsWith("resourcepacks/")).Select(m => new Row { Title = m.Title }).ToList();
                    Find<TextBlock>("ModsCount").Text = Many(rows.Count, "mod");
                    Find<ItemsControl>("ModFaces").ItemsSource = rows;
                }
                var count = (await servers).Count;
                if (still()) Find<TextBlock>("ServersCount").Text = Many(count, "server");
            }, null);
        }

        class Around { public int Worlds, Packs, Shaders; public List<Row> Mods, Shots; }

        /// Counts what is in a version's folder. Reading files is quicker than asking the engine.
        static Around LookAround(GameVersion v)
        {
            Func<string, IEnumerable<string>> files = f => { var d = Path.Combine(v.Home, f); return Directory.Exists(d) ? Directory.GetFileSystemEntries(d) : new string[0]; };
            Func<string, int> packs = f => files(f).Count(p => Directory.Exists(p) || p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".hshader", StringComparison.OrdinalIgnoreCase));
            return new Around
            {
                Worlds = files("saves").Count(w => File.Exists(Path.Combine(w, "level.dat"))), Packs = packs("resourcepacks"), Shaders = packs("shaderpacks"),
                Mods = files("mods").Where(m => m.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)).Select((m, n) =>
                {
                    var about = n < 18 ? Jars.Look(m) : new Jars.About();
                    return new Row { Title = about.Name ?? Path.GetFileNameWithoutExtension(m), Icon = Art.Read(about.Picture, 60) };
                }).ToList(),
                Shots = files("screenshots").Where(s => s.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).OrderByDescending(File.GetLastWriteTime).Take(3).Select(s => new Row { Title = Path.GetFileName(s), Icon = Art.ReadFile(s, 480) }).ToList(),
            };
        }

        static string Many(int n, string what) { return n == 0 ? "No " + what + "s yet" : n + " " + what + (n == 1 ? "" : "s"); }

        static string Ago(DateTime then)
        {
            var t = DateTime.Now - then;
            return t.TotalMinutes < 2 ? "Just now" : t.TotalHours < 1 ? (int)t.TotalMinutes + " min ago" : t.TotalHours < 24 ? (int)t.TotalHours + " h ago" : t.TotalDays < 2 ? "Yesterday" : then.ToString("d MMM yyyy");
        }

        void RestoreSettings()
        {
            if (GameRunning) { Say("Close the game first, then restore your old settings."); return; }
            settings.Restore();
            Refresh();
            Say("Your old settings are back. Pressing Launch applies a mode again.");
        }

        void ExportVersion()
        {
            var v = current;
            if (v == null) return;
            var pick = new Microsoft.Win32.SaveFileDialog { Filter = "Modpack (*.mrpack)|*.mrpack", FileName = string.Concat(v.Name.Split(Path.GetInvalidFileNameChars())) + ".mrpack", Title = "Export " + v.Name };
            if (pick.ShowDialog(Window) != true) return;
            Work(async () =>
            {
                Say("Exporting " + v.Name + "...");
                if (v.Minecraft == null) await engine.Export(v.Id, pick.FileName); else await PackExport.Write(v, pick.FileName);
                return "Saved " + Path.GetFileName(pick.FileName) + ". Worlds aren't included.";
            });
        }
    }
}
