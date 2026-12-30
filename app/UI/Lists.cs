namespace BillCraft;

/// A version's worlds, screenshots and servers.
public partial class MainWindow
{
    string listing = "worlds";
    bool listFresh;

    void SetUpLists()
    {
        Press(ListBack, () => Open(HomePage));
        Press(ListFolder, () => Places.OpenFolder(Path.Combine(current.Home, listing == "worlds" ? "saves" : "screenshots")));
        Press(AddServerButton, () =>
        {
            var address = (ServerAddress.Text ?? "").Trim();
            var name = (ServerName.Text ?? "").Trim();
            if (address == "") { Say("Type the server's address first."); return; }
            if (name == "") name = address;
            var v = current;
            WorkOn(v, async () =>
            {
                await engine.AddServer(v.Id, name, address);
                ServerAddress.Text = ServerName.Text = "";
                ShowList();
                return "Added " + name + ".";
            });
        });
        OnRow(ListRows, ListPressed);
        OnRow(Gallery, (row, action) =>
        {
            var shot = (Shot)row.Item;
            if (action == "1") { Places.Open(shot.Path); return; }
            var v = current;
            Work(async () => { await engine.DeleteShot(v.Id, shot.Name); ShowList(); return "Moved " + shot.Name + " to the " + Places.TrashName + "."; });
        });
    }

    void OpenList(string which)
    {
        if (current == null) { Say("Press Set up and play first."); return; }
        listing = which;
        Open(ListPage);
        ListTitle.Text = (which switch { "worlds" => "Worlds", "shots" => "Screenshots", _ => "Servers" }) + " in " + current.Name;
        AddServer.IsVisible = which == "servers";
        ListFolder.IsVisible = which != "servers";
        ListRows.ItemsSource = Gallery.ItemsSource = null;
        listFresh = true;
        ShowList();
    }

    void ShowList()
    {
        var v = current;
        var which = listing;
        ListText.Text = "Loading...";
        Load("list", async () =>
        {
            var still = Newest("list");
            var list = which == "shots" ? Gallery : ListRows;
            var rows = which switch
            {
                "shots" => (await engine.Shots(v.Id)).Select(s =>
                {
                    var row = new Row { Title = s.Name, First = "Open", Item = s };
                    Task.Run(() => Art.ReadFile(s.Path, 520)).ContinueWith(i => Post(() => row.Icon = i.Result));
                    return row;
                }).ToList(),
                "worlds" => (await engine.Worlds(v.Id)).Select(w => new Row
                {
                    Title = w.Name, Detail = string.Join(", ", new[] { w.Mode, w.Version, w.Size / (1 << 20) + " MB", w.Played == null ? null : "played " + Ago(w.Played.Value).ToLowerInvariant() }.Where(t => t != null)),
                    Icon = Art.ReadFile(w.Icon ?? "", 100), Item = w, First = v.Minecraft == null ? "Play" : null, Second = "Back up", Fourth = "Copy", Third = "Delete",
                }).ToList(),
                _ => (await engine.Servers(v.Id)).Select(s => new Row { Title = s.Name, Detail = s.Address, Item = s, First = "Join", Third = "Remove" }).ToList(),
            };
            if (!still()) return;
            list.ItemsSource = rows;
            if (listFresh) Motion.Cascade(list, 0, 40);
            listFresh = false;
            ListText.Text = rows.Count > 0 ? "" : which switch { "worlds" => "No worlds yet. Press Launch and make one.", "shots" => "No screenshots yet. Press F2 in the game to take one.", _ => "No servers yet. Add one above." };
        }, ListText);
    }

    void ListPressed(Row row, string action)
    {
        var v = current;
        if (row.Item is Server s)
        {
            if (action == "1") Launch("--server", s.Address);
            else WorkOn(v, async () => { await engine.RemoveServer(v.Id, s.Position); ShowList(); return "Removed " + s.Name + "."; });
            return;
        }
        var world = (World)row.Item;
        if (action == "1") { Launch("--world", world.Folder); return; }
        if (InUse(v)) return;
        if (action == "2") Work(async () => { Say("Backing up " + world.Name + "..."); await engine.DoWorld("backup", v.Id, world.Folder); return "Backed up " + world.Name + " to the version's backups folder."; });
        else if (action == "4") Work(async () => { Say("Copying " + world.Name + "..."); await engine.DoWorld("copy", v.Id, world.Folder); ShowList(); return "Copied " + world.Name + "."; });
        else Ask("Delete " + world.Name + "?", "The world moves to the " + Places.TrashName + ".", "Delete", async () => { await engine.DoWorld("delete", v.Id, world.Folder); ShowList(); return world.Name + " is in the " + Places.TrashName + "."; });
    }
}
