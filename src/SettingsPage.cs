using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace BillCraft
{
    /// Settings: the chosen version, the background and updates.
    partial class Launcher
    {
        static readonly int[] Memories = { 2048, 4096, 6144, 8192, 12288 };
        bool showingSettings;

        void SetUpSettings()
        {
            Click("SettingsFolder", () => { if (current != null) OpenDirectory(current.Home); });
            Click("SettingsExport", ExportVersion);
            Click("Rename", () =>
            {
                var name = Find<TextBox>("RenameText").Text.Trim();
                var v = current;
                if (name == "" || name == v.Name) { Say("Type a new name first."); return; }
                WorkOn(v, async () => { await engine.Rename(v.Id, name); await LoadVersions(); ShowSettings(); return "Renamed to " + name + "."; });
            });
            var memory = Find<ComboBox>("Memory");
            memory.ItemsSource = new[] { "Automatic" }.Concat(Memories.Select(m => m / 1024 + " GB")).ToList();
            memory.SelectionChanged += delegate
            {
                if (showingSettings || memory.SelectedIndex < 1) return;
                var v = current;
                var mb = Memories[memory.SelectedIndex - 1];
                Work(async () => { await engine.Memory(v.Id, mb); v.MemoryMb = mb; return v.Name + " can use " + mb / 1024 + " GB of memory."; });
            };
            Click("DeleteVersion", () =>
            {
                var v = current;
                if (launching && launched == v.Id) { WorkOn(v, null); return; }
                Ask("Delete " + v.Name + "?", "Its worlds, mods and screenshots move to the Recycle Bin with it.", "Delete", async () =>
                {
                    await engine.Delete(v.Id);
                    wanted = null;
                    await LoadVersions();
                    SaveChoice();
                    Open("HomePage");
                    return v.Name + " is in the Recycle Bin.";
                });
            });
            Click("UpdateGame", () => Work(async () =>
            {
                await GetEngine();
                Say("Looking for updates...");
                var r = await engine.Run("update", line => Window.Dispatcher.BeginInvoke(new Action(() => { if (busy) Say(line); })));
                Check(r);
                return r.LastLine == "" ? "BillCraft 26.4 is up to date." : r.LastLine;
            }));
            foreach (var b in Art.Backgrounds) AddBackground(b, char.ToUpper(b[0]) + b.Substring(1), Art.Background(b));
            var own = new Button { Style = (Style)Window.FindResource("Flat"), Content = "Use my own picture", VerticalAlignment = VerticalAlignment.Center };
            own.Click += delegate
            {
                var pick = new Microsoft.Win32.OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.webp", Title = "Pick a background" };
                if (pick.ShowDialog(Window) != true) return;
                if (Art.ReadFile(pick.FileName, 100) == null) { Tell("That picture can't be opened.", true); return; }
                foreach (var c in Find<Panel>("Backgrounds").Children.OfType<RadioButton>()) c.IsChecked = false;
                UseBackground(pick.FileName);
            };
            Find<Panel>("Backgrounds").Children.Add(own);
        }

        void AddBackground(string id, string name, ImageSource picture)
        {
            var words = new StackPanel();
            words.Children.Add(new Border { Width = 96, Height = 56, CornerRadius = new CornerRadius(6), Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill } });
            words.Children.Add(new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 0) });
            var choice = new RadioButton { Style = (Style)Window.FindResource("Choice"), Content = words, GroupName = "background", IsChecked = background == id, Margin = new Thickness(0, 0, 10, 8) };
            AutomationProperties.SetAutomationId(choice, "Background-" + id);
            AutomationProperties.SetName(choice, name);
            choice.Checked += delegate { UseBackground(id); };
            Find<Panel>("Backgrounds").Children.Add(choice);
        }

        void UseBackground(string name)
        {
            background = name;
            ShowBackground();
            SaveChoice();
        }

        void ShowSettings()
        {
            var v = current;
            showingSettings = true;
            Find<TextBlock>("SettingsVersion").Text = v == null ? "BillCraft 26.4" : v.Name;
            Show("OwnSettings", v != null && v.Minecraft != null);
            Show("DeleteVersion", v != null && !v.BuiltIn);
            if (v != null)
            {
                Find<TextBox>("RenameText").Text = v.Name;
                Find<ComboBox>("Memory").SelectedIndex = Array.IndexOf(Memories, v.MemoryMb) + 1;
            }
            showingSettings = false;
        }
    }
}
