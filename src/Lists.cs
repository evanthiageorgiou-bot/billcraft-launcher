using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Controls;

namespace BillCraft
{
    /// A version's worlds, screenshots and servers.
    partial class Launcher
    {
        string listing = "worlds";
        bool listFresh;

        void SetUpLists()
        {
            Click("ListBack", () => Open("HomePage"));
            Click("ListFolder", () => OpenDirectory(Path.Combine(current.Home, listing == "worlds" ? "saves" : "screenshots")));
            Click("AddServerButton", () =>
            {
                var address = Find<TextBox>("ServerAddress").Text.Trim();
                var name = Find<TextBox>("ServerName").Text.Trim();
                if (address == "") { Say("Type the server's address first."); return; }
                var v = current;
                Work(async () =>
                {
                    await engine.AddServer(v.Id, name == "" ? address : name, address);
                    Find<TextBox>("ServerAddress").Text = Find<TextBox>("ServerName").Text = "";
                    ShowList();
                    return "Added " + (name == "" ? address : name) + ".";
                });
            });
            OnRow("ListRows", ListPressed);
            OnRow("Gallery", (row, action) =>
            {
                var shot = (Shot)row.Item;
                if (action == "1") { Process.Start(shot.Path); return; }
                var v = current;
                Work(async () => { await engine.DeleteShot(v.Id, shot.Name); ShowList(); return "Moved " + shot.Name + " to the Recycle Bin."; });
            });
        }

        public void OpenList(string which)
        {
            if (current == null) { Say("Press Set up and play first."); return; }
            listing = which;
            Open("ListPage");
            Find<TextBlock>("ListTitle").Text = (which == "worlds" ? "Worlds" : which == "shots" ? "Screenshots" : "Servers") + " in " + current.Name;
            Show("AddServer", which == "servers");
            Show("ListFolder", which != "servers");
            Find<ItemsControl>("ListRows").ItemsSource = null;
            Find<ItemsControl>("Gallery").ItemsSource = null;
            listFresh = true;
            ShowList();
        }

        void ShowList()
        {
            var v = current;
            var which = listing;
            var info = Find<TextBlock>("ListText");
            info.Text = "Loading...";
            Load("list", async () =>
            {
                var still = Newest("list");
                if (which == "shots")
                {
                    var shots = await engine.Shots(v.Id);
                    if (!still()) return;
                    Find<ItemsControl>("Gallery").ItemsSource = shots.Select(s =>
                    {
                        var row = new Row { Title = s.Name, First = "Open", Item = s };
                        System.Threading.Tasks.Task.Run(() => { var i = Art.ReadFile(s.Path, 520); Window.Dispatcher.BeginInvoke(new Action(() => row.Icon = i)); });
                        return row;
                    }).ToList();
                    if (listFresh) Motion.Cascade(Find<ItemsControl>("Gallery"), 0, 45);
                    listFresh = false;
                    info.Text = shots.Count == 0 ? "No screenshots yet. Press F2 in the game to take one." : "";
                    return;
                }
                Row[] rows;
                if (which == "worlds")
                    rows = (await engine.Worlds(v.Id)).Select(w => new Row
                    {
                        Title = w.Name, Detail = string.Join(", ", new[] { w.Mode, w.Version, w.Size / (1 << 20) + " MB", w.Played == null ? null : "played " + Ago(w.Played.Value).ToLower() }.Where(t => t != null)),
                        Icon = Art.ReadFile(w.Icon ?? "", 100), Item = w, First = v.Minecraft == null ? "Play" : null, Second = "Back up", Fourth = "Copy", Third = "Delete",
                    }).ToArray();
                else
                    rows = (await engine.Servers(v.Id)).Select((s, n) => new Row { Title = s.Name, Detail = s.Address, Item = new KeyValue { Position = n + 1, Server = s }, First = "Join", Third = "Remove" }).ToArray();
                if (!still()) return;
                Find<ItemsControl>("ListRows").ItemsSource = rows;
                if (listFresh) Motion.Cascade(Find<ItemsControl>("ListRows"));
                listFresh = false;
                info.Text = rows.Length > 0 ? "" : which == "worlds" ? "No worlds yet. Press Launch and make one." : "No servers yet. Add one above.";
            }, info);
        }

        class KeyValue { public int Position; public Server Server; }

        void ListPressed(Row row, string action)
        {
            var v = current;
            var world = row.Item as World;
            if (world != null)
            {
                if (action == "1") Launch(" --world " + Engine.Quote(world.Folder));
                else if (action == "2") WorkOn(v, async () => { Say("Backing up " + world.Name + "..."); await engine.DoWorld("backup", v.Id, world.Folder); return "Backed up " + world.Name + " to the version's backups folder."; });
                else if (action == "4") WorkOn(v, async () => { Say("Copying " + world.Name + "..."); await engine.DoWorld("copy", v.Id, world.Folder); ShowList(); return "Copied " + world.Name + "."; });
                else if (launching && launched == v.Id) WorkOn(v, null);
                else Ask("Delete " + world.Name + "?", "The world moves to the Recycle Bin.", "Delete", async () => { await engine.DoWorld("delete", v.Id, world.Folder); ShowList(); return world.Name + " is in the Recycle Bin."; });
                return;
            }
            var server = (KeyValue)row.Item;
            if (action == "1") Launch(" --server " + Engine.Quote(server.Server.Address));
            else Work(async () => { await engine.RemoveServer(v.Id, server.Position); ShowList(); return "Removed " + server.Server.Name + "."; });
        }
    }
}
