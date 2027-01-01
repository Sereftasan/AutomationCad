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
        public const float TitleBlockH = 20f;       // the title block along the bottom of the frame
        public const float BandWidth = 5f;          // the column numbers and row letters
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

        /// <summary>Set while a page is printed or written as PDF in black and white: every colour as a dark grey that still prints well.</summary>
        public static bool Mono;

        private static Color Grey(Color c)
        {
            int v = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
            if (v < 200) v = v < 40 ? 0 : v / 3;                 // a pale line would be lost on a black and white printer
            return Color.FromArgb(c.A, v, v, v);
        }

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
            if (DarkScreen) c = DarkColor(c); else if (Mono) c = Grey(c);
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
            if (DarkScreen) c = DarkColor(c); else if (Mono) c = Grey(c);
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
        public static void DrawText(Surface g, string text, float x, float y, float size, HAlign align, VAlign valign,
            float rot, bool bold, Color color)
        {
            if (string.IsNullOrEmpty(text) || size <= 0) return;
            Font font = GetFont(size, bold);
            Brush brush = GetBrush(color);
            string[] lines = text.IndexOf('\n') < 0 && text.IndexOf('\r') < 0 ? new[] { text } : text.Replace("\r", "").Split('\n');
            float lineH = size * 1.25f;
            float total = lines.Length * lineH;
            float top = valign == VAlign.Top ? 0 : valign == VAlign.Middle ? -total / 2 : -total;

            object state = g.Save();
            g.TranslateTransform(x, y);
            if (rot != 0) g.RotateTransform(-rot);
            for (int i = 0; i < lines.Length; i++)
            {
                float lx = 0;
                if (align != HAlign.Left)
                {
                    float w = g.TextWidth(lines[i], font, textFormat);
                    lx = align == HAlign.Center ? -w / 2 : -w;
                }
                g.DrawString(lines[i], font, brush, lx, top + i * lineH, textFormat);
            }
            g.Restore(state);
        }

        // ---------------------------------------------------------------- entities
        public static void DrawEntity(Surface g, Entity e, bool selected, float defWidth, Color defColor)
        {
            Color color = selected ? SelectColor : ParseColor(e.Color, defColor);

            SymbolEntity sym = e as SymbolEntity;
            if (sym != null) { DrawSymbol(g, sym, color); return; }

            ParamTableEntity table = e as ParamTableEntity;
            if (table != null) { foreach (Entity p in table.Parts()) DrawEntity(g, p, false, defWidth, color); return; }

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
                if (wire != null) { DrawWireText(g, WireText.Number(wire), color); DrawWireText(g, WireText.Note(wire), color); }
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

        private static void DrawWireText(Surface g, TextEntity t, Color color)
        {
            if (t != null) DrawText(g, t.Text, t.X, t.Y, t.Size, t.Align, t.VAlign, t.Rot, false, color);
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
        private static void DrawCableMark(Surface g, WireEntity wire, Color color)
        {
            PointF at; bool vertical;
            CableMarkPlace(wire, out at, out vertical);
            Pen pen = GetPen(color, 0.25f, LineStyle.Solid);
            g.DrawLine(pen, at.X - 1.5f, at.Y + 1.2f, at.X + 1.5f, at.Y - 1.2f);
            if (vertical) DrawText(g, CableText(wire), at.X - 1.2f, at.Y, 2f, HAlign.Right, VAlign.Middle, 0, false, color);
            else DrawText(g, CableText(wire), at.X, at.Y + 1.2f, 2f, HAlign.Center, VAlign.Top, 0, false, color);
        }

        public static void DrawSymbol(Surface g, SymbolEntity s, Color color)
        {
            SymbolDef def = s.Def;
            if (def == null)
            {
                Pen missing = GetPen(Color.Red, 0.3f, LineStyle.Dashed);
                g.DrawRectangle(missing, s.X - 5, s.Y - 5, 10, 10);
                DrawText(g, "? " + s.Symbol, s.X + 6, s.Y, 2.5f, HAlign.Left, VAlign.Middle, 0, false, Color.Red);
                return;
            }

            object state = g.Save();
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
            foreach (TextEntity t in s.PageTexts())
                DrawText(g, t.DisplayText, t.X, t.Y, t.Size, t.Align, t.VAlign, t.Rot, t.Bold, string.IsNullOrEmpty(t.Color) ? color : ParseColor(t.Color, color));

            foreach (LabelText t in Labels.PinNames(s)) DrawLabel(g, t, color);
            foreach (LabelText t in Labels.CoreColors(s)) DrawLabel(g, t, color);

            SymbolLabel label = null;
            if (labels != null) labels.TryGetValue(s, out label);
            if (label == null)
            {
                // alone (a preview, a symbol being placed, one of an option not shown): where the symbol wants its tag
                if (string.IsNullOrEmpty(s.Tag) && string.IsNullOrEmpty(s.Description)) return;
                bool upright = s.Rot == 90 || s.Rot == 270;
                PointF p = s.TagAt != null ? new PointF(s.X + s.TagAt.Value.X, s.Y + s.TagAt.Value.Y) : s.ToPage(def.TagX, def.TagY);
                HAlign a = s.TagAt != null ? HAlign.Left : upright ? HAlign.Left : FlipAlign(def.TagAlign, s.Mirror ^ (s.Rot == 180));
                DrawText(g, s.Tag, p.X, p.Y, def.TagSize, a, VAlign.Bottom, 0, def.TagBold, color);
                DrawText(g, s.Description, p.X, p.Y + 0.5f, Labels.DescSize, a, VAlign.Top, 0, false, color);
                return;
            }
            foreach (LabelText t in label.Texts) DrawLabel(g, t, color);
            foreach (LabelText t in label.References) { DrawLabel(g, t, color == Color.Black ? XrefColor : color); g.Link(t.Box, t.Link); }
        }

        public static void DrawLabel(Surface g, LabelText t, Color color) { DrawText(g, t.Text, t.At.X, t.At.Y, t.Size, t.Align, t.VAlign, t.Rot, t.Bold, color); }

        /// <summary>Show the automatic cross-references (View menu).</summary>
        public static bool ShowXrefs = true;
        public static readonly Color XrefColor = Color.FromArgb(15, 108, 189);
        private static Dictionary<SymbolEntity, SymbolLabel> labels;       // set while a page is drawn

        /// <summary>The labels of the page drawn last (the canvas finds the references under the mouse in them).</summary>
        public static Dictionary<SymbolEntity, SymbolLabel> DrawnLabels = new Dictionary<SymbolEntity, SymbolLabel>();

        /// <summary>The labels of a page as they are drawn now (with the references when they are shown).</summary>
        public static Dictionary<SymbolEntity, SymbolLabel> LabelsOf(Project prj, Page page)
        {
            return Labels.For(prj, page, ShowXrefs && page.Generated == "" ? Xref.Build(prj) : null);
        }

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
        public static void DrawPage(Surface g, Project prj, Page page, ICollection<Entity> selected)
        {
            DrawSheet(g, prj, page);
            if (page.LoadError != null)
            {
                DrawText(g, "This page file could not be read:\n" + page.LoadError, 20, 30, 5, HAlign.Left, VAlign.Top, 0, false, Color.Red);
                return;
            }
            DrawEntities(g, prj, page, selected, false);
            DrawPinMarks(g, prj, page);
            DrawOptionFrames(g, prj, page);
        }

        /// <summary>Whether the printed sheet and the PDF file show the connection points (a check mark of the print window).</summary>
        public static bool PinMarks { get { return App.Settings.Bool("printPins", true); } }

        /// <summary>
        /// The connection points on paper, quiet enough not to disturb the drawing: a small grey ring where nothing is connected, a dot
        /// a little thicker than the wire where a wire holds. The screen shows them larger and in blue (CadCanvas).
        /// </summary>
        private static void DrawPinMarks(Surface g, Project prj, Page page)
        {
            if (page.Generated != "" || !PinMarks) return;
            Color own = OptionColor(prj, page.Opt, Color.Black);
            Pen ring = GetPen(Color.FromArgb(120, 125, 135), 0.13f, LineStyle.Solid);
            foreach (PinPoint p in Connections.Of(page, e => prj.Visible(e.Opt) && !(prj.ShowAllOptions && prj.Options.Count > 0 && OnlyWithout(e))))
            {
                if (p.Twin && !p.Held || p.Symbol.Def != null && p.Symbol.Def.OwnCircle(p.Index) != null) continue;
                if (!p.Held)
                {
                    g.FillEllipse(GetBrush(Color.White), p.At.X - 0.55f, p.At.Y - 0.55f, 1.1f, 1.1f);
                    g.DrawEllipse(ring, p.At.X - 0.55f, p.At.Y - 0.55f, 1.1f, 1.1f);
                }
                else if (!Xref.IsReference(p.Symbol))
                {
                    Color c = p.Wires.Count > 0 ? ParseColor(p.Wires[0].Color, OptionColor(prj, p.Wires[0].Opt, own)) : own;
                    g.FillEllipse(GetBrush(c), p.At.X - 0.45f, p.At.Y - 0.45f, 0.9f, 0.9f);
                }
            }
        }

        /// <summary>Draws the entities of the shown option combination. showHidden: the others are drawn pale (option edit mode).</summary>
        public static void DrawEntities(Surface g, Project prj, Page page, ICollection<Entity> selected, bool showHidden)
        {
            Color pageColor = OptionColor(prj, page.Opt, Color.Black);
            labels = LabelsOf(prj, page);
            DrawnLabels = labels;
            try { DrawEntitiesCore(g, prj, page, selected, showHidden, pageColor); }
            finally { labels = null; }
        }

        private static bool OnlyWithout(Entity e) { return (e.Opt ?? "").StartsWith("!") && e.Opt.IndexOfAny(new[] { '&', '|', '+', ',', ' ' }) < 0; }

        private static void DrawEntitiesCore(Surface g, Project prj, Page page, ICollection<Entity> selected, bool showHidden, Color pageColor)
        {
            if (selected != null && selected.Count > 8 && !(selected is HashSet<Entity>)) selected = new HashSet<Entity>(selected);   // quick "is it selected?"
            // all options shown together: what is there only without an option (a bridge in place of a switch) lies pale under the rest
            if (prj.ShowAllOptions && prj.Options.Count > 0)
                foreach (Entity e in page.Entities.Where(OnlyWithout)) DrawEntity(g, e, selected != null && selected.Contains(e), WireWidth, HiddenColor);
            foreach (Entity e in page.Entities)
            {
                bool visible = prj.Visible(e.Opt);
                if (!visible && !showHidden || prj.ShowAllOptions && prj.Options.Count > 0 && OnlyWithout(e)) continue;
                bool sel = selected != null && selected.Contains(e);
                Color c = visible ? OptionColor(prj, e.Opt, pageColor) : HiddenColor;
                DrawEntity(g, e, sel, e is WireEntity ? WireWidth : LineWidth, c);
            }
            // a wire number that stands on other pages too says where, when no arrow does
            WireLinks.Clear();
            if (ShowXrefs && page.Generated == "" && !showHidden) DrawWireLinks(g, prj, page);
            Brush dot = GetBrush(pageColor);
            foreach (PointF j in Junctions(page, prj)) g.FillEllipse(dot, j.X - 0.7f, j.Y - 0.7f, 1.4f, 1.4f);
        }

        /// <summary>The references beside wire numbers on the page drawn last.</summary>
        public static readonly List<LabelText> WireLinks = new List<LabelText>();

        private static void DrawWireLinks(Surface g, Project prj, Page page)
        {
            foreach (var same in page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && !string.IsNullOrEmpty(w.Label) && w.Rail == "" && prj.Visible(w.Opt)).GroupBy(w => w.Label.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                List<Xref.Place> places = new List<Xref.Place>();
                foreach (Page o in prj.Pages)
                {
                    if (o == page || o.LoadError != null || o.Generated != "" || !prj.ShowAllOptions && !prj.PageActive(o)) continue;
                    WireEntity w = o.Entities.OfType<WireEntity>().FirstOrDefault(x => x.Points.Count >= 2 && prj.Visible(x.Opt) && string.Equals((x.Label ?? "").Trim(), same.Key, StringComparison.OrdinalIgnoreCase));
                    if (w != null) places.Add(new Xref.Place { Page = o, Column = Xref.ColumnOf(prj, w.Points[0].X), EntityId = w.Id });
                }
                if (places.Count == 0) continue;
                WireEntity first = same.First();
                List<PointF> pins = first.Points;
                if (page.Entities.OfType<SymbolEntity>().Any(s => Xref.IsReference(s) && prj.Visible(s.Opt) && s.PinPositions().Any(q => same.Any(w => w.Hit(q, 0.06f))))) continue;
                TextEntity at = first.LabelText();
                if (at == null) continue;
                RectangleF b = Labels.TextBox(at);
                float y = b.Top;
                foreach (Xref.Place p in places.Take(3))
                {
                    LabelText t = new LabelText { Text = p.Label, At = new PointF(b.Right + 0.8f, y), Size = 2.5f, Align = HAlign.Left, VAlign = VAlign.Top, Link = p };
                    t.Box = new RectangleF(t.At.X, t.At.Y, TextSize.Width(t.Text, t.Size, false), 2.8f);
                    WireLinks.Add(t);
                    DrawLabel(g, t, XrefColor);
                    g.Link(t.Box, t.Link);
                    y += 3.2f;
                }
            }
        }

        /// <summary>Frames around the parts of each option, in the line style of the option, with the option id as a label.</summary>
        public static void DrawOptionFrames(Surface g, Project prj, Page page)
        {
            foreach (OptionDef opt in prj.Options)
            {
                if (opt.Frame == FrameStyle.None) continue;
                List<RectangleF> rects = new List<RectangleF>();
                RectangleF drawn = RectangleF.Empty;
                bool byHand = false;            // a dashed frame drawn by hand around the option's parts
                foreach (StrokeEntity e in page.Entities.OfType<StrokeEntity>())
                    if (!(e is WireEntity) && e.Style != LineStyle.Solid && prj.Visible(e.Opt) && string.Equals(OptionExpr.Primary(e.Opt), opt.Id, StringComparison.OrdinalIgnoreCase)
                        && e.Bounds().Width + e.Bounds().Height > 25) { drawn = Geo.Union(drawn, e.Bounds(), byHand); byHand = true; }
                foreach (Entity e in page.Entities)
                {
                    if (e is RawEntity || e is TextEntity || !prj.Visible(e.Opt)) continue;      // a text alone shows its option by its colour
                    if (!string.Equals(OptionExpr.Primary(e.Opt), opt.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    RectangleF b = e.Bounds();
                    b.Inflate(3.5f, 3.5f);
                    rects.Add(b);
                }
                // where a frame is drawn by hand, no second one
                if (byHand) rects.RemoveAll(r => RectangleF.Inflate(drawn, 8, 8).IntersectsWith(r));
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
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && (prj == null || prj.Visible(w.Opt) && !(prj.ShowAllOptions && prj.Options.Count > 0 && OnlyWithout(w)))).ToList();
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
                if (w.Rail != "") continue;                          // a supply line may simply end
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

        /// <summary>The inside of the sheet's frame: between the column numbers and the title block, between the row letters.</summary>
        public static RectangleF DrawingArea(Project prj)
        {
            float m = Margin + BandWidth;
            return RectangleF.FromLTRB(m, m, prj.SheetWidth - m, prj.SheetHeight - Margin - TitleBlockH);
        }

        /// <summary>
        /// The empty sheet as lines and texts, the same for the screen, the printer and the DXF file: Kaban's frame (columns 0 - 9,
        /// rows A - F on both sides) and the title block along the whole bottom.
        /// </summary>
        public static List<Entity> SheetParts(Project prj, Page page)
        {
            List<Entity> r = new List<Entity>();
            float w = prj.SheetWidth, h = prj.SheetHeight, m = Margin, b = BandWidth;
            RectangleF area = DrawingArea(prj);
            Action<float, float, float, float, float> line = (ax, ay, bx, by, width) =>
            {
                LineEntity l = new LineEntity { Width = width };
                l.Points.Add(new PointF(ax, ay));
                l.Points.Add(new PointF(bx, by));
                r.Add(l);
            };
            Action<string, float, float, float, HAlign, VAlign, bool> text = (s, x, y, size, a, v, bold) =>
            {
                if (!string.IsNullOrEmpty(s)) r.Add(new TextEntity { Text = s, X = x, Y = y, Size = size, Align = a, VAlign = v, Bold = bold });
            };
            const float thick = 0.5f, thin = 0.2f;
            r.Add(new RectEntity { X = m, Y = m, W = w - 2 * m, H = h - 2 * m, Width = thick });
            line(area.Left, area.Top, area.Right, area.Top, thin);
            line(area.Left, area.Top, area.Left, area.Bottom, thin);
            line(area.Right, area.Top, area.Right, area.Bottom, thin);
            const int cols = 10, rows = 6;
            float cw = (w - 2 * m) / cols, rh = (area.Bottom - m) / rows;
            for (int i = 0; i < cols; i++)
            {
                if (i > 0) line(m + i * cw, m, m + i * cw, m + b, thin);
                text(i.ToString(), m + (i + 0.5f) * cw, m + b / 2, 2.8f, HAlign.Center, VAlign.Middle, false);
            }
            for (int i = 0; i < rows; i++)
                foreach (float x in new[] { m, w - m - b })
                {
                    if (i > 0) line(x, m + i * rh, x + b, m + i * rh, thin);
                    text(((char)('A' + i)).ToString(), x + b / 2, m + (i + 0.5f) * rh, 2.8f, HAlign.Center, VAlign.Middle, false);
                }

            // the title block, its cells in the proportions of Kaban's (made for 400 mm)
            float k = (w - 2 * m) / 400f, y0 = area.Bottom, y1 = h - m, ym = y0 + 8f;
            Func<float, float> at = v => m + v * k;
            line(m, y0, w - m, y0, thick);
            foreach (float x in new[] { 65f, 145f, 235f }) line(at(x), y0, at(x), y1, thick);
            foreach (float x in new[] { 280f, 335f }) line(at(x), y0, at(x), y1, thin);
            line(at(65), ym, at(280), ym, thin);
            line(at(335), ym, w - m, ym, thin);

            // Pages that are not part of the shown option combination are not counted.
            List<Page> active = prj.Pages.Where(p => p == page || prj.ShowAllOptions || prj.PageActive(p)).ToList();
            Func<string, float, float, float, float> fit = (s, size, room, least) => Math.Max(least, Math.Min(size, size * room / Math.Max(0.1f, TextSize.Width(s, size, false))));
            Action<string, string, float, float, float, float, bool> cell = (label, value, x0, x1, top, bottom, below) =>
            {
                float lw = TextSize.Width(label + ":", 2.5f, false) + 1.5f, left = at(x0) + 1.2f, room = at(x1) - left - 1.5f;
                value = value ?? "";
                if (below)
                {
                    text(label + ":", left, top + 1.2f, 2.5f, HAlign.Left, VAlign.Top, false);
                    text(value, (at(x0) + at(x1)) / 2, bottom - 2.6f, fit(value, 3.8f, room, 2f), HAlign.Center, VAlign.Bottom, false);
                    return;
                }
                // the value after its label; a long one takes the line under it (or is written smaller)
                float mid = (top + bottom) / 2;
                bool two = bottom - top > 10 && TextSize.Width(value, 3.2f, false) > room - lw;
                text(label + ":", left, two ? top + 3f : mid, 2.5f, HAlign.Left, VAlign.Middle, false);
                if (two) text(value, left, bottom - 1.6f, fit(value, 3.2f, room, 1.8f), HAlign.Left, VAlign.Bottom, false);
                else text(value, left + lw, mid, fit(value, 3.2f, room - lw, 1.8f), HAlign.Left, VAlign.Middle, false);
            };
            string title = (prj.SheetTitle.Get(App.Lang) != "" ? prj.SheetTitle : page.Title).Get(App.Lang).Replace("\r", "").Replace("\n", " ");
            string number = prj.DrawingNo != "" ? prj.DrawingNo : prj.ProjectNo;
            cell(Lbl("Machine", "Makina Kodu"), prj.Machine != "" ? prj.Machine : prj.Name, 65, 145, y0, ym, false);
            cell(Lbl("Description", "Açıklama"), title != "" ? title : prj.Description, 65, 145, ym, y1, false);
            cell(Lbl("Drawn by", "Çizen"), prj.DrawnBy, 145, 235, y0, ym, false);
            cell(Lbl("Checked by", "Kontrol Eden"), prj.CheckedBy, 145, 235, ym, y1, false);
            cell(Lbl("Project No", "Proje No"), prj.ProjectNo, 235, 280, y0, ym, false);
            cell(Lbl("Revision", "Revizyon No"), prj.Revision, 235, 280, ym, y1, true);
            cell(Lbl("Drawing No", "Çizim No"), number, 280, 335, y0, y1, true);
            cell(Lbl("Page", "Sayfa"), Xref.Short(page.Id) + " / " + (active.Count == 0 ? "" : Xref.Short(active[active.Count - 1].Id)), 335, 400, y0, ym, false);
            cell(Lbl("Date", "Tarih"), prj.Date, 335, 400, ym, y1, true);
            if (LogoFile(prj) == "") text(prj.Customer, (m + at(65)) / 2, (y0 + y1) / 2, fit(prj.Customer, 5, 60 * k, 2), HAlign.Center, VAlign.Middle, true);
            else if (prj.Customer != "") text(Lbl("Customer: ", "Müşteri: ") + prj.Customer, w / 2, h - 4f, 2.8f, HAlign.Center, VAlign.Bottom, false);
            return r;
        }

        /// <summary>The picture in the title block: logo.png in the project's folder, else the library's. Empty: none.</summary>
        public static string LogoFile(Project prj)
        {
            foreach (string folder in new[] { prj.Folder, App.Lib == null ? "" : App.Lib.Folder })
            {
                if (string.IsNullOrEmpty(folder)) continue;
                string f = System.IO.Path.Combine(folder, "logo.png");
                if (System.IO.File.Exists(f)) return f;
            }
            return "";
        }

        private static string logoKey = "";
        private static Bitmap logo;

        private static Bitmap Logo(Project prj)
        {
            string f = LogoFile(prj);
            string key = f == "" ? "" : f + System.IO.File.GetLastWriteTimeUtc(f).Ticks;
            if (key == logoKey) return logo;
            logoKey = key;
            logo = null;
            if (f == "") return null;
            try { using (Image i = Image.FromStream(new System.IO.MemoryStream(System.IO.File.ReadAllBytes(f)))) logo = new Bitmap(i); }
            catch { }
            return logo;
        }

        public static void DrawSheet(Surface g, Project prj, Page page)
        {
            float w = prj.SheetWidth, h = prj.SheetHeight, m = Margin;
            g.FillRectangle(GetBrush(Color.White), 0, 0, w, h);
            Color gray = Color.FromArgb(90, 90, 90);
            g.DrawRectangle(GetPen(Color.FromArgb(170, 170, 170), 0.18f, LineStyle.Solid), 0, 0, w, h);
            foreach (Entity e in SheetParts(prj, page)) DrawEntity(g, e, false, LineWidth, Color.Black);
            Bitmap picture = Logo(prj);
            if (picture != null)
            {
                float room = 65f * (w - 2 * m) / 400f - 16, high = TitleBlockH - 9, lw = Math.Min(room, high * picture.Width / picture.Height), lh = lw * picture.Height / picture.Width;
                g.DrawImage(picture, new RectangleF(m + 8 + (room - lw) / 2, h - m - TitleBlockH / 2 - lh / 2, lw, lh));
            }

            if (!string.IsNullOrEmpty(page.Opt))
            {
                // A page that exists only for an option gets a second frame in the colour / line style of that option.
                OptionDef po = prj.FindOption(OptionExpr.Primary(page.Opt));
                Color pc = po != null ? ParseColor(po.Color, Color.FromArgb(90, 90, 90)) : Color.FromArgb(90, 90, 90);
                Pen pp = GetPen(pc, 0.8f, po != null && po.Frame != FrameStyle.None ? ToLineStyle(po.Frame) : LineStyle.Solid);
                g.DrawRectangle(pp, 7.5f, 7.5f, w - 15, h - 15);
                string label = Lbl("Option page: ", "Opsiyon sayfası: ") + page.Opt + (po != null && !po.Name.IsEmpty ? "  (" + po.Name.Get(App.Lang) + ")" : "");
                DrawText(g, label, m + 2, h - 3f, 2.8f, HAlign.Left, VAlign.Bottom, 0, true, pc);
            }
            if (prj.Options.Count > 0)
            {
                string combo = prj.ShowAllOptions ? Lbl("all options shown", "tüm opsiyonlar gösteriliyor")
                    : prj.ActiveOptions.Count == 0 ? Lbl("none", "yok") : string.Join(" + ", prj.ActiveOptions.OrderBy(x => x));
                DrawText(g, Lbl("Options: ", "Opsiyonlar: ") + combo, w - m - 2, h - 3f, 2.8f, HAlign.Right, VAlign.Bottom, 0, false, gray);
            }
        }
    }
}
