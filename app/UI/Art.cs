using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace BillCraft;

/// Pictures: the backgrounds, drawn in code, and image files read safely.
static class Art
{
    public static readonly string[] Backgrounds = ["glow", "sunset", "ocean", "valley", "plain"];

    /// Small on purpose: stretched over the window it turns into a soft blur.
    public static Bitmap Background(string name)
    {
        if (name == "valley") return Valley();
        var c = new Pixels(96, 60);
        var (one, two) = name == "sunset" ? (0xFF7A3C, 0xD83A7C) : name == "ocean" ? (0x2FA8E0, 0x4B5BE0) : (0x4CCF6A, 0x1FA7A0);
        for (var y = 0; y < c.H; y++) for (var x = 0; x < c.W; x++)
        {
            double dx = (x - 58) / 34.0, dy = (y - 33) / 24.0, angle = Math.Atan2(dy, dx);
            var radius = Math.Sqrt(dx * dx + dy * dy) + 0.09 * Math.Sin(angle * 3 + 1) + 0.05 * Math.Sin(angle * 5);
            var light = name == "plain" ? 0 : Math.Exp(-Math.Pow((radius - 0.85) / 0.24, 2)) * (0.62 + 0.3 * Math.Sin(angle + 0.6));
            c.Set(x, y, Mix(0x141615, Mix(one, two, 0.5 + 0.5 * Math.Sin(angle * 2)), light));
        }
        return c.ToImage();
    }

    /// The block valley from the first BillCraft.
    static Bitmap Valley()
    {
        var c = new Pixels(160, 104);
        var rnd = new Random(9);
        for (var y = 0; y < c.H; y++) c.Box(0, y, c.W, 1, Mix(0x3A7480, 0x4E8C80, y / 62.0));
        c.Box(128, 11, 10, 10, 0xF0D98C);
        for (var layer = 0; layer < 2; layer++)
            for (var x = 0; x < c.W;)
            {
                var w = 4 + rnd.Next(7);
                var top = 37 + layer * 15 + rnd.Next(14);
                c.Box(x, top, w, c.H - top, Mix(0x4E8C80, 0x2C5650, 0.55 + layer * 0.45));
                x += w;
            }
        foreach (var (left, top, wide) in new[] { (-3, 68, 54), (64, 77, 38), (108, 62, 64) })
        {
            for (var y = top; y < c.H; y++) for (var x = left; x < left + wide; x++) c.Set(x, y, y < top + 2 ? 0x6FA03A : Mix(0x5A4630, 0, rnd.Next(4) * 0.07));
            if (left == 64) continue;
            var trunk = left + wide / 2;
            c.Box(trunk, top - 7, 2, 7, 0x443524);
            c.Box(trunk - 4, top - 13, 10, 7, 0x587F42);
            c.Box(trunk - 2, top - 16, 6, 3, 0x628F3E);
        }
        return c.ToImage();
    }

    /// The green square: BillCraft's own mark.
    public static Bitmap Logo()
    {
        var c = new Pixels(64, 64);
        c.Box(0, 0, 64, 64, 0x182211);
        c.Box(10, 10, 44, 44, 0xA4DC69);
        c.Box(16, 16, 32, 32, 0x182211);
        c.Box(22, 22, 20, 20, 0xA4DC69);
        return c.ToImage();
    }

    /// A picture from bytes, no wider than asked, or null when it can't be read.
    public static Bitmap Read(byte[] bytes, int width)
    {
        if (bytes == null || bytes.Length == 0) return null;
        try { return Bitmap.DecodeToWidth(new MemoryStream(bytes), width, BitmapInterpolationMode.HighQuality); }
        catch (Exception) { return null; } // a damaged picture
    }

    public static Bitmap ReadFile(string file, int width)
    {
        try { return File.Exists(file) ? Read(File.ReadAllBytes(file), width) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    static int Mix(int a, int b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        var o = 0;
        for (var s = 0; s <= 16; s += 8) o |= (int)(((a >> s) & 255) * (1 - t) + ((b >> s) & 255) * t) << s;
        return o;
    }

    class Pixels(int w, int h)
    {
        public readonly int W = w, H = h;
        readonly int[] px = new int[w * h];
        public void Set(int x, int y, int rgb) { if (x >= 0 && y >= 0 && x < W && y < H) px[y * W + x] = unchecked((int)0xFF000000) | rgb; }
        public void Box(int x, int y, int w, int h, int rgb) { for (var j = y; j < y + h; j++) for (var i = x; i < x + w; i++) Set(i, j, rgb); }

        public Bitmap ToImage()
        {
            var pin = GCHandle.Alloc(px, GCHandleType.Pinned);
            try { return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, pin.AddrOfPinnedObject(), new PixelSize(W, H), new Vector(96, 96), W * 4); }
            finally { pin.Free(); }
        }
    }
}
