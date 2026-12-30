using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace BillCraft;

/// Mod files: adding ones the player downloaded, and reading what a file says about itself.
static class Jars
{
    /// Copies a mod file into a version, or says why it can't work there.
    public static void Add(string home, string loader, string file)
    {
        var name = Path.GetFileName(file);
        if (!file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("mods are .jar files, and this isn't one.");
        var made = MadeFor(file);
        if (made.Length == 0) throw new InvalidDataException(name + " isn't a mod this can use.");
        if (!made.Contains(loader) && !(loader == "quilt" && made.Contains("fabric")))
            throw new InvalidDataException($"{name} is for {string.Join(" or ", made.Select(GameVersion.LoaderName))}, but this version uses {GameVersion.LoaderName(loader)}.");
        var folder = Path.Combine(home, "mods");
        Directory.CreateDirectory(folder);
        File.Copy(file, Path.Combine(folder, name), true);
    }

    static string[] MadeFor(string file)
    {
        try
        {
            using var jar = ZipFile.OpenRead(file);
            bool Has(string entry) => jar.GetEntry(entry) != null;
            return new[]
            {
                Has("fabric.mod.json") ? "fabric" : null, Has("quilt.mod.json") ? "quilt" : null,
                Has("META-INF/mods.toml") || Has("mcmod.info") ? "forge" : null, Has("META-INF/neoforge.mods.toml") ? "neoforge" : null,
            }.Where(l => l != null).ToArray();
        }
        catch (InvalidDataException) { return []; }
    }

    public class About { public string Name; public byte[] Picture; }

    /// A mod's own name and picture, or a pack's picture, read from inside its file.
    public static About Look(string file)
    {
        var about = new About();
        try
        {
            using var jar = ZipFile.OpenRead(file);
            var picture = "pack.png";
            var fabric = jar.GetEntry("fabric.mod.json") ?? jar.GetEntry("quilt.mod.json");
            var forge = jar.GetEntry("META-INF/neoforge.mods.toml") ?? jar.GetEntry("META-INF/mods.toml");
            if (fabric != null)
            {
                var text = Encoding.UTF8.GetString(Bytes(fabric));
                about.Name = First(text, "\"name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                picture = First(text, "\"icon\"\\s*:\\s*\"([^\"]+)\"") ?? First(text, "\"icon\"\\s*:\\s*\\{[^}]*\"([^\"]+\\.png)\"") ?? picture;
            }
            else if (forge != null)
            {
                var text = Encoding.UTF8.GetString(Bytes(forge));
                about.Name = First(text, "displayName\\s*=\\s*[\"']([^\"'\\r\\n]+)");
                picture = First(text, "logoFile\\s*=\\s*[\"']([^\"'\\r\\n]+)") ?? picture;
            }
            var entry = jar.GetEntry(picture.Replace("./", "").TrimStart('/'));
            if (entry != null) about.Picture = Bytes(entry);
        }
        catch (InvalidDataException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return about;
    }

    static string First(string text, string pattern)
    {
        var m = Regex.Match(text, pattern);
        if (!m.Success) return null;
        try { return Regex.Unescape(m.Groups[1].Value); }
        catch (ArgumentException) { return m.Groups[1].Value; }
    }

    static byte[] Bytes(ZipArchiveEntry entry)
    {
        if (entry.Length > 8 << 20) return []; // no icon is that big
        using var s = entry.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }
}
