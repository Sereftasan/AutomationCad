using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// Icons. Data\Icons holds one PNG strip per size (icons_16.png, icons_24.png, ...) and icons.json with the names in
    /// strip order. A size without its own strip is scaled down from the next bigger one.
    /// The program shows them as simple line drawings (like the Windows 11 Explorer menus): dark grey in the light theme,
    /// light grey in the dark theme, and a few in a colour of their own where the colour means something.
    /// </summary>
    public static class Icons
    {
        private static List<string> names;
        private static List<int> sizes;
        private static readonly Dictionary<int, Bitmap> strips = new Dictionary<int, Bitmap>();
        private static readonly Dictionary<string, Image> original = new Dictionary<string, Image>();
        private static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        /// <summary>Which icon an image shows (so it can be made again in the colours of another theme).</summary>
        private sealed class Made
        {
            public string Name;
            public int Size;
            public bool Accent;         // drawn in the accent colour (the active tool)
            public Color? Fixed;        // drawn in a colour given by the caller
        }
        private static readonly ConditionalWeakTable<Image, Made> made = new ConditionalWeakTable<Image, Made>();

        /// <summary>Icons drawn in a colour of their own (in both themes).</summary>
        private static readonly Dictionary<string, Color> colored = new Dictionary<string, Color>
        {
            // colour only where it tells what the button does (23.11.2026: grey line drawings without fills)
            { "verify", Theme.Green },
            { "ai_request", Theme.Purple }, { "ai_import", Theme.Purple }, { "ai_help", Theme.Purple },
        };

        /// <summary>Status icons keep their original colours (a red error, an amber warning).</summary>
        private static readonly HashSet<string> keepOriginal = new HashSet<string> { "error", "warning" };

        private static string Folder { get { return Path.Combine(App.ExeDataDir, "Icons"); } }

        private static void LoadIndex()
        {
            if (names != null) return;
            names = new List<string>();
            sizes = new List<int>();
            try
            {
                JsonObject o = Json.ParseObject(File.ReadAllText(Path.Combine(Folder, "icons.json"), Encoding.UTF8));
                List<object> n = o.Arr("names"), s = o.Arr("sizes");
                if (n != null) names = n.OfType<string>().ToList();
                if (s != null) sizes = s.OfType<double>().Select(x => (int)x).OrderBy(x => x).ToList();
            }
            catch { /* no icons: buttons fall back to text */ }
        }

        private static Bitmap Strip(int size)
        {
            Bitmap b;
            if (strips.TryGetValue(size, out b)) return b;
            string file = Path.Combine(Folder, "icons_" + size + ".png");
            try
            {
                // Copy into memory so the file is not kept locked.
                using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(file)))
                using (Image img = Image.FromStream(ms))
                    b = new Bitmap(img);
            }
            catch { b = null; }
            strips[size] = b;
            return b;
        }

        public static bool Exists(string name)
        {
            LoadIndex();
            return !string.IsNullOrEmpty(name) && names.Contains(name);
        }

        /// <summary>The icon as it is in the strip (all its colours), or null when it does not exist.</summary>
        public static Image Original(string name, int size)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string key = name + "@" + size;
            Image cached;
            if (original.TryGetValue(key, out cached)) return cached;
            LoadIndex();
            int index = names.IndexOf(name);
            Image result = null;
            if (index >= 0 && sizes.Count > 0)
            {
                int source = sizes.Contains(size) ? size : sizes.Where(s => s >= size).DefaultIfEmpty(sizes.Max()).First();
                Bitmap strip = Strip(source);
                if (strip != null && strip.Width >= (index + 1) * source)
                {
                    Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        g.DrawImage(strip, new Rectangle(0, 0, size, size), new Rectangle(index * source, 0, source, source), GraphicsUnit.Pixel);
                    }
                    result = bmp;
                }
            }
            original[key] = result;
            return result;
        }

        /// <summary>The colour an icon is drawn in (its own colour, or the neutral icon colour of the theme).</summary>
        public static Color ColorOf(string name)
        {
            Color c;
            return name != null && colored.TryGetValue(name, out c) ? c : Theme.IconNeutral;
        }

        /// <summary>Icon of the given size in pixels as a line drawing in the theme's colours, or null when it does not exist.</summary>
        public static Image Get(string name, int size)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name == "back" || name == "forward")
            {
                // the arrow up, turned
                Image up = Tinted("up", size, ColorOf("up"));
                if (up == null) return null;
                Bitmap turned = new Bitmap(up);
                turned.RotateFlip(name == "back" ? RotateFlipType.Rotate270FlipNone : RotateFlipType.Rotate90FlipNone);
                Remember(turned, new Made { Name = name, Size = size });
                return turned;
            }
            Image own = Drawn(name, size, ColorOf("zoom_fit"));
            if (own != null) { Remember(own, new Made { Name = name, Size = size }); return own; }
            if (keepOriginal.Contains(name)) return Original(name, size);
            Image img = Tinted(name, size, ColorOf(name));
            Remember(img, new Made { Name = name, Size = size });
            return img;
        }

        /// <summary>The icon in the accent colour of the theme (the active tool, a switched-on toggle).</summary>
        public static Image Accent(string name, int size)
        {
            Image img = Drawn(name, size, Theme.AccentText) ?? Tinted(name, size, Theme.AccentText);
            Remember(img, new Made { Name = name, Size = size, Accent = true });
            return img;
        }

        /// <summary>The icons the set does not have, drawn. Null: not one of them.</summary>
        private static Image Drawn(string name, int size, Color color)
        {
            if (name == "page_before" || name == "page_next")
            {
                // a sheet with a chevron to its side: another page, not the way back (the plain arrows)
                Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                float s = size / 24f, d = name == "page_next" ? 1 : -1, x = name == "page_next" ? 3 : 10;
                using (Graphics g = Graphics.FromImage(b))
                using (Pen p = new Pen(color, 1.7f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawRectangle(p, x * s, 4.5f * s, 11 * s, 15 * s);
                    float c = name == "page_next" ? 18.5f : 5.5f;
                    g.DrawLines(p, new[] { new PointF((c - d * 1.5f) * s, 8.5f * s), new PointF((c + d * 2) * s, 12 * s), new PointF((c - d * 1.5f) * s, 15.5f * s) });
                }
                return b;
            }
            if (name == "pins")
            {
                // two connection points on a wire: one held, one free
                Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                float s = size / 24f;
                using (Graphics g = Graphics.FromImage(b))
                using (Pen p = new Pen(color, 1.7f * s))
                using (SolidBrush f = new SolidBrush(color))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLine(p, 1.5f * s, 12 * s, 6 * s, 12 * s);
                    g.FillEllipse(f, 4.2f * s, 9 * s, 6 * s, 6 * s);
                    g.DrawEllipse(p, 14 * s, 9 * s, 6 * s, 6 * s);
                    g.DrawLine(p, 20 * s, 12 * s, 22.5f * s, 12 * s);
                }
                return b;
            }
            if (name == "zoom_width")
            {
                // an arrow to both sides between two edges
                Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                float s = size / 24f;
                using (Graphics g = Graphics.FromImage(b))
                using (Pen p = new Pen(color, 1.7f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;

                    foreach (float x in new[] { 3f, 21f }) g.DrawLine(p, x * s, 5 * s, x * s, 19 * s);
                    g.DrawLine(p, 7 * s, 12 * s, 17 * s, 12 * s);
                    g.DrawLines(p, new[] { new PointF(9.5f * s, 9 * s), new PointF(6.5f * s, 12 * s), new PointF(9.5f * s, 15 * s) });
                    g.DrawLines(p, new[] { new PointF(14.5f * s, 9 * s), new PointF(17.5f * s, 12 * s), new PointF(14.5f * s, 15 * s) });
                }
                return b;
            }
            return null;
        }

        /// <summary>Notes what an image shows. Get and Accent overwrite the note Tinted made (they are more exact).</summary>
        private static void Remember(Image img, Made m, bool overwrite = true)
        {
            if (img == null) return;
            Made old;
            if (made.TryGetValue(img, out old))
            {
                if (!overwrite) return;
                made.Remove(img);
            }
            made.Add(img, m);
        }

        /// <summary>The same icon in the current theme's colours (or the image itself when it is not one of the icons).</summary>
        public static Image Again(Image img)
        {
            Made m;
            if (img == null || !made.TryGetValue(img, out m)) return img;
            if (m.Accent) return Accent(m.Name, m.Size);
            if (m.Fixed.HasValue) return Tinted(m.Name, m.Size, m.Fixed.Value);
            return Get(m.Name, m.Size);
        }

        /// <summary>After a theme switch: every icon in the window (tool bars, menus, labels, buttons) in the new colours.</summary>
        public static void Refresh(Control root)
        {
            Stack<Control> todo = new Stack<Control>();
            todo.Push(root);
            while (todo.Count > 0)
            {
                Control c = todo.Pop();
                foreach (Control child in c.Controls) todo.Push(child);
                ToolStrip ts = c as ToolStrip;
                if (ts != null) Refresh(ts.Items);
                if (c.ContextMenuStrip != null) Refresh(c.ContextMenuStrip.Items);
                Label l = c as Label;
                if (l != null && l.Image != null) l.Image = Again(l.Image);
                ButtonBase b = c as ButtonBase;
                if (b != null && b.Image != null) b.Image = Again(b.Image);
            }
        }

        public static void Refresh(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                if (item.Image != null) item.Image = Again(item.Image);
                ToolStripDropDownItem dd = item as ToolStripDropDownItem;
                if (dd != null && dd.HasDropDownItems) Refresh(dd.DropDownItems);
            }
        }

        /// <summary>The icon as a line drawing in one colour (dark parts full, light fills faint).</summary>
        public static Image Tinted(string name, int size, Color color)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string key = name + "@" + size + "@" + color.ToArgb();
            Image cached;
            if (cache.TryGetValue(key, out cached)) return cached;
            Image src = Original(name, size);
            Image result = src == null ? null : LineStyle((Bitmap)src, color);
            cache[key] = result;
            if (result != null) Remember(result, new Made { Name = name, Size = size, Fixed = color }, false);
            return result;
        }

        /// <summary>Forgets the coloured icons (after a theme switch they are made again in the new colours).</summary>
        public static void ClearCache()
        {
            cache.Clear();
        }

        /// <summary>
        /// Turns a colour icon into a one-colour line drawing: the darker a pixel of the original, the more opaque it gets.
        /// Outlines stay solid, light fills become a faint tint, white parts disappear.
        /// </summary>
        private static Bitmap LineStyle(Bitmap src, Color color)
        {
            Bitmap dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            Rectangle r = new Rectangle(0, 0, src.Width, src.Height);
            BitmapData a = src.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData b = dst.LockBits(r, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int n = Math.Abs(a.Stride) * src.Height;
                byte[] px = new byte[n];
                Marshal.Copy(a.Scan0, px, 0, n);
                for (int i = 0; i + 3 < n; i += 4)
                {
                    float lum = (0.0722f * px[i] + 0.7152f * px[i + 1] + 0.2126f * px[i + 2]) / 255f;   // BGRA
                    float w = Math.Max(0f, Math.Min(1f, (0.92f - lum) / 0.55f));
                    int alpha = (int)(px[i + 3] * w);
                    px[i] = color.B;
                    px[i + 1] = color.G;
                    px[i + 2] = color.R;
                    px[i + 3] = (byte)Math.Max(0, Math.Min(255, alpha));
                }
                Marshal.Copy(px, 0, b.Scan0, Math.Min(n, Math.Abs(b.Stride) * src.Height));
            }
            finally
            {
                src.UnlockBits(a);
                dst.UnlockBits(b);
            }
            return dst;
        }
    }

    /// <summary>Small vector pictures the icon set does not have (moon, sun, star, chevrons, close, search, plus / minus).</summary>
    public static class Glyphs
    {
        private static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        public static Image Get(string kind, int size, Color color)
        {
            string key = kind + "@" + size + "@" + color.ToArgb();
            Image img;
            if (cache.TryGetValue(key, out img)) return img;
            Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Draw(g, kind, new RectangleF(0, 0, size, size), color);
            }
            cache[key] = b;
            return b;
        }

        public static void Draw(Graphics g, string kind, RectangleF r, Color color)
        {
            float s = Math.Min(r.Width, r.Height), cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            float w = Math.Max(1.2f, s / 13f);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (SolidBrush br = new SolidBrush(color))
            {
                switch (kind)
                {
                    case "moon":
                    {
                        float rr = s * 0.36f;
                        using (GraphicsPath outer = new GraphicsPath())
                        using (GraphicsPath cut = new GraphicsPath())
                        {
                            outer.AddEllipse(cx - rr, cy - rr, 2 * rr, 2 * rr);
                            cut.AddEllipse(cx - rr * 0.35f, cy - rr * 1.25f, 2 * rr, 2 * rr);
                            using (Region reg = new Region(outer))
                            {
                                reg.Exclude(cut);
                                GraphicsState st = g.Save();
                                g.SetClip(reg, CombineMode.Replace);
                                g.DrawEllipse(p, cx - rr, cy - rr, 2 * rr, 2 * rr);
                                g.Restore(st);
                            }
                            // the inner edge of the crescent
                            GraphicsState st2 = g.Save();
                            g.SetClip(outer, CombineMode.Replace);
                            g.DrawEllipse(p, cx - rr * 0.35f, cy - rr * 1.25f, 2 * rr, 2 * rr);
                            g.Restore(st2);
                        }
                        break;
                    }
                    case "sun":
                    {
                        float rr = s * 0.17f;
                        g.DrawEllipse(p, cx - rr, cy - rr, 2 * rr, 2 * rr);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            float r1 = s * 0.29f, r2 = s * 0.40f;
                            g.DrawLine(p, cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1, cx + (float)Math.Cos(a) * r2, cy + (float)Math.Sin(a) * r2);
                        }
                        break;
                    }
                    case "star":
                    case "star_outline":
                    {
                        PointF[] pts = new PointF[10];
                        for (int i = 0; i < 10; i++)
                        {
                            double a = -Math.PI / 2 + i * Math.PI / 5;
                            float rr = i % 2 == 0 ? s * 0.42f : s * 0.18f;
                            pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + 0.04f * s + (float)Math.Sin(a) * rr);
                        }
                        if (kind == "star") g.FillPolygon(br, pts); else g.DrawPolygon(p, pts);
                        break;
                    }
                    case "clock":
                    {
                        float rr = s * 0.36f;
                        g.DrawEllipse(p, cx - rr, cy - rr, 2 * rr, 2 * rr);
                        g.DrawLines(p, new[] { new PointF(cx, cy - rr * 0.55f), new PointF(cx, cy), new PointF(cx + rr * 0.45f, cy + rr * 0.3f) });
                        break;
                    }
                    case "down":
                        g.DrawLines(p, new[] { new PointF(cx - s * 0.22f, cy - s * 0.1f), new PointF(cx, cy + s * 0.12f), new PointF(cx + s * 0.22f, cy - s * 0.1f) });
                        break;
                    case "right":
                        g.DrawLines(p, new[] { new PointF(cx - s * 0.1f, cy - s * 0.22f), new PointF(cx + s * 0.12f, cy), new PointF(cx - s * 0.1f, cy + s * 0.22f) });
                        break;
                    case "left":
                        g.DrawLines(p, new[] { new PointF(cx + s * 0.1f, cy - s * 0.22f), new PointF(cx - s * 0.12f, cy), new PointF(cx + s * 0.1f, cy + s * 0.22f) });
                        break;
                    case "close":
                        g.DrawLine(p, cx - s * 0.2f, cy - s * 0.2f, cx + s * 0.2f, cy + s * 0.2f);
                        g.DrawLine(p, cx + s * 0.2f, cy - s * 0.2f, cx - s * 0.2f, cy + s * 0.2f);
                        break;
                    case "plus":
                        g.DrawLine(p, cx - s * 0.25f, cy, cx + s * 0.25f, cy);
                        g.DrawLine(p, cx, cy - s * 0.25f, cx, cy + s * 0.25f);
                        break;
                    case "minus":
                        g.DrawLine(p, cx - s * 0.25f, cy, cx + s * 0.25f, cy);
                        break;
                    case "search":
                    {
                        float rr = s * 0.24f;
                        g.DrawEllipse(p, cx - rr - s * 0.06f, cy - rr - s * 0.06f, 2 * rr, 2 * rr);
                        g.DrawLine(p, cx + s * 0.12f, cy + s * 0.12f, cx + s * 0.34f, cy + s * 0.34f);
                        break;
                    }
                    case "page":
                    {
                        RectangleF pr = new RectangleF(cx - s * 0.27f, cy - s * 0.36f, s * 0.54f, s * 0.72f);
                        float f = s * 0.18f;
                        g.DrawLines(p, new[]
                        {
                            new PointF(pr.Right - f, pr.Y), new PointF(pr.X, pr.Y), new PointF(pr.X, pr.Bottom), new PointF(pr.Right, pr.Bottom),
                            new PointF(pr.Right, pr.Y + f), new PointF(pr.Right - f, pr.Y), new PointF(pr.Right - f, pr.Y + f), new PointF(pr.Right, pr.Y + f)
                        });
                        break;
                    }
                }
            }
            g.SmoothingMode = old;
        }
    }
}
