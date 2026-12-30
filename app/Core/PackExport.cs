using System.IO.Compression;
using System.Text;

namespace BillCraft;

/// Writes a version as a .mrpack, the modpack file other launchers read. Files Modrinth
/// has are listed by address; the rest are put inside. Worlds and accounts are never included.
static class PackExport
{
    static readonly string[] Linked = ["mods", "resourcepacks", "shaderpacks"];

    public static async Task Write(GameVersion v, string path)
    {
        var listed = Linked.Select(f => Path.Combine(v.Home, f)).Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f)).ToList();
        var hashes = await Task.Run(() => listed.ToDictionary(f => f, Modrinth.Hash));
        var known = listed.Count == 0 ? [] : await Modrinth.Known(hashes.Values.Distinct());
        var needs = new Dictionary<string, string> { ["minecraft"] = v.Minecraft };
        if (v.Loader != null) needs[v.Loader is "fabric" or "quilt" ? v.Loader + "-loader" : v.Loader] = v.LoaderVersion;
        var index = new
        {
            formatVersion = 1, game = "minecraft", versionId = "1.0.0", name = v.Name,
            files = listed.Where(f => known.ContainsKey(hashes[f])).Select(f => new
            {
                path = Inside(v.Home, f), hashes = known[hashes[f]]["hashes"], downloads = new[] { known[hashes[f]].Text("url") }, fileSize = known[hashes[f]].Number("size"),
            }).ToArray(),
            dependencies = needs,
        };
        var inside = listed.Where(f => !known.ContainsKey(hashes[f])).ToList();
        var config = Path.Combine(v.Home, "config");
        if (Directory.Exists(config)) inside.AddRange(Directory.GetFiles(config, "*", SearchOption.AllDirectories));
        var options = Path.Combine(v.Home, "options.txt");
        if (File.Exists(options)) inside.Add(options);
        await Task.Run(() =>
        {
            var temp = path + ".part";
            using (var zip = new ZipArchive(File.Create(temp), ZipArchiveMode.Create))
            {
                using (var s = new StreamWriter(zip.CreateEntry("modrinth.index.json").Open(), new UTF8Encoding(false))) s.Write(Json.Write(index));
                foreach (var f in inside) zip.CreateEntryFromFile(f, "overrides/" + Inside(v.Home, f));
            }
            File.Move(temp, path, true);
        });
    }

    static string Inside(string home, string file) => Path.GetRelativePath(home, file).Replace('\\', '/');
}
