using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using AutomationCad.Core;

namespace AutomationCad.Drawing
{
    /// <summary>Draws sheets, entities and symbols. All coordinates are millimetres (the Graphics transform does the scaling).</summary>
    public static class Renderer
    {
        public const float Margin = 10f;            // frame distance from the sheet edge
        public const float TitleBlockW = 190f;
        public const float TitleBlockH = 24f;
        public const float LineWidth = 0.25f;
        public const float WireWidth = 0.35f;
        public const float SymbolWidth = 0.35f;

        /// <summary>Colour of selected parts and of parts being placed (the accent colour of the theme; screen only).</summary>
        public static Color SelectColor = Color.FromArgb(11, 122, 91);
        public static readonly Color GhostColor = Color.FromArgb(120, 120, 120);

        // Drawing objects are cached: a page is redrawn on every mouse move, with the same few colours and widths.
        private struct PenKey : IEquatable<PenKey>
        {
            public int Color, Width, Style;         // width in 1/1000 mm
            public bool Equals(PenKey o) { return Color == o.Color && Width == o.Width && Style == o.Style; }
            public override bool Equals(object o) { return o is PenKey && Equals((PenKey)o); }
            public override int GetHashCode() { return unchecked((Color * 397 ^ Width) * 397 ^ Style); }
        }
        private static readonly Dictionary<PenKey, Pen> pens = new Dictionary<PenKey, Pen>();
        private static readonly Dictionary<string, Color?> colors = new Dictionary<string, Color?>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, SolidBrush> brushes = new Dictionary<int, SolidBrush>();
        private static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        private static readonly StringFormat textFormat = CreateFormat();

        private static StringFormat CreateFormat()
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return f;
        }

        public static Color ParseColor(string s, Color def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            Color? known;
            if (!colors.TryGetValue(s, out known))
            {
                // parsed once per colour text (a wrong text would otherwise be parsed, and fail, for every part on every repaint)
                known = null;
                int rgb;
                if (s[0] == '#')
                {
                    if (s.Length == 7 && int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                        known = Color.FromArgb(255, Color.FromArgb(rgb));
                }
                else
                {
                    Color c = Color.FromName(s.Trim());
                    if (c.IsKnownColor) known = c;
                }
                if (colors.Count > 2000) colors.Clear();
                colors[s] = known;
            }
            return known ?? def;
        }

        /// <summary>
        /// True only while the drawing is painted on the screen in the dark theme: the paper is dark, lines light and colours
        /// lighter. Printing, PDF and DXF never set it, so they always use the normal white-paper colours.
        /// </summary>
        public static bool DarkScreen;

        /// <summary>The colour a drawing colour gets on the dark screen sheet.</summary>
        public static Color DarkColor(Color c)
        {
            if (c.ToArgb() == SelectColor.ToArgb()) return c;
            float l = c.GetBrightness(), s = c.GetSaturation();
            if (s < 0.2f || l < 0.06f || l > 0.97f)
            {
                if (c.A < 255 && l < 0.25f) return c;             // a translucent dark colour is a shadow: it stays dark
                // black lines become light, the white paper dark, greys in between
                float t = (float)Math.Pow(l, 1.2);
                return Color.FromArgb(c.A, (int)(212 - 194 * t), (int)(214 - 195 * t), (int)(208 - 191 * t));
            }
            return FromHsl(c.A, c.GetHue(), Math.Min(1f, s * 1.05f), Math.Max(l, 0.68f));
        }

        private static Color FromHsl(int alpha, float h, float s, float l)
        {
            float q = l < 0.5f ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            Func<float, float> f = t =>
            {
                if (t < 0) t += 1;
                if (t > 1) t -= 1;
                if (t < 1f / 6) return p + (q - p) * 6 * t;
                if (t < 0.5f) return q;
                if (t < 2f / 3) return p + (q - p) * (2f / 3 - t) * 6;
                return p;
            };
            float hh = h / 360f;
            Func<float, int> b = v => Math.Max(0, Math.Min(255, (int)Math.Round(v * 255)));
            return Color.FromArgb(alpha, b(f(hh + 1f / 3)), b(f(hh)), b(f(hh - 1f / 3)));
        }

        public static Pen GetPen(Color c, float width, LineStyle style)
        {
            if (DarkScreen) c = DarkColor(c);
            PenKey key = new PenKey { Color = c.ToArgb(), Width = (int)Math.Round(width * 1000f), Style = (int)style };
            Pen p;
            if (pens.TryGetValue(key, out p)) return p;
            p = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            switch (style)
            {
                case LineStyle.Dashed: p.DashPattern = new[] { 7f, 4f }; p.StartCap = p.EndCap = LineCap.Flat; break;
                case LineStyle.Dotted: p.DashPattern = new[] { 1.5f, 4f }; p.StartCap = p.EndCap = LineCap.Flat; break;
                case LineStyle.DashDot: p.DashPattern = new[] { 9f, 4f, 1.5f, 4f }; p.StartCap = p.EndCap = LineCap.Flat; break;
            }
            pens[key] = p;
            return p;
        }

        public static SolidBrush GetBrush(Color c)
        {
            if (DarkScreen) c = DarkColor(c);
            SolidBrush b;
            if (!brushes.TryGetValue(c.ToArgb(), out b)) brushes[c.ToArgb()] = b = new SolidBrush(c);
            return b;
        }

        public static Font GetFont(float size, bool bold)
        {
            string key = size.ToString("0.##", CultureInfo.InvariantCulture) + (bold ? "b" : "");
            Font f;
            if (!fonts.TryGetValue(key, out f))
                fonts[key] = f = new Font("Arial", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.World);
            return f;
        }

        // ---------------------------------------------------------------- text
        public static void DrawText(Graphics g, string text, float x, float y, float size, HAlign align, VAlign valign,
            float rot, bool bold, Color color)
        {
            if (string.IsNullOrEmpty(text) || size <= 0) return;
            Font font = GetFont(size, bold);
            Brush brush = GetBrush(color);
            string[] lines = text.IndexOf('\n') < 0 && text.IndexOf('\r') < 0 ? new[] { text } : text.Replace("\r", "").Split('\n');
            float lineH = size * 1.25f;
            float total = lines.Length * lineH;
            float top = valign == VAlign.Top ? 0 : valign == VAlign.Middle ? -total / 2 : -total;

            GraphicsState state = g.Save();
            g.TranslateTransform(x, y);
            if (rot != 0) g.RotateTransform(-rot);
            for (int i = 0; i < lines.Length; i++)
            {
                float lx = 0;
                if (align != HAlign.Left)
                {
                    float w = g.MeasureString(lines[i], font, new PointF(0, 0), textFormat).Width;
                    lx = align == HAlign.Center ? -w / 2 : -w;
                }
                g.DrawString(lines[i], font, brush, lx, top + i * lineH, textFormat);
            }
            g.Restore(state);
        }

        // ---------------------------------------------------------------- entities
        public static void DrawEntity(Graphics g, Entity e, bool selected, float defWidth, Color defColor)
        {
            Color color = selected ? SelectColor : ParseColor(e.Color, defColor);

            SymbolEntity sym = e as SymbolEntity;
            if (sym != null) { DrawSymbol(g, sym, color); return; }

            TextEntity t = e as TextEntity;
            if (t != null)
            {
                DrawText(g, t.DisplayText, t.X, t.Y, t.Size, t.Align, t.VAlign, t.Rot, t.Bold, color);
                return;
            }

            StrokeEntity se = e as StrokeEntity;
            if (se == null) return;
            Pen pen = GetPen(color, se.Width > 0 ? se.Width : defWidth, se.Style);

            PolyEntity poly = e as PolyEntity;
            if (poly != null)
            {
                if (poly.Points.Count < 2) return;
                PointF[] pts = poly.Points.ToArray();
                LineEntity line = e as LineEntity;
                if (line != null && line.Closed && pts.Length > 2)
                {
                    if (line.Fill) g.FillPolygon(GetBrush(color), pts);
                    g.DrawPolygon(pen, pts);
                }
                else g.DrawLines(pen, pts);

                WireEntity wire = e as WireEntity;
                if (wire != null && !string.IsNullOrEmpty(wire.Label)) DrawWireLabel(g, wire, color);
                if (wire != null && wire.Cable != "") DrawCableMark(g, wire, color);
                return;
            }

            RectEntity r = e as RectEntity;
            if (r != null)
            {
                if (r.Fill) g.FillRectangle(GetBrush(color), r.X, r.Y, r.W, r.H);
                g.DrawRectangle(pen, r.X, r.Y, r.W, r.H);
                return;
            }

            CircleEntity c = e as CircleEntity;
            if (c != null && c.R > 0)
            {
                if (c.Fill) g.FillEllipse(GetBrush(color), c.X - c.R, c.Y - c.R, 2 * c.R, 2 * c.R);
                g.DrawEllipse(pen, c.X - c.R, c.Y - c.R, 2 * c.R, 2 * c.R);
                return;
            }

            ArcEntity a = e as ArcEntity;
            if (a != null && a.R > 0 && a.Sweep != 0)
                g.DrawArc(pen, a.X - a.R, a.Y - a.R, 2 * a.R, 2 * a.R, a.Start, a.Sweep);
        }

        private static void DrawWireLabel(Graphics g, WireEntity wire, Color color)
        {
            // Label sits at the middle of the longest segment.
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
            if (vertical) DrawText(g, wire.Label, mx + 1, my, 2.5f, HAlign.Left, VAlign.Middle, 0, false, color);
            else DrawText(g, wire.Label, mx, my - 0.5f, 2.5f, HAlign.Center, VAlign.Bottom, 0, false, color);
        }

        /// <summary>Where the cable mark of a wire is drawn: a quarter along its longest segment (the wire number sits in the middle).</summary>
        public static void CableMarkPlace(WireEntity wire, out PointF at, out bool vertical)
        {
            int best = 0;
            float bestLen = -1;
            for (int i = 0; i + 1 < wire.Points.Count; i++)
            {
                float len = Geo.Dist(wire.Points[i], wire.Points[i + 1]);
                if (len > bestLen) { bestLen = len; best = i; }
            }
            PointF p1 = wire.Points[best], p2 = wire.Points[best + 1];
            at = new PointF(p1.X + (p2.X - p1.X) * 0.25f, p1.Y + (p2.Y - p1.Y) * 0.25f);
            vertical = Math.Abs(p2.X - p1.X) < Math.Abs(p2.Y - p1.Y);
        }

        public static string CableText(WireEntity wire) { return wire.Cable + (wire.Core != "" ? ":" + wire.Core : ""); }

        /// <summary>Cable mark: a short slanted stroke across the wire with cable and core, e.g. -W1:BK.</summary>
        private static void DrawCableMark(Graphics g, WireEntity wire, Color color)
        {
            PointF at; bool vertical;
            CableMarkPlace(wire, out at, out vertical);
            Pen pen = GetPen(color, 0.25f, LineStyle.Solid);
            g.DrawLine(pen, at.X - 1.5f, at.Y + 1.2f, at.X + 1.5f, at.Y - 1.2f);
            if (vertical) DrawText(g, CableText(wire), at.X - 1.2f, at.Y, 2f, HAlign.Right, VAlign.Middle, 0, false, color);
            else DrawText(g, CableText(wire), at.X, at.Y + 1.2f, 2f, HAlign.Center, VAlign.Top, 0, false, color);
        }

        public static void DrawSymbol(Graphics g, SymbolEntity s, Color color)
        {
            SymbolDef def = s.Def;
            if (def == null)
            {
                Pen missing = GetPen(Color.Red, 0.3f, LineStyle.Dashed);
                g.DrawRectangle(missing, s.X - 5, s.Y - 5, 10, 10);
                DrawText(g, "? " + s.Symbol, s.X + 6, s.Y, 2.5f, HAlign.Left, VAlign.Middle, 0, false, Color.Red);
                return;
            }

            GraphicsState state = g.Save();
            g.TranslateTransform(s.X, s.Y);
            if (s.Rot != 0) g.RotateTransform(s.Rot);
            if (s.Mirror) g.ScaleTransform(-1, 1);
            foreach (Entity gr in def.Graphics)
            {
                if (gr is TextEntity || gr is SymbolEntity) continue;
                DrawEntity(g, gr, false, SymbolWidth, string.IsNullOrEmpty(gr.Color) ? color : ParseColor(gr.Color, color));
            }
            g.Restore(state);

            // Texts stay upright and readable whatever the rotation of the symbol.
            bool flip = s.Mirror ^ (s.Rot == 180);
            bool sideways = s.Rot == 90 || s.Rot == 270;
            foreach (TextEntity t in def.Graphics.OfType<TextEntity>())
            {
                PointF p = s.ToPage(t.X, t.Y);
                DrawText(g, t.DisplayText, p.X, p.Y, t.Size, FlipAlign(t.Align, flip), t.VAlign, 0, t.Bold, color);
            }

            if (def.ShowPinNames)
            {
                foreach (PinDef pin in def.Pins)
                {
                    if (string.IsNullOrEmpty(pin.Name)) continue;
                    float lx = pin.HasLabelPos ? pin.LabelX : pin.X - 1;
                    float ly = pin.HasLabelPos ? pin.LabelY : (pin.Y <= 0 ? pin.Y + 3.5f : pin.Y - 1);
                    PointF p = s.ToPage(lx, ly);
                    HAlign a = sideways ? HAlign.Center : FlipAlign(pin.HasLabelPos ? HAlign.Left : HAlign.Right, flip);
                    DrawText(g, pin.Name, p.X, p.Y, 2f, a, VAlign.Bottom, 0, false, color);
                }
            }

            if (!string.IsNullOrEmpty(s.Tag) || !string.IsNullOrEmpty(s.Description))
            {
                PointF p = s.ToPage(def.TagX, def.TagY);
                HAlign a = sideways ? HAlign.Left : FlipAlign(HAlign.Left, flip);
                DrawText(g, s.Tag, p.X, p.Y, 3f, a, VAlign.Bottom, 0, true, color);
                DrawText(g, s.Description, p.X, p.Y + 0.5f, 2.2f, a, VAlign.Top, 0, false, color);
            }
            // where the other parts of the same device are (page.column), in blue under the description
            if (xrefIndex != null && !string.IsNullOrEmpty(s.Tag))
            {
                string refs = Xref.Text(xrefIndex, s, xrefPage);
                if (refs != "")
                {
                    PointF p = s.ToPage(def.TagX, def.TagY);
                    HAlign a = sideways ? HAlign.Left : FlipAlign(HAlign.Left, flip);
                    float dy = 0.5f + (string.IsNullOrEmpty(s.Description) ? 0f : 2.9f * s.Description.Split('\n').Length);
                    DrawText(g, refs, p.X, p.Y + dy, 2f, a, VAlign.Top, 0, false, color == Color.Black ? XrefColor : color);
                }
            }
        }

        /// <summary>Show the automatic cross-references (View menu).</summary>
        public static bool ShowXrefs = true;
        public static readonly Color XrefColor = Color.FromArgb(15, 108, 189);
        private static Dictionary<string, List<Xref.Place>> xrefIndex;      // set while a page is drawn
        private static Page xrefPage;

        private static HAlign FlipAlign(HAlign a, bool flip)
        {
            if (!flip) return a;
            return a == HAlign.Left ? HAlign.Right : a == HAlign.Right ? HAlign.Left : a;
        }

        // ---------------------------------------------------------------- page
        public static readonly Color HiddenColor = Color.FromArgb(205, 205, 212);

        public static LineStyle ToLineStyle(FrameStyle f)
        {
            return f == FrameStyle.Dashed ? LineStyle.Dashed : f == FrameStyle.Dotted ? LineStyle.Dotted
                : f == FrameStyle.DashDot ? LineStyle.DashDot : LineStyle.Solid;
        }

        /// <summary>Colour of the option an expression belongs to (black when it has none).</summary>
        public static Color OptionColor(Project prj, string expr, Color def)
        {
            if (string.IsNullOrEmpty(expr)) return def;
            OptionDef o = prj.FindOption(OptionExpr.Primary(expr));
            return o == null ? def : ParseColor(o.Color, def);
        }

        /// <summary>Draws a complete page (used for printing; the canvas draws the same parts itself).</summary>
        public static void DrawPage(Graphics g, Project prj, Page page, ICollection<Entity> selected)
        {
            DrawSheet(g, prj, page);
            if (page.LoadError != null)
            {
                DrawText(g, "This page file could not be read:\n" + page.LoadError, 20, 30, 5, HAlign.Left, VAlign.Top, 0, false, Color.Red);
                return;
            }
            DrawEntities(g, prj, page, selected, false);
            DrawOptionFrames(g, prj, page);
        }

        /// <summary>Draws the entities of the shown option combination. showHidden: the others are drawn pale (option edit mode).</summary>
        public static void DrawEntities(Graphics g, Project prj, Page page, ICollection<Entity> selected, bool showHidden)
        {
            Color pageColor = OptionColor(prj, page.Opt, Color.Black);
            xrefIndex = ShowXrefs && page.Generated == "" ? Xref.Build(prj) : null;
            xrefPage = page;
            try { DrawEntitiesCore(g, prj, page, selected, showHidden, pageColor); }
            finally { xrefIndex = null; xrefPage = null; }
        }

        private static void DrawEntitiesCore(Graphics g, Project prj, Page page, ICollection<Entity> selected, bool showHidden, Color pageColor)
        {
            if (selected != null && selected.Count > 8 && !(selected is HashSet<Entity>)) selected = new HashSet<Entity>(selected);   // quick "is it selected?"
            foreach (Entity e in page.Entities)
            {
                bool visible = prj.Visible(e.Opt);
                if (!visible && !showHidden) continue;
                bool sel = selected != null && selected.Contains(e);
                Color c = visible ? OptionColor(prj, e.Opt, pageColor) : HiddenColor;
                DrawEntity(g, e, sel, e is WireEntity ? WireWidth : LineWidth, c);
            }
            Brush dot = GetBrush(pageColor);
            foreach (PointF j in Junctions(page, prj)) g.FillEllipse(dot, j.X - 0.7f, j.Y - 0.7f, 1.4f, 1.4f);
        }

        /// <summary>Frames around the parts of each option, in the line style of the option, with the option id as a label.</summary>
        public static void DrawOptionFrames(Graphics g, Project prj, Page page)
        {
            foreach (OptionDef opt in prj.Options)
            {
                if (opt.Frame == FrameStyle.None) continue;
                List<RectangleF> rects = new List<RectangleF>();
                foreach (Entity e in page.Entities)
                {
                    if (e is RawEntity || !prj.Visible(e.Opt)) continue;
                    if (!string.Equals(OptionExpr.Primary(e.Opt), opt.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    RectangleF b = e.Bounds();
                    b.Inflate(3.5f, 3.5f);
                    rects.Add(b);
                }
                // Merge overlapping boxes so that parts that belong together get one frame.
                bool merged = true;
                while (merged)
                {
                    merged = false;
                    for (int i = 0; i < rects.Count && !merged; i++)
                        for (int k = i + 1; k < rects.Count && !merged; k++)
                            if (rects[i].IntersectsWith(rects[k]))
                            {
                                rects[i] = RectangleF.Union(rects[i], rects[k]);
                                rects.RemoveAt(k);
                                merged = true;
                            }
                }
                Color c = ParseColor(opt.Color, Color.FromArgb(90, 90, 90));
                Pen pen = GetPen(c, 0.3f, ToLineStyle(opt.Frame));
                foreach (RectangleF r in rects)
                {
                    g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                    DrawText(g, opt.Id, r.X + 0.5f, r.Y - 0.4f, 2.2f, HAlign.Left, VAlign.Bottom, 0, true, c);
                }
            }
        }

        /// <summary>Connection dots: a wire end that lands on the middle of another wire, or 3+ wire ends in one point.</summary>
        public static List<PointF> Junctions(Page page, Project prj)
        {
            List<PointF> result = new List<PointF>();
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && (prj == null || prj.Visible(w.Opt))).ToList();
            List<PointF> ends = new List<PointF>();
            foreach (WireEntity w in wires) { ends.Add(w.Points[0]); ends.Add(w.Points[w.Points.Count - 1]); }
            RectangleF[] boxes = WireBoxes(wires);

            foreach (PointF p in ends)
            {
                if (result.Any(r => Geo.Dist(r, p) < 0.05f)) continue;
                if (ends.Count(q => Math.Abs(q.X - p.X) < 0.05f && Math.Abs(q.Y - p.Y) < 0.05f && Geo.Dist(q, p) < 0.05f) >= 3) { result.Add(p); continue; }
                for (int k = 0; k < wires.Count; k++)
                {
                    if (!boxes[k].Contains(p)) continue;              // most wires are nowhere near the point
                    WireEntity w = wires[k];
                    bool found = false;
                    for (int i = 0; i + 1 < w.Points.Count && !found; i++)
                    {
                        PointF a = w.Points[i], b = w.Points[i + 1];
                        bool interiorVertex = i > 0 && Geo.Dist(p, a) < 0.05f;
                        bool onSegment = Geo.DistToSegment(p, a, b) < 0.05f && Geo.Dist(p, a) > 0.05f && Geo.Dist(p, b) > 0.05f;
                        if (interiorVertex || onSegment) found = true;
                    }
                    if (found) { result.Add(p); break; }
                }
            }
            return result;
        }

        /// <summary>Bounding boxes of the wires (a little larger), to skip wires that cannot touch a point.</summary>
        public static RectangleF[] WireBoxes(IList<WireEntity> wires)
        {
            RectangleF[] boxes = new RectangleF[wires.Count];
            for (int i = 0; i < wires.Count; i++) boxes[i] = RectangleF.Inflate(Geo.BoundsOf(wires[i].Points), 0.1f, 0.1f);
            return boxes;
        }

        /// <summary>Wire ends that touch no pin and no other wire.</summary>
        public static List<PointF> OpenEnds(Page page, Func<Entity, bool> visible)
        {
            List<PointF> result = new List<PointF>();
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && visible(w)).ToList();
            if (wires.Count == 0) return result;
            RectangleF[] boxes = WireBoxes(wires);
            List<PointF> pins = page.Entities.OfType<SymbolEntity>().Where(s => visible(s)).SelectMany(s => s.PinPositions()).ToList();
            for (int i = 0; i < wires.Count; i++)
            {
                WireEntity w = wires[i];
                for (int e = 0; e < 2; e++)
                {
                    PointF end = e == 0 ? w.Points[0] : w.Points[w.Points.Count - 1];
                    bool connected = false;
                    foreach (PointF q in pins)
                        if (Math.Abs(q.X - end.X) < 0.05f && Math.Abs(q.Y - end.Y) < 0.05f && Geo.Dist(q, end) < 0.05f) { connected = true; break; }
                    for (int k = 0; k < wires.Count && !connected; k++)
                        if (k != i && boxes[k].Contains(end) && wires[k].Hit(end, 0.05f)) connected = true;
                    if (!connected) result.Add(end);
                }
            }
            return result;
        }

        private static string Lbl(string en, string tr) { return App.Lang == "tr" ? tr : en; }

        public static void DrawSheet(Graphics g, Project prj, Page page)
        {
            float w = prj.SheetWidth, h = prj.SheetHeight, m = Margin;
            g.FillRectangle(GetBrush(Color.White), 0, 0, w, h);
            Pen thin = GetPen(Color.Black, 0.18f, LineStyle.Solid);
            Pen frame = GetPen(Color.Black, 0.5f, LineStyle.Solid);
            Color gray = Color.FromArgb(90, 90, 90);
            g.DrawRectangle(thin, 0, 0, w, h);
            g.DrawRectangle(frame, m, m, w - 2 * m, h - 2 * m);

            // Column numbers (1..10) and row letters (A..F) for cross references.
            const int cols = 10, rows = 6;
            float cw = (w - 2 * m) / cols, rh = (h - 2 * m) / rows;
            for (int i = 0; i < cols; i++)
            {
                if (i > 0) g.DrawLine(thin, m + i * cw, m - 3, m + i * cw, m);
                DrawText(g, (i + 1).ToString(), m + (i + 0.5f) * cw, m - 1, 3, HAlign.Center, VAlign.Bottom, 0, false, gray);
            }
            for (int i = 0; i < rows; i++)
            {
                if (i > 0) g.DrawLine(thin, m - 3, m + i * rh, m, m + i * rh);
                DrawText(g, ((char)('A' + i)).ToString(), m / 2, m + (i + 0.5f) * rh, 3, HAlign.Center, VAlign.Middle, 0, false, gray);
            }

            // Title block (bottom right, inside the frame).
            float x0 = w - m - TitleBlockW, y0 = h - m - TitleBlockH, rowH = TitleBlockH / 3;
            float xa = x0 + 60, xb = x0 + 160, x1 = w - m;
            g.DrawRectangle(frame, x0, y0, TitleBlockW, TitleBlockH);
            g.DrawLine(thin, xa, y0, xa, y0 + TitleBlockH);
            g.DrawLine(thin, xb, y0, xb, y0 + TitleBlockH);
            g.DrawLine(thin, x0, y0 + rowH, xa, y0 + rowH);
            g.DrawLine(thin, x0, y0 + 2 * rowH, x1, y0 + 2 * rowH);
            g.DrawLine(thin, xb, y0 + rowH, x1, y0 + rowH);
            g.DrawLine(thin, x0 + 30, y0 + 2 * rowH, x0 + 30, y0 + TitleBlockH);

            // Pages that are not part of the shown option combination are not counted.
            List<Page> active = prj.Pages.Where(p => p == page || prj.PageActive(p)).ToList();
            int index = active.IndexOf(page) + 1;

            if (!string.IsNullOrEmpty(page.Opt))
            {
                // A page that exists only for an option gets a second frame in the colour / line style of that option.
                OptionDef po = prj.FindOption(OptionExpr.Primary(page.Opt));
                Color pc = po != null ? ParseColor(po.Color, Color.FromArgb(90, 90, 90)) : Color.FromArgb(90, 90, 90);
                Pen pp = GetPen(pc, 0.8f, po != null && po.Frame != FrameStyle.None ? ToLineStyle(po.Frame) : LineStyle.Solid);
                g.DrawRectangle(pp, 3, 3, w - 6, h - 6);
                string label = Lbl("Option page: ", "Opsiyon sayfası: ") + page.Opt + (po != null && !po.Name.IsEmpty ? "  (" + po.Name.Get(App.Lang) + ")" : "");
                DrawText(g, label, m + 2, h - 4f, 2.8f, HAlign.Left, VAlign.Bottom, 0, true, pc);
            }
            if (prj.Options.Count > 0)
            {
                string combo = prj.ShowAllOptions ? Lbl("all options shown", "tüm opsiyonlar gösteriliyor")
                    : prj.ActiveOptions.Count == 0 ? Lbl("none", "yok") : string.Join(" + ", prj.ActiveOptions.OrderBy(x => x));
                DrawText(g, Lbl("Options: ", "Opsiyonlar: ") + combo, w - m - 2, h - 4f, 2.8f, HAlign.Right, VAlign.Bottom, 0, false, gray);
            }
            Cell(g, x0, y0, Lbl("Customer", "Müşteri"), prj.Customer, false);
            Cell(g, x0, y0 + rowH, Lbl("Project No", "Proje No"), prj.ProjectNo, false);
            Cell(g, x0, y0 + 2 * rowH, Lbl("Drawn by", "Çizen"), prj.DrawnBy, false);
            Cell(g, x0 + 30, y0 + 2 * rowH, Lbl("Date", "Tarih"), prj.Date, false);
            Cell(g, xa, y0, Lbl("Project", "Proje"), "", false);
            DrawText(g, prj.Name, xa + 3, y0 + rowH + 1, 5, HAlign.Left, VAlign.Middle, 0, true, Color.Black);
            Cell(g, xa, y0 + 2 * rowH, Lbl("Page title", "Sayfa adı"), page.Title.Get(App.Lang), true);
            Cell(g, xb, y0, Lbl("Rev.", "Rev."), prj.Revision, false);
            Cell(g, xb, y0 + rowH, Lbl("Page no", "Sayfa no"), page.Id, true);
            Cell(g, xb, y0 + 2 * rowH, Lbl("Page", "Sayfa"), index + " / " + active.Count, false);
        }

        private static void Cell(Graphics g, float x, float y, string label, string value, bool bold)
        {
            DrawText(g, label, x + 1, y + 0.6f, 1.8f, HAlign.Left, VAlign.Top, 0, false, Color.FromArgb(110, 110, 110));
            DrawText(g, value, x + 2, y + 7.4f, 3.2f, HAlign.Left, VAlign.Bottom, 0, bold, Color.Black);
        }
    }
}
