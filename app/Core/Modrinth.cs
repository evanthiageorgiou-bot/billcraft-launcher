using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace BillCraft;

/// Modrinth's public catalogue: searching, pictures and whole modpacks.
static class Modrinth
{
    const string Api = "https://api.modrinth.com/v2/", Files = "https://cdn.modrinth.com/";
    public const int Page = 20;
    static readonly ConcurrentDictionary<string, Task<byte[]>> pictures = new();

    public class Found { public List<Mod> Mods; public int Total; }

    /// Kind is mod, resourcepack, shader, datapack or modpack. Anything null isn't filtered on.
    public static async Task<Found> Search(string kind, string text, string minecraft, string loader, string category, string sort, int skip)
    {
        var facets = new List<string[]> { new[] { "project_type:" + kind } };
        if (minecraft != null) facets.Add(["versions:" + minecraft]);
        if (loader != null) facets.Add(loader == "quilt" ? ["categories:quilt", "categories:fabric"] : ["categories:" + loader]);
        if (category != null) facets.Add(["categories:" + category]);
        var all = Json.Parse(await Web.Text(Api + $"search?limit={Page}&offset={skip}&index={sort}&query={Uri.EscapeDataString(text)}&facets={Uri.EscapeDataString(Json.Write(facets))}"));
        return new Found
        {
            Total = (int)all.Number("total_hits"),
            Mods = all.Items("hits").Select(h => new Mod
            {
                Id = h.Text("project_id"), Title = h.Text("title"), Summary = h.Text("description"), Author = h.Text("author"),
                Downloads = h.Number("downloads"), Page = "https://modrinth.com/" + kind + "/" + h.Text("slug"),
                Picture = h.Text("icon_url"), Banner = h.Text("featured_gallery"), Minecraft = h.Items("versions").LastOrDefault()?.GetValue<string>(),
            }).ToList(),
        };
    }

    /// A picture's bytes, or null when it can't be had.
    public static async Task<byte[]> Picture(string url)
    {
        if (url == null || !url.StartsWith("https://", StringComparison.Ordinal)) return null;
        try { return await pictures.GetOrAdd(url, u => Task.Run(() => Web.Bytes(u))); }
        catch (Exception) { pictures.TryRemove(url, out _); return null; }
    }

    /// One build of a modpack: which Minecraft it is for, and whether its makers call it finished.
    public class PackBuild { public string Minecraft; public bool Finished; public JsonNode File; }

    /// The newest build, and the newest finished one when that is for another Minecraft. Newest first.
    public static async Task<List<PackBuild>> Builds(string project, string minecraft)
    {
        var only = minecraft == null ? "" : "&game_versions=" + Uri.EscapeDataString(Json.Write(new[] { minecraft }));
        var builds = Json.Parse(await Web.Text(Api + "project/" + Uri.EscapeDataString(project) + "/version?include_changelog=false" + only)).Items().Select(v => new PackBuild
        {
            Minecraft = v.Items("game_versions").LastOrDefault()?.GetValue<string>(), Finished = v.Text("version_type") == "release",
            File = v.Items("files").FirstOrDefault(f => f.Text("filename").EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase)),
        }).Where(b => b.File != null).ToList();
        if (builds.Count == 0) throw new InvalidDataException("this modpack has no file to download.");
        var finished = builds.FirstOrDefault(b => b.Finished);
        return finished == null ? [builds[0]] : finished.Minecraft == builds[0].Minecraft ? [finished] : [builds[0], finished];
    }

    /// Downloads a modpack into a folder of its own and checks it against Modrinth's SHA-512.
    public static async Task<string> DownloadPack(PackBuild build)
    {
        var url = build.File.Text("url");
        if (!url.StartsWith(Files, StringComparison.Ordinal)) throw new InvalidDataException("the download isn't on Modrinth's own address.");
        var folder = Directory.CreateTempSubdirectory("BillCraft-").FullName;
        var path = Path.Combine(folder, "pack.mrpack");
        try
        {
            await Web.Download(url, path);
            if (await Task.Run(() => Hash(path)) != build.File["hashes"].Text("sha512")) throw new InvalidDataException("the download didn't match its fingerprint, so it was deleted.");
            return path;
        }
        catch { Directory.Delete(folder, true); throw; }
    }

    static async Task<Dictionary<string, JsonNode>> ByHash(IEnumerable<string> hashes) =>
        Json.Parse(await Web.Post(Api + "version_files", Json.Write(new { hashes = hashes.ToArray(), algorithm = "sha512" }))).AsObject().ToDictionary(p => p.Key, p => p.Value);

    /// The projects files with these SHA-512s belong to.
    public static async Task<List<string>> Projects(IEnumerable<string> hashes) => (await ByHash(hashes)).Values.Select(v => v.Text("project_id")).ToList();

    /// Where Modrinth keeps files with these SHA-512s. Files it doesn't know are left out.
    public static async Task<Dictionary<string, JsonNode>> Known(IEnumerable<string> hashes) => (await ByHash(hashes))
        .Select(p => (p.Key, File: p.Value.Items("files").FirstOrDefault(f => f["hashes"].Text("sha512") == p.Key))).Where(p => p.File != null).ToDictionary(p => p.Key, p => p.File);

    /// Icon addresses for projects that were found without them.
    public static async Task<Dictionary<string, string>> Icons(IEnumerable<string> ids) =>
        Json.Parse(await Web.Text(Api + "projects?ids=" + Uri.EscapeDataString(Json.Write(ids.ToArray())))).Items().ToDictionary(p => p.Text("id"), p => p.Text("icon_url"));

    public static string Hash(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA512.HashData(s));
    }
}
