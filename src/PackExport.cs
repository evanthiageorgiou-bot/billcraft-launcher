using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace BillCraft
{
    /// Writes a version as a .mrpack, the modpack file other launchers read. Files Modrinth
    /// has are listed by address; the rest are put inside. Worlds and accounts are never included.
    static class PackExport
    {
        static readonly string[] Linked = { "mods", "resourcepacks", "shaderpacks" };

        public static async Task Write(GameVersion v, string path)
        {
            var listed = Linked.Select(f => Path.Combine(v.Home, f)).Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f)).ToList();
            var hashes = await Task.Run(() => listed.ToDictionary(f => f, Modrinth.Hash));
            var known = listed.Count == 0 ? new Dictionary<string, Dictionary<string, object>>() : await Modrinth.Known(hashes.Values.Distinct());
            var needs = new Dictionary<string, string> { { "minecraft", v.Minecraft } };
            if (v.Loader != null) needs[v.Loader == "fabric" || v.Loader == "quilt" ? v.Loader + "-loader" : v.Loader] = v.LoaderVersion;
            var index = new
            {
                formatVersion = 1, game = "minecraft", versionId = "1.0.0", name = v.Name,
                files = listed.Where(f => known.ContainsKey(hashes[f])).Select(f => new
                {
                    path = Inside(v.Home, f), hashes = known[hashes[f]]["hashes"], downloads = new[] { known[hashes[f]]["url"] }, fileSize = known[hashes[f]]["size"],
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
                using (var file = File.Create(temp))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    using (var s = new StreamWriter(zip.CreateEntry("modrinth.index.json").Open(), new UTF8Encoding(false)))
                        s.Write(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(index));
                    foreach (var f in inside) zip.CreateEntryFromFile(f, "overrides/" + Inside(v.Home, f));
                }
                File.Delete(path);
                File.Move(temp, path);
            });
        }

        static string Inside(string home, string file) { return file.Substring(home.TrimEnd('\\').Length + 1).Replace('\\', '/'); }
    }
}
