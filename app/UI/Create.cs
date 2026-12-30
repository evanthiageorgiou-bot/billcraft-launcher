using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BillCraft;

/// Making a version: from scratch, or from one another launcher keeps.
public partial class MainWindow
{
    static readonly string[] Loaders = [null, "fabric", "quilt", "forge", "neoforge"];
    static readonly string[] SpeedModList = ["sodium", "lithium", "ferrite-core", "immediatelyfast", "entityculling"];
    string newLoader = "fabric";

    static bool HasSpeedMods(string loader) => loader is "fabric" or "quilt" or "neoforge";

    void SetUpCreate()
    {
        foreach (var l in Loaders)
        {
            var choice = new RadioButton { Name = "Loader-" + (l ?? "none"), Classes = { "choice" }, Content = l == null ? "None" : GameVersion.LoaderName(l), GroupName = "loader", IsChecked = l == newLoader, FontWeight = FontWeight.SemiBold, HorizontalContentAlignment = HorizontalAlignment.Center };
            choice.IsCheckedChanged += (_, _) => { if (choice.IsChecked == true) { newLoader = l; SpeedMods.IsEnabled = HasSpeedMods(l); } };
            LoaderChoices.Children.Add(choice);
        }
        ShowAll.IsCheckedChanged += (_, _) => FillMinecrafts();
        Press(CancelCreate, () => Motion.Panel(CreatePanel, false));
        Press(CreateImport, () => { Motion.Panel(CreatePanel, false); PickPack(); });
        Press(FromOthers, OpenOthers);
        Press(Create, CreateVersion);
        OnRow(PickRows, (row, action) =>
        {
            if (row.Item is Player player) { AccountPicked(player, action); return; }
            var other = (Elsewhere)row.Item;
            Motion.Panel(PickPanel, false);
            Work(async () =>
            {
                var before = versions.Select(v => v.Id).ToHashSet();
                Say("Copying " + other.Name + ". Big versions take a while...");
                await engine.Copy(other.Name);
                await LoadVersions();
                if (versions.FirstOrDefault(v => !before.Contains(v.Id)) is { } made) await GoTo(made.Id);
                return "Copied " + other.Name + ". The original is unchanged.";
            });
        });
    }

    void OpenCreate()
    {
        CreateText.Text = "";
        Motion.Panel(CreatePanel, true);
        NewName.Focus();
        if (!engine.Present) Work(async () =>
        {
            try { await GetEngine(); await LoadVersions(); FillMinecrafts(); return null; }
            catch (Exception e) { CreateText.Text = "That didn't work: " + e.Message; throw; } // the message below is behind this dialog
        });
        else if (NewMinecraft.ItemCount == 0) FillMinecrafts();
    }

    void FillMinecrafts() => Load("minecrafts", async () =>
    {
        var still = Newest("minecrafts");
        var all = await engine.Minecrafts(ShowAll.IsChecked == true);
        if (!still()) return;
        NewMinecraft.ItemsSource = all;
        NewMinecraft.SelectedIndex = 0;
    }, CreateText);

    void CreateVersion()
    {
        var name = (NewName.Text ?? "").Trim();
        var minecraft = NewMinecraft.SelectedItem as string;
        var loader = newLoader;
        CreateText.Text = name == "" ? "Give your version a name first."
            : versions.Any(v => string.Equals(v.Name, name, StringComparison.CurrentCultureIgnoreCase)) ? "You already have a version called " + name + "."
            : minecraft == null ? "The list of Minecraft versions is still loading." : "";
        if (CreateText.Text != "") return;
        var speed = HasSpeedMods(loader) && SpeedMods.IsChecked == true;
        Motion.Panel(CreatePanel, false);
        NewName.Text = "";
        Work(async () =>
        {
            Say("Making " + name + "...");
            var id = await engine.Create(name, minecraft, loader);
            var got = 0;
            if (speed)
            {
                Say("Adding speed mods to " + name + "...");
                got = (await Task.WhenAll(SpeedModList.Select(m => TryAdd(id, m)))).Count(ok => ok);
            }
            await GoTo(id);
            return name + " is ready" + (got > 0 ? " with " + got + " speed mods" : "") + ". Press Launch to play it.";
        });
    }

    /// Adds a mod unless there is none for this Minecraft version.
    async Task<bool> TryAdd(string version, string mod)
    {
        try { await engine.Add(version, mod); return true; }
        catch (InvalidOperationException) { return false; }
    }

    void OpenOthers()
    {
        Motion.Panel(CreatePanel, false);
        PickTitle.Text = "Copy from another launcher";
        PickText.Text = "Looking...";
        PickRows.ItemsSource = null;
        AddAccount.IsVisible = false;
        Motion.Panel(PickPanel, true);
        Load("pick", async () =>
        {
            var still = Newest("pick");
            var others = await engine.Others();
            if (!still()) return;
            PickText.Text = others.Count == 0 ? "No versions from other launchers were found on this computer." : "This copies the worlds, mods, packs and settings. The other launcher keeps its own.";
            PickRows.ItemsSource = others.Select(o => new Row { Title = o.Name, Detail = o.Launcher + (o.Minecraft == null ? "" : ", " + o.Minecraft), Item = o, First = "Copy" }).ToList();
            Motion.Cascade(PickRows);
        }, PickText);
    }
}
