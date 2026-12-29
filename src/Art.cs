using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BillCraft
{
    /// Original block scenery, drawn in code.
    static class Art
    {
        /// The dim valley behind the window.
        public static ImageSource Scene()
        {
            var c = new Pixels(160, 104);
            Valley(c, 0x3A7480, 0x4E8C80, 0x2C5650, 0x6FA03A, 0x5A4630, 0xF0D98C, 0.0);
            return c.ToImage();
        }

        /// The picture on a mode's card, in that mode's colours.
        public static ImageSource Card(string mode)
        {
            var c = new Pixels(53, 84);
            if (mode == "max") Valley(c, 0xB06A3C, 0x9A5A48, 0x5E3140, 0xD98A3A, 0x4A2A2E, 0xFFD27A, 0.75);
            else if (mode == "smooth") Valley(c, 0x4C8C94, 0x67A394, 0x2F5F55, 0x7FB23C, 0x55452E, 0xF4E3A1, 0.75);
            else Valley(c, 0x9A6AA8, 0x7C74B0, 0x3E4672, 0x4FA6C0, 0x2C4458, 0xFFCFF6, 0.75);
            return c.ToImage();
        }

        /// Sky with a square sun, a blocky skyline and three grassy ledges with trees.
        static void Valley(Pixels c, int skyTop, int skyLow, int far, int grass, int dirt, int sun, double fade)
        {
            var rnd = new Random(9);
            for (var y = 0; y < c.H; y++) c.Box(0, y, c.W, 1, Mix(skyTop, skyLow, y / (c.H * 0.6)));
            var s = c.H / 10;
            c.Box(c.W * 5 / 6 - s / 2, c.H / 9, s, s, sun);

            for (var layer = 0; layer < 2; layer++)
                for (var x = 0; x < c.W;)
                {
                    var w = 4 + rnd.Next(7);
                    var top = c.H * (36 + layer * 14) / 100 + rnd.Next(c.H / 7);
                    c.Box(x, top, w, c.H - top, Mix(skyLow, far, 0.55 + layer * 0.45));
                    x += w;
                }

            int[] left = { -2, 40, 68 }, top3 = { 66, 74, 60 }, width = { 34, 24, 40 };
            for (var i = 0; i < 3; i++)
            {
                int x0 = left[i] * c.W / 100, y0 = top3[i] * c.H / 100, w = width[i] * c.W / 100;
                for (var y = y0; y < c.H; y++) for (var x = x0; x < x0 + w; x++)
                    c.Set(x, y, y < y0 + 2 ? grass : Mix(dirt, 0, rnd.Next(4) * 0.07));
                if (i == 1) continue;
                var trunk = x0 + w / 2;
                c.Box(trunk, y0 - 7, 2, 7, Mix(dirt, 0, 0.25));
                c.Box(trunk - 4, y0 - 13, 10, 7, Mix(grass, far, 0.35));
                c.Box(trunk - 2, y0 - 16, 6, 3, Mix(grass, far, 0.2));
            }

            if (fade > 0)
                for (var y = 0; y < c.H; y++) for (var x = 0; x < c.W; x++)
                    c.Set(x, y, Mix(c.Get(x, y), 0x0D160C, fade * Math.Max(0, (y - c.H * 0.5) / (c.H * 0.4))));
        }

        static int Mix(int a, int b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            var o = 0;
            for (var s = 0; s <= 16; s += 8) o |= (int)(((a >> s) & 255) * (1 - t) + ((b >> s) & 255) * t) << s;
            return o;
        }

        class Pixels
        {
            public readonly int W, H;
            readonly int[] px;
            public Pixels(int w, int h) { W = w; H = h; px = new int[w * h]; }
            public int Get(int x, int y) { return px[y * W + x] & 0xFFFFFF; }
            public void Set(int x, int y, int rgb) { if (x >= 0 && y >= 0 && x < W && y < H) px[y * W + x] = unchecked((int)0xFF000000) | rgb; }
            public void Box(int x, int y, int w, int h, int rgb) { for (var j = y; j < y + h; j++) for (var i = x; i < x + w; i++) Set(i, j, rgb); }
            public ImageSource ToImage() { return BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, px, W * 4); }
        }
    }
}
