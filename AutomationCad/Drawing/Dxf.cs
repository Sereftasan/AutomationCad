using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AutomationCad.Core;

namespace AutomationCad.Drawing
{
    /// <summary>
    /// Writes a page as an AutoCAD DXF file (R12, readable by every CAD program): frame and title block, lines, wires with their
    /// numbers, circles, arcs, texts and junction dots; every symbol is a block (INSERT) with its tag and description as
    /// attributes. Y points up in DXF, so y becomes sheet height - y. Turkish letters are written in code page 1254, \U+XXXX is used
    /// for the few letters the Turkish code page does not have; the file is written in that code page (ANSI_1254). The layout follows the Renderer: keep both in step.
    /// </summary>
    public class DxfWriter
    {
        private readonly StringBuilder sb = new StringBuilder();
        private readonly Project prj;
        private readonly Page page;
        private readonly float H;
        private Dictionary<string, List<Xref.Place>> xref;

        private DxfWriter(Project p, Page pg)
        {
            prj = p;
            page = pg;
            H = p.SheetHeight;
        }

        /// <summary>Turkish Windows code page, the one named in the file header ($DWGCODEPAGE ANSI_1254); null when not available.</summary>
        private static readonly Encoding Cp1254 = GetCp1254();

        private static Encoding GetCp1254()
        {
            try { return Encoding.GetEncoding(1254, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback); }
            catch (Exception) { return null; }
        }

        private static readonly Dictionary<char, bool> inCodePage = new Dictionary<char, bool>();

        private static bool InCodePage(char c)
        {
            if (Cp1254 == null) return false;
            bool ok;
            lock (inCodePage)
            {
                if (inCodePage.TryGetValue(c, out ok)) return ok;
                try { Cp1254.GetBytes(new[] { c }); ok = true; }
                catch (EncoderFallbackException) { ok = false; }
                inCodePage[c] = ok;
            }
            return ok;
        }

        public static void Save(Project p, Page pg, string file)
        {
            File.WriteAllText(file, Write(p, pg), Cp1254 ?? Encoding.ASCII);
        }

        public static string Write(Project p, Page pg)
        {
            DxfWriter w = new DxfWriter(p, pg);
            w.WriteAll();
            return w.sb.ToString();
        }

        // ------------------------------------------------------------ low level
        private void G(int code, string value) { sb.Append(code).Append("\r\n").Append(value).Append("\r\n"); }
        private void G(int code, double value) { G(code, value.ToString("0.####", CultureInfo.InvariantCulture)); }
        private void G(int code, int value) { G(code, value.ToString(CultureInfo.InvariantCulture)); }
        private void P(int code, float x, float y) { G(code, x); G(code + 10, H - y); }            // page point -> DXF point
        private void L(int code, float x, float y) { G(code, x); G(code + 10, -y); }               // symbol point -> block point

        /// <summary>Text for DXF: the letters of the Turkish code page as they are (the file is written in it), others as \U+XXXX.</summary>
        public static string Escape(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if (c >= 32 && c < 127) b.Append(c);
                else if (c >= 160 && InCodePage(c)) b.Append(c);
                else if (c >= 32) b.Append("\\U+").Append(((int)c).ToString("X4"));
            }
            return b.ToString();
        }

        private static readonly int[][] Aci =
        {
            new[] { 1, 255, 0, 0 }, new[] { 2, 255, 255, 0 }, new[] { 3, 0, 255, 0 }, new[] { 4, 0, 255, 255 }, new[] { 5, 0, 0, 255 },
            new[] { 6, 255, 0, 255 }, new[] { 8, 128, 128, 128 }, new[] { 9, 192, 192, 192 }, new[] { 30, 255, 127, 0 },
            new[] { 94, 0, 127, 0 }, new[] { 150, 0, 127, 255 }, new[] { 14, 127, 0, 0 }, new[] { 174, 0, 63, 127 }, new[] { 200, 127, 0, 255 }
        };

        /// <summary>AutoCAD colour number of a colour; black (and near black) stays "by layer".</summary>
        public static int ColorIndex(Color c)
        {
            if (c.R < 50 && c.G < 50 && c.B < 50) return 256;
            int best = 7; double d = double.MaxValue;
            foreach (int[] a in Aci)
            {
                double dd = Math.Pow(a[1] - c.R, 2) + Math.Pow(a[2] - c.G, 2) + Math.Pow(a[3] - c.B, 2);
                if (dd < d) { d = dd; best = a[0]; }
            }
            return best;
        }

        private static string LineType(LineStyle s)
        {
            switch (s)
            {
                case LineStyle.Dashed: return "DASHED";
                case LineStyle.Dotted: return "DOT";
                case LineStyle.DashDot: return "DASHDOT";
                default: return "CONTINUOUS";
            }
        }

        private void Common(string layer, int color, string ltype = null)
        {
            G(8, layer);
            if (!string.IsNullOrEmpty(ltype) && ltype != "CONTINUOUS") G(6, ltype);
            if (color != 256) G(62, color);
        }

        private static string BlockName(string symbolId)
        {
            StringBuilder b = new StringBuilder("AC_");
            foreach (char c in symbolId) b.Append(char.IsLetterOrDigit(c) && c < 128 ? char.ToUpperInvariant(c) : '_');
            return b.ToString();
        }

        // ------------------------------------------------------------ primitives (page coordinates; local = inside a block)
        private void Line(string layer, int color, string lt, float x1, float y1, float x2, float y2, bool local = false)
        {
            G(0, "LINE"); Common(layer, color, lt);
            if (local) { L(10, x1, y1); L(11, x2, y2); } else { P(10, x1, y1); P(11, x2, y2); }
        }

        private void Poly(string layer, int color, string lt, IList<PointF> pts, bool closed, bool local = false)
        {
            if (pts.Count < 2) return;
            if (pts.Count == 2 && !closed) { Line(layer, color, lt, pts[0].X, pts[0].Y, pts[1].X, pts[1].Y, local); return; }
            G(0, "POLYLINE"); Common(layer, color, lt); G(66, 1); G(10, 0.0); G(20, 0.0); G(30, 0.0); G(70, closed ? 1 : 0);
            foreach (PointF p in pts)
            {
                G(0, "VERTEX"); G(8, layer);
                if (local) L(10, p.X, p.Y); else P(10, p.X, p.Y);
            }
            G(0, "SEQEND"); G(8, layer);
        }

        private void Circle(string layer, int color, string lt, float x, float y, float r, bool local = false)
        {
            G(0, "CIRCLE"); Common(layer, color, lt);
            if (local) L(10, x, y); else P(10, x, y);
            G(40, r);
        }

        /// <summary>Arc of the drawing (start / sweep clockwise on the screen) as a DXF arc (counter-clockwise, y up).</summary>
        private void Arc(string layer, int color, string lt, float x, float y, float r, float start, float sweep, bool local = false)
        {
            if (sweep < 0) { start += sweep; sweep = -sweep; }
            double a0 = Norm(-(start + sweep)), a1 = Norm(-start);
            G(0, "ARC"); Common(layer, color, lt);
            if (local) L(10, x, y); else P(10, x, y);
            G(40, r); G(50, a0); G(51, a1);
        }

        private static double Norm(double a) { a %= 360; return a < 0 ? a + 360 : a; }

        /// <summary>Filled dot (a polyline with width, like the DONUT command).</summary>
        private void Dot(string layer, int color, float x, float y, float r)
        {
            G(0, "POLYLINE"); Common(layer, color); G(66, 1); G(10, 0.0); G(20, 0.0); G(30, 0.0); G(70, 1); G(40, r); G(41, r);
            G(0, "VERTEX"); G(8, layer); P(10, x - r / 2, y); G(42, 1.0);
            G(0, "VERTEX"); G(8, layer); P(10, x + r / 2, y); G(42, 1.0);
            G(0, "SEQEND"); G(8, layer);
        }

        private void Solid(string layer, int color, IList<PointF> pts, bool local = false)
        {
            if (pts.Count < 3 || pts.Count > 4) return;
            G(0, "SOLID"); Common(layer, color);
            PointF[] q = pts.Count == 3 ? new[] { pts[0], pts[1], pts[2], pts[2] } : new[] { pts[0], pts[1], pts[3], pts[2] };
            for (int i = 0; i < 4; i++) { if (local) L(10 + i, q[i].X, q[i].Y); else P(10 + i, q[i].X, q[i].Y); }
        }

        /// <summary>A text placed like Renderer.DrawText: each line is written on its own, centred on its line box.</summary>
        private void Text(string layer, int color, string text, float x, float y, float size, HAlign align, VAlign valign, float rot, bool bold = false, string attrTag = null)
        {
            if (string.IsNullOrEmpty(text) || size <= 0) return;
            string[] lines = text.Replace("\r", "").Split('\n');
            float lineH = size * 1.25f, total = lines.Length * lineH;
            float top = valign == VAlign.Top ? 0 : valign == VAlign.Middle ? -total / 2 : -total;
            double a = rot * Math.PI / 180;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] == "") continue;
                float d = top + (i + 0.5f) * lineH;
                float px = (float)(x + d * Math.Sin(a)), py = (float)(y + d * Math.Cos(a));
                G(0, attrTag != null ? "ATTRIB" : "TEXT"); Common(layer, color);
                P(10, px, py);
                G(40, size * 0.7f);
                G(1, Escape(lines[i]));
                if (rot != 0) G(50, rot);
                G(7, bold ? "BOLD" : "STANDARD");
                int h = align == HAlign.Center ? 1 : align == HAlign.Right ? 2 : 0;
                if (h != 0) G(72, h);
                P(11, px, py);
                if (attrTag != null) { G(2, i == 0 ? attrTag : attrTag + "_" + (i + 1)); G(70, 0); }
                G(73, 2);
            }
        }

        // ------------------------------------------------------------ sections
        private void WriteAll()
        {
            float W = prj.SheetWidth;
            G(0, "SECTION"); G(2, "HEADER");
            G(9, "$ACADVER"); G(1, "AC1009");
            G(9, "$DWGCODEPAGE"); G(3, "ANSI_1254");
            G(9, "$INSBASE"); G(10, 0.0); G(20, 0.0); G(30, 0.0);
            G(9, "$EXTMIN"); G(10, 0.0); G(20, 0.0); G(30, 0.0);
            G(9, "$EXTMAX"); G(10, W); G(20, H); G(30, 0.0);
            G(9, "$LIMMIN"); G(10, 0.0); G(20, 0.0);
            G(9, "$LIMMAX"); G(10, W); G(20, H);
            G(9, "$LUNITS"); G(70, 2);
            G(9, "$MEASUREMENT"); G(70, 1);
            G(0, "ENDSEC");

            G(0, "SECTION"); G(2, "TABLES");
            G(0, "TABLE"); G(2, "LTYPE"); G(70, 4);
            LType("CONTINUOUS", "Solid line", new double[0]);
            LType("DASHED", "Dashed __ __ __", new[] { 3.0, -1.5 });
            LType("DOT", "Dotted . . . .", new[] { 0.0, -1.0 });
            LType("DASHDOT", "Dash dot __ . __", new[] { 4.0, -1.0, 0.0, -1.0 });
            G(0, "ENDTAB");
            string[] layers = { "0", "FRAME", "WIRES", "GRAPHICS", "SYMBOLS", "TEXT", "TAGS", "XREF" };
            int[] colors = { 7, 8, 7, 7, 7, 7, 7, 5 };
            G(0, "TABLE"); G(2, "LAYER"); G(70, layers.Length);
            for (int i = 0; i < layers.Length; i++) { G(0, "LAYER"); G(2, layers[i]); G(70, 0); G(62, colors[i]); G(6, "CONTINUOUS"); }
            G(0, "ENDTAB");
            G(0, "TABLE"); G(2, "STYLE"); G(70, 2);
            Style("STANDARD", "arial.ttf");
            Style("BOLD", "arialbd.ttf");
            G(0, "ENDTAB");
            G(0, "ENDSEC");

            List<SymbolEntity> symbols = page.Entities.OfType<SymbolEntity>().Where(s => prj.Visible(s.Opt) && s.Def != null).ToList();
            G(0, "SECTION"); G(2, "BLOCKS");
            foreach (SymbolDef d in symbols.Select(s => s.Def).Distinct()) WriteBlock(d);
            G(0, "ENDSEC");

            G(0, "SECTION"); G(2, "ENTITIES");
            WriteSheet();
            xref = Renderer.ShowXrefs ? Xref.Build(prj) : null;
            foreach (Entity e in page.Entities)
            {
                if (!prj.Visible(e.Opt)) continue;
                Color c = Renderer.ParseColor(e.Color, Renderer.OptionColor(prj, e.Opt, Color.Black));
                WriteEntity(e, ColorIndex(c));
            }
            foreach (PointF j in Renderer.Junctions(page, prj)) Dot("WIRES", 256, j.X, j.Y, 1.4f);
            G(0, "ENDSEC");
            G(0, "EOF");
        }

        private void LType(string name, string desc, double[] pattern)
        {
            G(0, "LTYPE"); G(2, name); G(70, 0); G(3, desc); G(72, 65); G(73, pattern.Length);
            G(40, pattern.Sum(Math.Abs));
            foreach (double v in pattern) G(49, v);
        }

        private void Style(string name, string font)
        {
            G(0, "STYLE"); G(2, name); G(70, 0); G(40, 0.0); G(41, 1.0); G(50, 0.0); G(71, 0); G(42, 2.5); G(3, font); G(4, "");
        }

        private void WriteBlock(SymbolDef d)
        {
            string name = BlockName(d.Id);
            G(0, "BLOCK"); G(8, "0"); G(2, name); G(70, 2); G(10, 0.0); G(20, 0.0); G(30, 0.0); G(3, name);
            foreach (Entity gr in d.Graphics)
            {
                if (gr is TextEntity || gr is SymbolEntity) continue;               // texts stay upright: written on the page
                int col = string.IsNullOrEmpty(gr.Color) ? 0 : ColorIndex(Renderer.ParseColor(gr.Color, Color.Black));
                WriteShape(gr, "0", col, true);
            }
            G(0, "ATTDEF"); G(8, "0"); L(10, d.TagX, d.TagY); G(40, 2.1); G(1, ""); G(3, "Tag"); G(2, "TAG1"); G(70, 0);
            G(0, "ATTDEF"); G(8, "0"); L(10, d.TagX, d.TagY + 2.5f); G(40, 1.54); G(1, ""); G(3, "Description"); G(2, "DESC1"); G(70, 0);
            G(0, "ENDBLK"); G(8, "0");
        }

        /// <summary>Lines, rectangles, circles and arcs (page or block coordinates).</summary>
        private void WriteShape(Entity e, string layer, int color, bool local)
        {
            StrokeEntity se = e as StrokeEntity;
            string lt = se != null ? LineType(se.Style) : null;
            PolyEntity poly = e as PolyEntity;
            if (poly != null)
            {
                LineEntity line = e as LineEntity;
                bool closed = line != null && line.Closed && poly.Points.Count > 2;
                if (line != null && line.Fill && closed) Solid(layer, color, poly.Points, local);
                Poly(layer, color, lt, poly.Points, closed, local);
                return;
            }
            RectEntity r = e as RectEntity;
            if (r != null)
            {
                List<PointF> pts = new List<PointF> { new PointF(r.X, r.Y), new PointF(r.X + r.W, r.Y), new PointF(r.X + r.W, r.Y + r.H), new PointF(r.X, r.Y + r.H) };
                if (r.Fill) Solid(layer, color, pts, local);
                Poly(layer, color, lt, pts, true, local);
                return;
            }
            CircleEntity c = e as CircleEntity;
            if (c != null && c.R > 0)
            {
                if (c.Fill && !local) Dot(layer, color, c.X, c.Y, c.R * 2);
                Circle(layer, color, lt, c.X, c.Y, c.R, local);
                return;
            }
            ArcEntity a = e as ArcEntity;
            if (a != null && a.R > 0 && a.Sweep != 0) Arc(layer, color, lt, a.X, a.Y, a.R, a.Start, a.Sweep, local);
        }

        private void WriteEntity(Entity e, int color)
        {
            SymbolEntity s = e as SymbolEntity;
            if (s != null) { WriteSymbol(s, color); return; }
            TextEntity t = e as TextEntity;
            if (t != null) { Text("TEXT", color, t.DisplayText, t.X, t.Y, t.Size, t.Align, t.VAlign, t.Rot, t.Bold); return; }
            WireEntity w = e as WireEntity;
            if (w != null)
            {
                Poly("WIRES", color, LineType(w.Style), w.Points, false);
                if (!string.IsNullOrEmpty(w.Label)) WireLabel(w, color);
                if (w.Cable != "")
                {
                    PointF at; bool vertical;
                    Renderer.CableMarkPlace(w, out at, out vertical);
                    Line("WIRES", color, null, at.X - 1.5f, at.Y + 1.2f, at.X + 1.5f, at.Y - 1.2f);
                    if (vertical) Text("WIRES", color, Renderer.CableText(w), at.X - 1.2f, at.Y, 2f, HAlign.Right, VAlign.Middle, 0);
                    else Text("WIRES", color, Renderer.CableText(w), at.X, at.Y + 1.2f, 2f, HAlign.Center, VAlign.Top, 0);
                }
                return;
            }
            WriteShape(e, "GRAPHICS", color, false);
        }

        private void WireLabel(WireEntity wire, int color)
        {
            int best = 0;
            float bestLen = -1;
            for (int i = 0; i + 1 < wire.Points.Count; i++)
            {
                float len = Geo.Dist(wire.Points[i], wire.Points[i + 1]);
                if (len > bestLen) { bestLen = len; best = i; }
            }
            PointF p1 = wire.Points[best], p2 = wire.Points[best + 1];
            float mx = (p1.X + p2.X) / 2, my = (p1.Y + p2.Y) / 2;
            bool vertical = Math.Abs(p2.X - p1.X) < Math.Abs(p2.Y - p1.Y);
            if (vertical) Text("WIRES", color, wire.Label, mx + 1, my, 2.5f, HAlign.Left, VAlign.Middle, 0);
            else Text("WIRES", color, wire.Label, mx, my - 0.5f, 2.5f, HAlign.Center, VAlign.Bottom, 0);
        }

        private static HAlign Flip(HAlign a, bool flip)
        {
            if (!flip) return a;
            return a == HAlign.Left ? HAlign.Right : a == HAlign.Right ? HAlign.Left : a;
        }

        private void WriteSymbol(SymbolEntity s, int color)
        {
            SymbolDef def = s.Def;
            if (def == null) return;
            bool flip = s.Mirror ^ (s.Rot == 180);
            bool sideways = s.Rot == 90 || s.Rot == 270;
            bool attrs = !string.IsNullOrEmpty(s.Tag) || !string.IsNullOrEmpty(s.Description);
            G(0, "INSERT"); Common("SYMBOLS", color);
            if (attrs) G(66, 1);
            G(2, BlockName(def.Id));
            P(10, s.X, s.Y);
            if (s.Mirror) G(41, -1.0);
            if (s.Rot != 0) G(50, (360 - s.Rot) % 360);
            if (attrs)
            {
                PointF p = s.ToPage(def.TagX, def.TagY);
                HAlign a = sideways ? HAlign.Left : Flip(HAlign.Left, flip);
                Text("TAGS", color, string.IsNullOrEmpty(s.Tag) ? " " : s.Tag, p.X, p.Y, 3f, a, VAlign.Bottom, 0, true, "TAG1");
                if (!string.IsNullOrEmpty(s.Description)) Text("TAGS", color, s.Description, p.X, p.Y + 0.5f, 2.2f, a, VAlign.Top, 0, false, "DESC1");
                G(0, "SEQEND"); G(8, "SYMBOLS");
            }
            foreach (TextEntity t in def.Graphics.OfType<TextEntity>())
            {
                PointF p = s.ToPage(t.X, t.Y);
                Text("SYMBOLS", color, t.DisplayText, p.X, p.Y, t.Size, Flip(t.Align, flip), t.VAlign, 0, t.Bold);
            }
            if (def.ShowPinNames)
                foreach (PinDef pin in def.Pins)
                {
                    if (string.IsNullOrEmpty(pin.Name)) continue;
                    float lx = pin.HasLabelPos ? pin.LabelX : pin.X - 1;
                    float ly = pin.HasLabelPos ? pin.LabelY : (pin.Y <= 0 ? pin.Y + 3.5f : pin.Y - 1);
                    PointF p = s.ToPage(lx, ly);
                    HAlign a = sideways ? HAlign.Center : Flip(pin.HasLabelPos ? HAlign.Left : HAlign.Right, flip);
                    Text("SYMBOLS", color, pin.Name, p.X, p.Y, 2f, a, VAlign.Bottom, 0);
                }
            if (xref != null && !string.IsNullOrEmpty(s.Tag))
            {
                string refs = Xref.Text(xref, s, page);
                if (refs != "")
                {
                    PointF p = s.ToPage(def.TagX, def.TagY);
                    HAlign a = sideways ? HAlign.Left : Flip(HAlign.Left, flip);
                    float dy = 0.5f + (string.IsNullOrEmpty(s.Description) ? 0f : 2.9f * s.Description.Split('\n').Length);
                    Text("XREF", color == 256 ? 5 : color, refs, p.X, p.Y + dy, 2f, a, VAlign.Top, 0);
                }
            }
        }

        private string Lbl(string en, string tr) { return App.Lang == "tr" ? tr : en; }

        /// <summary>Frame, column numbers, row letters and title block, as Renderer.DrawSheet draws them.</summary>
        private void WriteSheet()
        {
            float w = prj.SheetWidth, h = prj.SheetHeight, m = Renderer.Margin;
            Poly("FRAME", 256, null, Rect(0, 0, w, h), true);
            Poly("FRAME", 256, null, Rect(m, m, w - 2 * m, h - 2 * m), true);
            const int cols = 10, rows = 6;
            float cw = (w - 2 * m) / cols, rh = (h - 2 * m) / rows;
            for (int i = 0; i < cols; i++)
            {
                if (i > 0) Line("FRAME", 256, null, m + i * cw, m - 3, m + i * cw, m);
                Text("FRAME", 256, (i + 1).ToString(CultureInfo.InvariantCulture), m + (i + 0.5f) * cw, m - 1, 3, HAlign.Center, VAlign.Bottom, 0);
            }
            for (int i = 0; i < rows; i++)
            {
                if (i > 0) Line("FRAME", 256, null, m - 3, m + i * rh, m, m + i * rh);
                Text("FRAME", 256, ((char)('A' + i)).ToString(), m / 2, m + (i + 0.5f) * rh, 3, HAlign.Center, VAlign.Middle, 0);
            }
            float x0 = w - m - Renderer.TitleBlockW, y0 = h - m - Renderer.TitleBlockH, rowH = Renderer.TitleBlockH / 3;
            float xa = x0 + 60, xb = x0 + 160, x1 = w - m;
            Poly("FRAME", 256, null, Rect(x0, y0, Renderer.TitleBlockW, Renderer.TitleBlockH), true);
            Line("FRAME", 256, null, xa, y0, xa, y0 + Renderer.TitleBlockH);
            Line("FRAME", 256, null, xb, y0, xb, y0 + Renderer.TitleBlockH);
            Line("FRAME", 256, null, x0, y0 + rowH, xa, y0 + rowH);
            Line("FRAME", 256, null, x0, y0 + 2 * rowH, x1, y0 + 2 * rowH);
            Line("FRAME", 256, null, xb, y0 + rowH, x1, y0 + rowH);
            Line("FRAME", 256, null, x0 + 30, y0 + 2 * rowH, x0 + 30, y0 + Renderer.TitleBlockH);
            List<Page> active = prj.Pages.Where(p => p == page || prj.PageActive(p)).ToList();
            int index = active.IndexOf(page) + 1;
            Cell(x0, y0, Lbl("Customer", "Müşteri"), prj.Customer, false);
            Cell(x0, y0 + rowH, Lbl("Project No", "Proje No"), prj.ProjectNo, false);
            Cell(x0, y0 + 2 * rowH, Lbl("Drawn by", "Çizen"), prj.DrawnBy, false);
            Cell(x0 + 30, y0 + 2 * rowH, Lbl("Date", "Tarih"), prj.Date, false);
            Cell(xa, y0, Lbl("Project", "Proje"), "", false);
            Text("FRAME", 256, prj.Name, xa + 3, y0 + rowH + 1, 5, HAlign.Left, VAlign.Middle, 0, true);
            Cell(xa, y0 + 2 * rowH, Lbl("Page title", "Sayfa adı"), page.Title.Get(App.Lang), true);
            Cell(xb, y0, "Rev.", prj.Revision, false);
            Cell(xb, y0 + rowH, Lbl("Page no", "Sayfa no"), page.Id, true);
            Cell(xb, y0 + 2 * rowH, Lbl("Page", "Sayfa"), index + " / " + active.Count, false);
        }

        private void Cell(float x, float y, string label, string value, bool bold)
        {
            Text("FRAME", 8, label, x + 1, y + 0.6f, 1.8f, HAlign.Left, VAlign.Top, 0);
            Text("FRAME", 256, value, x + 2, y + 7.4f, 3.2f, HAlign.Left, VAlign.Bottom, 0, bold);
        }

        private static List<PointF> Rect(float x, float y, float w, float h)
        {
            return new List<PointF> { new PointF(x, y), new PointF(x + w, y), new PointF(x + w, y + h), new PointF(x, y + h) };
        }
    }
}
