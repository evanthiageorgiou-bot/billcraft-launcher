using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace BillCraft
{
    /// Making a version: from scratch, or from one another launcher keeps.
    partial class Launcher
    {
        static readonly string[] Loaders = { null, "fabric", "quilt", "forge", "neoforge" };
        static readonly string[] SpeedModList = { "sodium", "lithium", "ferrite-core", "immediatelyfast", "entityculling" };
        string newLoader = "fabric";

        static bool HasSpeedMods(string loader) { return loader == "fabric" || loader == "quilt" || loader == "neoforge"; }

        void SetUpCreate()
        {
            foreach (var l in Loaders)
            {
                var choice = new RadioButton { Style = (Style)Window.FindResource("Choice"), Content = l == null ? "None" : GameVersion.LoaderName(l), GroupName = "loader", IsChecked = l == newLoader, FontWeight = FontWeights.SemiBold };
                AutomationProperties.SetAutomationId(choice, "Loader-" + (l ?? "none"));
                var picked = l;
                choice.Checked += delegate { newLoader = picked; Find<CheckBox>("SpeedMods").IsEnabled = HasSpeedMods(picked); };
                Find<Panel>("LoaderChoices").Children.Add(choice);
            }
            Find<CheckBox>("ShowAll").Checked += delegate { FillMinecrafts(); };
            Find<CheckBox>("ShowAll").Unchecked += delegate { FillMinecrafts(); };
            Click("CancelCreate", () => Show("CreatePanel", false));
            Click("CreateImport", () => { Show("CreatePanel", false); PickPack(); });
            Click("FromOthers", OpenOthers);
            Click("Create", CreateVersion);
            OnRow("PickRows", (row, action) =>
            {
                var player = row.Item as Player;
                if (player != null) { AccountPicked(player, action); return; }
                var other = (Elsewhere)row.Item;
                Show("PickPanel", false);
                Work(async () =>
                {
                    var before = versions.Select(v => v.Id).ToList();
                    Say("Copying " + other.Name + ". Big versions take a while...");
                    await engine.Copy(other.Name, null);
                    await LoadVersions();
                    var made = versions.FirstOrDefault(v => !before.Contains(v.Id));
                    if (made != null) await GoTo(made.Id);
                    return "Copied " + other.Name + ". The original is unchanged.";
                });
            });
        }

        public void OpenCreate()
        {
            Find<TextBlock>("CreateText").Text = "";
            Show("CreatePanel", true);
            Find<TextBox>("NewName").Focus();
            if (!engine.Present) Work(async () => { await GetEngine(); await LoadVersions(); FillMinecrafts(); return ""; });
            else if (Find<ComboBox>("NewMinecraft").Items.Count == 0) FillMinecrafts();
        }

        void FillMinecrafts()
        {
            var box = Find<ComboBox>("NewMinecraft");
            Load("minecrafts", async () =>
            {
                var still = Newest("minecrafts");
                var all = await engine.Minecrafts(Find<CheckBox>("ShowAll").IsChecked == true);
                if (!still()) return;
                box.ItemsSource = all;
                box.SelectedIndex = 0;
            }, Find<TextBlock>("CreateText"));
        }

        void CreateVersion()
        {
            var name = Find<TextBox>("NewName").Text.Trim();
            var minecraft = (string)Find<ComboBox>("NewMinecraft").SelectedItem;
            var loader = newLoader;
            var problem = name == "" ? "Give your version a name first."
                : versions.Any(v => string.Equals(v.Name, name, StringComparison.CurrentCultureIgnoreCase)) ? "You already have a version called " + name + "."
                : minecraft == null ? "The list of Minecraft versions is still loading." : "";
            Find<TextBlock>("CreateText").Text = problem;
            if (problem != "") return;
            var speed = HasSpeedMods(loader) && Find<CheckBox>("SpeedMods").IsChecked == true;
            Show("CreatePanel", false);
            Find<TextBox>("NewName").Text = "";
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
            Show("CreatePanel", false);
            Find<TextBlock>("PickTitle").Text = "Copy from another launcher";
            Find<TextBlock>("PickText").Text = "Looking...";
            Find<ItemsControl>("PickRows").ItemsSource = null;
            Show("AddAccount", false);
            Show("PickPanel", true);
            Load("pick", async () =>
            {
                var still = Newest("pick");
                var others = await engine.Others();
                if (!still()) return;
                Find<TextBlock>("PickText").Text = others.Count == 0 ? "No versions from other launchers were found on this PC." : "This copies the worlds, mods, packs and settings. The other launcher keeps its own.";
                Find<ItemsControl>("PickRows").ItemsSource = others.Select(o => new Row { Title = o.Name, Detail = o.Launcher + (o.Minecraft == null ? "" : ", " + o.Minecraft), Item = o, First = "Copy" }).ToList();
                Motion.Cascade(Find<ItemsControl>("PickRows"));
            }, Find<TextBlock>("PickText"));
        }
    }
}
