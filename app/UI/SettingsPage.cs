using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BillCraft;

/// Settings: the chosen version, the background and updates.
public partial class MainWindow
{
    static readonly int[] Memories = [2048, 4096, 6144, 8192, 12288];
    bool showingSettings;

    void SetUpSettings()
    {
        Press(SettingsFolder, () => { if (current != null) Places.OpenFolder(current.Home); });
        Press(SettingsExport, ExportVersion);
        Press(Rename, () =>
        {
            var name = (RenameText.Text ?? "").Trim();
            var v = current;
            if (name == "" || name == v.Name) { Say("Type a new name first."); return; }
            WorkOn(v, async () => { await engine.Rename(v.Id, name); await LoadVersions(); ShowSettings(); return "Renamed to " + name + "."; });
        });
        Memory.ItemsSource = new[] { "Automatic" }.Concat(Memories.Select(m => m / 1024 + " GB")).ToList();
        Memory.SelectionChanged += (_, _) =>
        {
            if (showingSettings || Memory.SelectedIndex < 1) return;
            var v = current;
            var mb = Memories[Memory.SelectedIndex - 1];
            Work(async () => { await engine.Memory(v.Id, mb); v.MemoryMb = mb; return v.Name + " can use " + mb / 1024 + " GB of memory."; });
        };
        Press(DeleteVersion, () =>
        {
            var v = current;
            if (InUse(v)) return;
            Ask("Delete " + v.Name + "?", "Its worlds, mods and screenshots move to the " + Places.TrashName + " with it.", "Delete", async () =>
            {
                await engine.Delete(v.Id);
                wanted = null;
                await LoadVersions();
                SaveChoice();
                Open(HomePage);
                return v.Name + " is in the " + Places.TrashName + ".";
            });
        });
        Press(UpdateGame, () => Work(async () =>
        {
            if (launching) throw new InvalidOperationException("close the game first.");
            await GetEngine();
            Say("Looking for updates...");
            var r = await engine.Run(["update"], line => Post(() => { if (busy) Say(line); }));
            Check(r);
            return r.LastLine == "" ? "BillCraft 26.4 is up to date." : r.LastLine;
        }));
        foreach (var b in Art.Backgrounds)
        {
            var name = char.ToUpper(b[0]) + b[1..];
            var words = new StackPanel { Spacing = 7, Children =
            {
                new Border { Width = 96, Height = 56, CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = new Image { Source = Art.Background(b), Stretch = Stretch.UniformToFill } },
                new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center },
            } };
            var choice = new RadioButton { Name = "Background-" + b, Classes = { "choice" }, Content = words, GroupName = "background", IsChecked = background == b, Margin = new Thickness(0, 0, 10, 8) };
            AutomationProperties.SetName(choice, name);
            choice.IsCheckedChanged += (_, _) => { if (choice.IsChecked == true) UseBackground(b); };
            BackgroundChoices.Children.Add(choice);
        }
        var own = new Button { Content = "Use my own picture", VerticalAlignment = VerticalAlignment.Center };
        own.Click += (_, _) => PickFiles("Pick a background", "Pictures", ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp"], files =>
        {
            if (Art.ReadFile(files[0], 100) == null) { Tell("That picture can't be opened.", true); return; }
            foreach (var c in BackgroundChoices.Children.OfType<RadioButton>()) c.IsChecked = false;
            UseBackground(files[0]);
        }, false);
        BackgroundChoices.Children.Add(own);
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
        SettingsVersion.Text = v == null ? "BillCraft 26.4" : v.Name;
        OwnSettings.IsVisible = v?.Minecraft != null;
        DeleteVersion.IsVisible = v is { BuiltIn: false };
        if (v != null)
        {
            RenameText.Text = v.Name;
            Memory.SelectedIndex = Array.IndexOf(Memories, v.MemoryMb) + 1;
        }
        showingSettings = false;
    }
}
