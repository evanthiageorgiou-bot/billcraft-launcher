using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace BillCraft
{
    /// Mod files the player downloaded themselves, such as from CurseForge.
    static class Jars
    {
        /// Copies a mod file into a version, or says why it can't work there.
        public static string Add(string home, string loader, string file)
        {
            if (!file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("mods are .jar files, and this isn't one.");
            var made = MadeFor(file);
            if (made.Length == 0) throw new InvalidDataException(Path.GetFileName(file) + " isn't a mod this can use.");
            if (!made.Contains(loader) && !(loader == "quilt" && made.Contains("fabric")))
                throw new InvalidDataException(Path.GetFileName(file) + " is for " + string.Join(" or ", made.Select(GameVersion.LoaderName)) + ", but this version uses " + GameVersion.LoaderName(loader) + ".");
            var folder = Path.Combine(home, "mods");
            Directory.CreateDirectory(folder);
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), true);
            return Path.GetFileName(file);
        }

        public class About { public string Name; public byte[] Picture; }

        /// A mod's own name and picture, or a pack's picture, read from inside its file.
        public static About Look(string file)
        {
            var about = new About();
            try
            {
                using (var jar = ZipFile.OpenRead(file))
                {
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
            if (entry.Length > 8 << 20) return new byte[0]; // no icon is that big
            using (var s = entry.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        static string[] MadeFor(string file)
        {
            try
            {
                using (var jar = ZipFile.OpenRead(file))
                {
                    var names = jar.Entries.Select(e => e.FullName).ToList();
                    return new[]
                    {
                        names.Contains("fabric.mod.json") ? "fabric" : null,
                        names.Contains("quilt.mod.json") ? "quilt" : null,
                        names.Contains("META-INF/mods.toml") || names.Contains("mcmod.info") ? "forge" : null,
                        names.Contains("META-INF/neoforge.mods.toml") ? "neoforge" : null,
                    }.Where(l => l != null).ToArray();
                }
            }
            catch (InvalidDataException) { return new string[0]; }
        }
    }
}
