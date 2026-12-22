using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using AutomationCad.Core;

namespace AutomationCad.Drawing
{
    /// <summary>
    /// Writes pages of a project as a PDF file by itself: no printer and no other program is needed. Lines and texts stay
    /// lines and texts (sharp at every size, searchable), the sheet has its real size, the bookmarks are the pages and the
    /// references between pages can be clicked.
    /// </summary>
    public class PdfFile
    {
        private readonly List<byte[]> objects = new List<byte[]>();              // object n is objects[n - 1]
        internal readonly Dictionary<Bitmap, string> Images = new Dictionary<Bitmap, string>();
        private readonly Dictionary<string, int> imageObjects = new Dictionary<string, int>();
        internal readonly TrueTypeFont Regular = TrueTypeFont.Find(false), Bold = TrueTypeFont.Find(true);
        private const float Pt = 72f / 25.4f;

        /// <summary>Writes the pages to a file. progress: called with the number of pages done.</summary>
        public static void Write(string file, Project project, IList<Page> pages, Action<int> progress = null)
        {
            // written beside the target first: a PDF that is open in a reader is not left half written
            byte[] data = new PdfFile().Build(project, pages, progress);
            string temp = file + ".tmp";
            File.WriteAllBytes(temp, data);
            try
            {
                if (File.Exists(file)) File.Delete(file);
                File.Move(temp, file);
            }
            catch (Exception)
            {
                try { File.Delete(temp); } catch (Exception) { }
                throw;
            }
        }

        private int Add(string dict) { objects.Add(Latin(dict)); return objects.Count; }
        private int Reserve() { objects.Add(null); return objects.Count; }
        private static byte[] Latin(string s) { return Encoding.GetEncoding(28591).GetBytes(s); }

        private int AddStream(string dict, byte[] data)
        {
            byte[] z = Deflate(data);
            using (MemoryStream m = new MemoryStream())
            {
                byte[] head = Latin("<< " + dict + " /Filter /FlateDecode /Length " + z.Length + " >>\nstream\n"), tail = Latin("\nendstream");
                m.Write(head, 0, head.Length); m.Write(z, 0, z.Length); m.Write(tail, 0, tail.Length);
                objects.Add(m.ToArray());
            }
            return objects.Count;
        }

        internal static string N(float v) { return Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture); }

        private static string Text(string s)
        {
            StringBuilder sb = new StringBuilder("<FEFF");
            foreach (byte b in Encoding.BigEndianUnicode.GetBytes(s ?? "")) sb.Append(b.ToString("X2"));
            return sb.Append('>').ToString();
        }

        public byte[] Build(Project project, IList<Page> pages, Action<int> progress)
        {
            float w = project.SheetWidth, h = project.SheetHeight;
            int catalog = Reserve(), tree = Reserve(), resources = Reserve(), outline = Reserve();
            int[] pageObj = pages.Select(p => Reserve()).ToArray();
            for (int i = 0; i < pages.Count; i++)
            {
                PdfPage s = new PdfPage(this);
                s.Raw(N(Pt) + " 0 0 " + N(-Pt) + " 0 " + N(h * Pt) + " cm");
                Renderer.DrawPage(s, project, pages[i], null);
                int content = AddStream("", Latin(s.Content));
                List<int> links = new List<int>();
                foreach (KeyValuePair<RectangleF, Xref.Place> l in s.Links)
                {
                    int to = pages.IndexOf(l.Value.Page);
                    if (to < 0 || l.Value.Symbol == null) continue;
                    RectangleF b = l.Key;
                    float x = Math.Max(0, l.Value.Symbol.X - 90) * Pt, y = (h - Math.Max(0, l.Value.Symbol.Y - 60)) * Pt;
                    links.Add(Add("<< /Type /Annot /Subtype /Link /Border [0 0 0] /Rect [" + N(b.Left * Pt) + " " + N((h - b.Bottom) * Pt) + " " + N(b.Right * Pt) + " " + N((h - b.Top) * Pt) +
                                  "] /Dest [" + pageObj[to] + " 0 R /XYZ " + N(x) + " " + N(y) + " null] >>"));
                }
                objects[pageObj[i] - 1] = Latin("<< /Type /Page /Parent " + tree + " 0 R /MediaBox [0 0 " + N(w * Pt) + " " + N(h * Pt) + "] /Resources " + resources + " 0 R /Contents " + content + " 0 R" +
                                                (links.Count > 0 ? " /Annots [" + string.Join(" ", links.Select(x => x + " 0 R")) + "]" : "") + " >>");
                if (progress != null) progress(i + 1);
            }
            int f1 = AddFont(Regular, "Helvetica"), f2 = AddFont(Bold, "Helvetica-Bold");
            objects[resources - 1] = Latin("<< /ProcSet [/PDF /Text /ImageC] /Font << /F1 " + f1 + " 0 R /F2 " + f2 + " 0 R >>" +
                (imageObjects.Count > 0 ? " /XObject << " + string.Join(" ", imageObjects.Select(x => "/" + x.Key + " " + x.Value + " 0 R")) + " >>" : "") + " >>");
            objects[tree - 1] = Latin("<< /Type /Pages /Count " + pages.Count + " /Kids [" + string.Join(" ", pageObj.Select(x => x + " 0 R")) + "] >>");

            // the bookmarks: every page with its number and title; the reader's page box shows the sheet numbers
            int first = objects.Count + 1;
            for (int i = 0; i < pages.Count; i++)
                Add("<< /Title " + Text(Xref.Short(pages[i].Id) + "  " + pages[i].Title.Get(App.Lang).Replace("\r", "").Replace("\n", " ")) + " /Parent " + outline + " 0 R /Dest [" + pageObj[i] + " 0 R /Fit]" +
                    (i > 0 ? " /Prev " + (first + i - 1) + " 0 R" : "") + (i + 1 < pages.Count ? " /Next " + (first + i + 1) + " 0 R" : "") + " >>");
            objects[outline - 1] = Latin("<< /Type /Outlines /Count " + pages.Count + " /First " + first + " 0 R /Last " + (first + pages.Count - 1) + " 0 R >>");
            string labels = string.Join(" ", pages.Select((p, i) => i + " << /P " + Text(Xref.Short(p.Id)) + " >>"));
            objects[catalog - 1] = Latin("<< /Type /Catalog /Pages " + tree + " 0 R /Outlines " + outline + " 0 R /PageMode /UseOutlines /PageLabels << /Nums [" + labels + "] >> >>");
            int info = Add("<< /Title " + Text(project.Name) + " /Author " + Text(project.DrawnBy) + " /Subject " + Text(project.ProjectNo + (project.Revision != "" ? "  Rev. " + project.Revision : "")) +
                           " /Creator (AutomationCad) /Producer (AutomationCad) /CreationDate (D:" + DateTime.Now.ToString("yyyyMMddHHmmss") + ") >>");

            using (MemoryStream m = new MemoryStream())
            {
                Action<string> put = s => { byte[] b = Latin(s); m.Write(b, 0, b.Length); };
                put("%PDF-1.6\n%\u00E2\u00E3\u00CF\u00D3\n");
                List<long> at = new List<long>();
                for (int i = 0; i < objects.Count; i++)
                {
                    at.Add(m.Position);
                    put((i + 1) + " 0 obj\n");
                    m.Write(objects[i], 0, objects[i].Length);
                    put("\nendobj\n");
                }
                long xref = m.Position;
                put("xref\n0 " + (objects.Count + 1) + "\n0000000000 65535 f \n");
                foreach (long a in at) put(a.ToString("0000000000") + " 00000 n \n");
                put("trailer\n<< /Size " + (objects.Count + 1) + " /Root " + catalog + " 0 R /Info " + info + " 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
                return m.ToArray();
            }
        }

        private int AddFont(TrueTypeFont f, string standard)
        {
            if (f == null) return Add("<< /Type /Font /Subtype /Type1 /BaseFont /" + standard + " /Encoding /WinAnsiEncoding >>");
            string name = "AAAAAA+" + (f.Name == "" ? "Arial" : f.Name);
            byte[] sub = f.Subset();
            int file = AddStream("/Length1 " + sub.Length, sub);
            Func<int, string> em = v => ((int)Math.Round(v * 1000.0 / f.UnitsPerEm)).ToString(CultureInfo.InvariantCulture);
            int desc = Add("<< /Type /FontDescriptor /FontName /" + name + " /Flags 32 /FontBBox [-665 -325 2000 1040] /ItalicAngle 0 /Ascent " + em(f.Ascent) + " /Descent " + em(f.Descent) + " /CapHeight 716 /StemV " + (standard.EndsWith("Bold") ? "138" : "88") + " /FontFile2 " + file + " 0 R >>");
            List<KeyValuePair<char, int>> used = f.Used.OrderBy(x => x.Value).ToList();
            string widths = string.Join(" ", used.Select(x => x.Value).Distinct().Select(g => g + " [" + em(f.Advance(g)) + "]"));
            int cid = Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /" + name + " /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor " + desc + " 0 R /DW 600 /W [" + widths + "] /CIDToGIDMap /Identity >>");
            StringBuilder map = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
            for (int i = 0; i < used.Count; i += 100)
            {
                List<KeyValuePair<char, int>> part = used.Skip(i).Take(100).ToList();
                map.Append(part.Count).Append(" beginbfchar\n");
                foreach (KeyValuePair<char, int> x in part) map.Append("<" + x.Value.ToString("X4") + "> <" + ((int)x.Key).ToString("X4") + ">\n");
                map.Append("endbfchar\n");
            }
            map.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend");
            int uni = AddStream("", Latin(map.ToString()));
            return Add("<< /Type /Font /Subtype /Type0 /BaseFont /" + name + " /Encoding /Identity-H /DescendantFonts [" + cid + " 0 R] /ToUnicode " + uni + " 0 R >>");
        }

        internal string ImageName(Bitmap b)
        {
            string name;
            if (Images.TryGetValue(b, out name)) return name;
            byte[] rgb = new byte[b.Width * b.Height * 3], alpha = new byte[b.Width * b.Height];
            using (Bitmap c = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(c)) { g.Clear(Color.Transparent); g.DrawImage(b, new Rectangle(0, 0, b.Width, b.Height)); }
                BitmapData d = c.LockBits(new Rectangle(0, 0, c.Width, c.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] row = new byte[c.Width * 4];
                for (int y = 0, o = 0; y < c.Height; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, row.Length);
                    for (int x = 0; x < c.Width; x++, o++)
                    {
                        byte r = row[x * 4 + 2], gr = row[x * 4 + 1], bl = row[x * 4];
                        if (Renderer.Mono) r = gr = bl = (byte)((r * 299 + gr * 587 + bl * 114) / 1000);
                        rgb[o * 3] = r; rgb[o * 3 + 1] = gr; rgb[o * 3 + 2] = bl; alpha[o] = row[x * 4 + 3];
                    }
                }
                c.UnlockBits(d);
            }
            string size = "/Type /XObject /Subtype /Image /Width " + b.Width + " /Height " + b.Height + " /BitsPerComponent 8 ";
            int mask = AddStream(size + "/ColorSpace /DeviceGray", alpha);
            Images[b] = name = "Im" + (Images.Count + 1);
            imageObjects[name] = AddStream(size + "/ColorSpace /DeviceRGB /SMask " + mask + " 0 R", rgb);
            return name;
        }

        private static byte[] Deflate(byte[] data)
        {
            using (MemoryStream m = new MemoryStream())
            {
                m.WriteByte(0x78); m.WriteByte(0x9C);
                using (DeflateStream d = new DeflateStream(m, CompressionMode.Compress, true)) d.Write(data, 0, data.Length);
                uint a = 1, b = 0;
                foreach (byte x in data) { a = (a + x) % 65521; b = (b + a) % 65521; }
                foreach (int shift in new[] { 8, 0 }) m.WriteByte((byte)(b >> shift));
                foreach (int shift in new[] { 8, 0 }) m.WriteByte((byte)(a >> shift));
                return m.ToArray();
            }
        }
    }

    /// <summary>One page of a PDF being drawn. Coordinates are millimetres from the top left, as everywhere in the renderer.</summary>
    internal class PdfPage : Surface
    {
        private readonly PdfFile file;
        private readonly StringBuilder sb = new StringBuilder();
        public readonly List<KeyValuePair<RectangleF, Xref.Place>> Links = new List<KeyValuePair<RectangleF, Xref.Place>>();
        private string stroke = "", fill = "";
        private readonly Stack<KeyValuePair<string, string>> saved = new Stack<KeyValuePair<string, string>>();

        public PdfPage(PdfFile file) { this.file = file; }
        public string Content { get { return sb.ToString(); } }
        public void Raw(string s) { sb.Append(s).Append('\n'); }
        private static string N(float v) { return PdfFile.N(v); }
        private static string Rgb(Color c) { return N(c.R / 255f) + " " + N(c.G / 255f) + " " + N(c.B / 255f); }

        private void Use(Pen p)
        {
            string s = Rgb(p.Color) + " RG " + N(p.Width) + " w " + (p.StartCap == LineCap.Round ? "1 J" : "0 J") + " 1 j ";
            if (p.DashStyle == DashStyle.Solid) s += "[] 0 d";
            else s += "[" + string.Join(" ", p.DashPattern.Select(x => N(x * p.Width))) + "] 0 d";
            if (s != stroke) Raw(stroke = s);
        }

        private void Use(Brush b)
        {
            string s = Rgb(((SolidBrush)b).Color) + " rg";
            if (s != fill) Raw(fill = s);
        }

        public override object Save() { Raw("q"); saved.Push(new KeyValuePair<string, string>(stroke, fill)); return null; }
        public override void Restore(object state) { Raw("Q"); KeyValuePair<string, string> s = saved.Pop(); stroke = s.Key; fill = s.Value; }
        public override void TranslateTransform(float dx, float dy) { Raw("1 0 0 1 " + N(dx) + " " + N(dy) + " cm"); }
        public override void ScaleTransform(float sx, float sy) { Raw(N(sx) + " 0 0 " + N(sy) + " 0 0 cm"); }
        public override void RotateTransform(float angle)
        {
            float c = (float)Math.Cos(angle * Math.PI / 180), s = (float)Math.Sin(angle * Math.PI / 180);
            Raw(N(c) + " " + N(s) + " " + N(-s) + " " + N(c) + " 0 0 cm");
        }

        private void Path(PointF[] p, string end)
        {
            for (int i = 0; i < p.Length; i++) sb.Append(N(p[i].X)).Append(' ').Append(N(p[i].Y)).Append(i == 0 ? " m " : " l ");
            Raw(end);
        }

        public override void DrawLine(Pen pen, float x1, float y1, float x2, float y2) { DrawLines(pen, new[] { new PointF(x1, y1), new PointF(x2, y2) }); }
        public override void DrawLines(Pen pen, PointF[] points) { Use(pen); Path(points, "S"); }
        public override void DrawPolygon(Pen pen, PointF[] points) { Use(pen); Path(points, "s"); }
        public override void FillPolygon(Brush brush, PointF[] points) { Use(brush); Path(points, "f*"); }
        public override void DrawRectangle(Pen pen, float x, float y, float w, float h) { Use(pen); Raw(N(x) + " " + N(y) + " " + N(w) + " " + N(h) + " re S"); }
        public override void FillRectangle(Brush brush, float x, float y, float w, float h) { Use(brush); Raw(N(x) + " " + N(y) + " " + N(w) + " " + N(h) + " re f"); }
        public override void DrawEllipse(Pen pen, float x, float y, float w, float h) { Use(pen); Arc(x, y, w, h, 0, 360); Raw("s"); }
        public override void FillEllipse(Brush brush, float x, float y, float w, float h) { Use(brush); Arc(x, y, w, h, 0, 360); Raw("f"); }
        public override void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep) { Use(pen); Arc(x, y, w, h, start, sweep); Raw("S"); }

        private void Arc(float x, float y, float w, float h, float start, float sweep)
        {
            sweep = Math.Max(-360, Math.Min(360, sweep));
            int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / 90f));
            double a = start * Math.PI / 180, d = sweep * Math.PI / 180 / n, k = 4.0 / 3 * Math.Tan(d / 4), rx = w / 2, ry = h / 2, cx = x + rx, cy = y + ry;
            sb.Append(N((float)(cx + rx * Math.Cos(a)))).Append(' ').Append(N((float)(cy + ry * Math.Sin(a)))).Append(" m ");
            for (int i = 0; i < n; i++, a += d)
            {
                double c1 = Math.Cos(a), s1 = Math.Sin(a), c2 = Math.Cos(a + d), s2 = Math.Sin(a + d);
                foreach (double v in new[] { cx + rx * (c1 - k * s1), cy + ry * (s1 + k * c1), cx + rx * (c2 + k * s2), cy + ry * (s2 - k * c2), cx + rx * c2, cy + ry * s2 }) sb.Append(N((float)v)).Append(' ');
                sb.Append("c ");
            }
        }

        public override void DrawImage(Bitmap image, RectangleF at)
        {
            string name = file.ImageName(image);
            Raw("q " + N(at.Width) + " 0 0 " + N(-at.Height) + " " + N(at.X) + " " + N(at.Bottom) + " cm /" + name + " Do Q");
        }

        public override void Link(RectangleF box, Xref.Place to) { if (to != null && box.Width > 0) Links.Add(new KeyValuePair<RectangleF, Xref.Place>(box, to)); }

        public override float TextWidth(string text, Font font, StringFormat format)
        {
            TrueTypeFont f = font.Bold ? file.Bold : file.Regular;
            return f == null ? TextSize.Width(text, font.Size, font.Bold) : f.Width(text) * font.Size;
        }

        public override void DrawString(string text, Font font, Brush brush, float x, float y, StringFormat format)
        {
            if (string.IsNullOrEmpty(text)) return;
            TrueTypeFont f = font.Bold ? file.Bold : file.Regular;
            Use(brush);
            StringBuilder t = new StringBuilder();
            float up = f == null ? 0.905f : (float)f.Ascent / f.UnitsPerEm;
            if (f != null) { t.Append('<'); foreach (char c in text) t.Append(f.Glyph(c).ToString("X4")); t.Append('>'); }
            else t.Append('(').Append(text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)")).Append(')');
            Raw("BT /" + (font.Bold ? "F2" : "F1") + " " + N(font.Size) + " Tf 1 0 0 -1 " + N(x) + " " + N(y + up * font.Size) + " Tm " + t + " Tj ET");
        }
    }

    /// <summary>A TrueType font file: its characters, their widths, and a copy that holds only the used characters.</summary>
    internal class TrueTypeFont
    {
        private readonly byte[] d;
        private readonly Dictionary<string, KeyValuePair<int, int>> tables = new Dictionary<string, KeyValuePair<int, int>>();
        private readonly Dictionary<char, int> glyphs = new Dictionary<char, int>();
        public readonly Dictionary<char, int> Used = new Dictionary<char, int>();
        public int UnitsPerEm, Ascent, Descent;
        public string Name = "";
        private readonly int metrics, count;
        private readonly bool longLoca;

        /// <summary>Arial from Windows' fonts; elsewhere the font that stands for it. Null: none was found (the PDF names Helvetica).</summary>
        public static TrueTypeFont Find(bool bold)
        {
            string fonts = "";
            try { fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts); } catch (Exception) { }
            string win = Environment.GetEnvironmentVariable("WINDIR") ?? "";
            List<string> files = new List<string>();
            if (fonts != "") files.Add(Path.Combine(fonts, bold ? "arialbd.ttf" : "arial.ttf"));
            if (win != "") files.Add(Path.Combine(win, "Fonts", bold ? "arialbd.ttf" : "arial.ttf"));
            files.Add("/usr/share/fonts/truetype/liberation/LiberationSans-" + (bold ? "Bold" : "Regular") + ".ttf");
            foreach (string f in files)
                try { if (File.Exists(f)) return new TrueTypeFont(File.ReadAllBytes(f)) { Name = Path.GetFileName(f).StartsWith("arial") ? bold ? "Arial-BoldMT" : "ArialMT" : Path.GetFileNameWithoutExtension(f) }; }
                catch (Exception) { }
            return null;
        }

        private int U16(int o) { return d[o] << 8 | d[o + 1]; }
        private int S16(int o) { return (short)U16(o); }
        private int I32(int o) { return d[o] << 24 | d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3]; }

        private TrueTypeFont(byte[] data)
        {
            d = data;
            for (int i = 0, n = U16(4); i < n; i++)
            {
                int o = 12 + i * 16;
                tables[Encoding.ASCII.GetString(d, o, 4)] = new KeyValuePair<int, int>(I32(o + 8), I32(o + 12));
            }
            int head = tables["head"].Key, hhea = tables["hhea"].Key;
            UnitsPerEm = U16(head + 18);
            longLoca = U16(head + 50) == 1;
            Ascent = S16(hhea + 4); Descent = S16(hhea + 6);
            metrics = U16(hhea + 34);
            count = U16(tables["maxp"].Key + 4);
            int cmap = tables["cmap"].Key, sub = -1;
            for (int i = 0, n = U16(cmap + 2); i < n; i++)
            {
                int o = cmap + I32(cmap + 8 + i * 8);
                if (U16(o) == 4 && (sub < 0 || U16(cmap + 4 + i * 8) == 3)) sub = o;
            }
            if (sub < 0) throw new InvalidDataException("cmap");
            int seg = U16(sub + 6) / 2, ends = sub + 14, starts = ends + seg * 2 + 2, deltas = starts + seg * 2, offs = deltas + seg * 2;
            for (int s = 0; s < seg; s++)
            {
                int a = U16(starts + s * 2), b = U16(ends + s * 2), delta = U16(deltas + s * 2), off = U16(offs + s * 2);
                for (int c = a; c <= b && c < 0xFFFF; c++)
                {
                    int g = off == 0 ? c + delta & 0xFFFF : U16(offs + s * 2 + off + (c - a) * 2);
                    if (off != 0 && g != 0) g = g + delta & 0xFFFF;
                    if (g != 0) glyphs[(char)c] = g;
                }
            }
        }

        public int Advance(int g) { return U16(tables["hmtx"].Key + Math.Min(g, metrics - 1) * 4); }

        private int Of(char c) { int g; return glyphs.TryGetValue(c, out g) || c == '\t' && glyphs.TryGetValue(' ', out g) ? g : 0; }

        public int Glyph(char c) { int g = Of(c); Used[c] = g; return g; }

        public float Width(string s) { long w = 0; foreach (char c in s) w += Advance(Of(c)); return (float)w / UnitsPerEm; }

        private int Loca(int g) { int o = tables["loca"].Key; return longLoca ? I32(o + g * 4) : U16(o + g * 2) * 2; }

        /// <summary>The font with the outlines of the used characters only (the numbers of the characters stay).</summary>
        public byte[] Subset()
        {
            int glyf = tables["glyf"].Key;
            HashSet<int> keep = new HashSet<int>(Used.Values) { 0 };
            Queue<int> todo = new Queue<int>(keep);
            while (todo.Count > 0)
            {
                int g = todo.Dequeue();
                if (g >= count || Loca(g + 1) <= Loca(g)) continue;
                int o = glyf + Loca(g);
                if (S16(o) >= 0) continue;
                o += 10;                                    // made of other characters (Ş = S + cedilla): those too
                for (int flags = 0x20; (flags & 0x20) != 0;)
                {
                    flags = U16(o);
                    if (keep.Add(U16(o + 2))) todo.Enqueue(U16(o + 2));
                    o += 4 + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 0x40) != 0 ? 4 : (flags & 0x80) != 0 ? 8 : 0);
                }
            }
            MemoryStream outline = new MemoryStream();
            byte[] loca = new byte[(count + 1) * 4];
            for (int g = 0; g <= count; g++)
            {
                int at = (int)outline.Length;
                loca[g * 4] = (byte)(at >> 24); loca[g * 4 + 1] = (byte)(at >> 16); loca[g * 4 + 2] = (byte)(at >> 8); loca[g * 4 + 3] = (byte)at;
                if (g == count || !keep.Contains(g)) continue;
                outline.Write(d, glyf + Loca(g), Loca(g + 1) - Loca(g));
                while (outline.Length % 4 != 0) outline.WriteByte(0);
            }
            SortedDictionary<string, byte[]> parts = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string t in new[] { "cvt ", "fpgm", "head", "hhea", "hmtx", "maxp", "prep" })
                if (tables.ContainsKey(t)) { byte[] b = new byte[tables[t].Value]; Array.Copy(d, tables[t].Key, b, 0, b.Length); parts[t] = b; }
            parts["head"][50] = 0; parts["head"][51] = 1;
            parts["glyf"] = outline.ToArray();
            parts["loca"] = loca;
            MemoryStream m = new MemoryStream();
            Action<int> u16 = v => { m.WriteByte((byte)(v >> 8)); m.WriteByte((byte)v); };
            Action<uint> u32 = v => { u16((int)(v >> 16)); u16((int)(v & 0xFFFF)); };
            int log = (int)Math.Floor(Math.Log(parts.Count, 2)), range = (1 << log) * 16;
            u32(0x00010000); u16(parts.Count); u16(range); u16(log); u16(parts.Count * 16 - range);
            int pos = 12 + parts.Count * 16;
            foreach (KeyValuePair<string, byte[]> p in parts)
            {
                m.Write(Encoding.ASCII.GetBytes(p.Key), 0, 4);
                uint sum = 0;
                for (int i = 0; i < p.Value.Length; i++) unchecked { sum += (uint)p.Value[i] << 24 - i % 4 * 8; }
                u32(sum); u32((uint)pos); u32((uint)p.Value.Length);
                pos += (p.Value.Length + 3) / 4 * 4;
            }
            foreach (byte[] b in parts.Values) { m.Write(b, 0, b.Length); while (m.Length % 4 != 0) m.WriteByte(0); }
            return m.ToArray();
        }
    }
}
