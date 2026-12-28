using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using AutomationCad.Core;

namespace AutomationCad.Drawing
{
    /// <summary>One line of text of a symbol's label, in page coordinates.</summary>
    public class LabelText
    {
        public string Text = "";
        public PointF At;
        public float Size;
        public HAlign Align;
        public VAlign VAlign;
        public float Rot;
        public bool Bold;
        /// <summary>The component's value under the tag.</summary>
        public bool Value;
        public RectangleF Box;
        /// <summary>A reference: the place it leads to. "+3" (more than fit): null, and More is set.</summary>
        public Xref.Place Link;
        public bool More;
        public bool IsReference { get { return Link != null || More; } }
    }

    /// <summary>A symbol's tag, description and references where they are drawn.</summary>
    public class SymbolLabel
    {
        public SymbolEntity Symbol;
        public readonly List<LabelText> Texts = new List<LabelText>();         // the tag and the description
        public readonly List<LabelText> References = new List<LabelText>();    // one under the other
        public List<Xref.Place> Places = new List<Xref.Place>();               // all of them, also those behind "+3"
        /// <summary>Lower left corner of the tag as TagAt keeps it (from the symbol's origin).</summary>
        public PointF Anchor;
        public RectangleF TagBox;
    }

    /// <summary>
    /// Finds a free place beside each symbol for its tag (not in the symbol, not on a wire, not on another text), and under
    /// it the list of the places where the rest of the device is. A tag moved by hand (TagAt) stays where it was put.
    /// </summary>
    public static class Labels
    {
        public const float RefSize = 2.8f, DescSize = 2.2f, ValueSize = 3f;
        public const int MaxRefs = 4;
        private const float Gap = 1f, CellSize = 12f;

        private struct Seg { public PointF A, B; public Entity Owner; public bool Light; }

        private class Map
        {
            private readonly Dictionary<long, List<Seg>> lines = new Dictionary<long, List<Seg>>();
            private readonly Dictionary<long, List<KeyValuePair<RectangleF, Entity>>> boxes = new Dictionary<long, List<KeyValuePair<RectangleF, Entity>>>();

            private static IEnumerable<long> Cells(RectangleF r)
            {
                int x0 = (int)Math.Floor(r.Left / CellSize), x1 = (int)Math.Floor(r.Right / CellSize), y0 = (int)Math.Floor(r.Top / CellSize), y1 = (int)Math.Floor(r.Bottom / CellSize);
                x0 = Math.Max(-2, x0); y0 = Math.Max(-2, y0); x1 = Math.Min(200, x1); y1 = Math.Min(200, y1);
                for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) yield return ((long)x << 20) + y;
            }

            public void Line(PointF a, PointF b, Entity owner)
            {
                // the dashed frame around an option may run through a text more easily than a wire
                StrokeEntity k = owner as StrokeEntity;
                bool light = k != null && !(owner is WireEntity) && k.Style != LineStyle.Solid;
                RectangleF all = RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                foreach (long c in Cells(all))
                {
                    List<Seg> l;
                    if (!lines.TryGetValue(c, out l)) lines[c] = l = new List<Seg>();
                    l.Add(new Seg { A = a, B = b, Owner = owner, Light = light });
                }
            }

            public void Box(RectangleF r, Entity owner)
            {
                foreach (long c in Cells(r))
                {
                    List<KeyValuePair<RectangleF, Entity>> l;
                    if (!boxes.TryGetValue(c, out l)) boxes[c] = l = new List<KeyValuePair<RectangleF, Entity>>();
                    l.Add(new KeyValuePair<RectangleF, Entity>(r, owner));
                }
            }

            /// <summary>How much is in the way of a text there: millimetres of line in it, and of other texts.</summary>
            public float Cost(RectangleF r)
            {
                float cost = 0;
                RectangleF wide = RectangleF.Inflate(r, 0.35f, 0.15f);
                HashSet<RectangleF> seen = null;
                foreach (long c in Cells(wide))
                {
                    RectangleF cell = new RectangleF((c >> 20) * CellSize, (int)(c & 0xFFFFF) * CellSize, CellSize, CellSize);
                    RectangleF part = RectangleF.Intersect(wide, cell);
                    if (part.Width <= 0 || part.Height <= 0) continue;
                    List<Seg> l;
                    if (lines.TryGetValue(c, out l))
                        foreach (Seg s in l)
                        {
                            float len = Inside(s.A, s.B, part);
                            if (len > 0) cost += (1.5f + len) * (s.Light ? 0.25f : 1f);
                        }
                    List<KeyValuePair<RectangleF, Entity>> b;
                    if (boxes.TryGetValue(c, out b))
                        foreach (var x in b)
                        {
                            RectangleF o = RectangleF.Intersect(x.Key, r);
                            if (o.Width <= 0.3f || o.Height <= 0.3f) continue;
                            if (seen == null) seen = new HashSet<RectangleF>();
                            if (seen.Add(x.Key)) cost += 6 + 2 * o.Width * o.Height;
                        }
                }
                return cost;
            }

            // length of a line inside a box (Liang-Barsky)
            private static float Inside(PointF a, PointF b, RectangleF r)
            {
                float t0 = 0, t1 = 1, dx = b.X - a.X, dy = b.Y - a.Y;
                float[] p = { -dx, dx, -dy, dy }, q = { a.X - r.Left, r.Right - a.X, a.Y - r.Top, r.Bottom - a.Y };
                for (int i = 0; i < 4; i++)
                {
                    if (Math.Abs(p[i]) < 1e-6f) { if (q[i] < 0) return 0; continue; }
                    float t = q[i] / p[i];
                    if (p[i] < 0) { if (t > t1) return 0; if (t > t0) t0 = t; }
                    else { if (t < t0) return 0; if (t < t1) t1 = t; }
                }
                return t1 <= t0 ? 0 : (float)Math.Sqrt(dx * dx + dy * dy) * (t1 - t0);
            }
        }

        // ---------------------------------------------------------------- the page's labels, kept until the page changes
        private class Kept { public long Print; public Dictionary<SymbolEntity, SymbolLabel> Labels; }
        private static readonly List<KeyValuePair<Page, Kept>> kept = new List<KeyValuePair<Page, Kept>>();

        /// <summary>Where the labels of a page's shown symbols are drawn. index: the references (null: none).</summary>
        public static Dictionary<SymbolEntity, SymbolLabel> For(Project prj, Page page, Dictionary<string, List<Xref.Place>> index)
        {
            List<Entity> shown = page.Entities.Where(e => prj.Visible(e.Opt)).ToList();
            Dictionary<SymbolEntity, List<Xref.Place>> refs = new Dictionary<SymbolEntity, List<Xref.Place>>();
            if (index != null)
                foreach (SymbolEntity s in shown.OfType<SymbolEntity>())
                {
                    if (s.Def == null || s.HidePlaces || Xref.NameOf(s) == "" && !Xref.IsReference(s)) continue;
                    List<Xref.Place> l = Xref.Shown(index, s, page);
                    if (l.Count == 0) { Xref.Place typed = Xref.TypedPlace(prj, s); if (typed != null) l.Add(typed); }
                    if (l.Count > 0) refs[s] = l;
                }
            long print = Fingerprint(prj, shown, refs);
            int at = kept.FindIndex(k => k.Key == page);
            if (at >= 0 && kept[at].Value.Print == print)
            {
                foreach (var kv in kept[at].Value.Labels) { List<Xref.Place> l; if (refs.TryGetValue(kv.Key, out l)) Refresh(kv.Value, l); }
                return kept[at].Value.Labels;
            }
            if (at >= 0) kept.RemoveAt(at);
            Dictionary<SymbolEntity, SymbolLabel> labels = Place(prj, shown, refs);
            kept.Add(new KeyValuePair<Page, Kept>(page, new Kept { Print = print, Labels = labels }));
            if (kept.Count > 6) kept.RemoveAt(0);
            return labels;
        }

        private static void Refresh(SymbolLabel l, List<Xref.Place> places)
        {
            l.Places = places;
            for (int i = 0; i < l.References.Count && i < places.Count; i++) if (!l.References[i].More) l.References[i].Link = places[i];
        }

        private static long Fingerprint(Project prj, List<Entity> shown, Dictionary<SymbolEntity, List<Xref.Place>> refs)
        {
            long h = 17;
            Action<float> f = v => h = unchecked(h * 1000003 + BitConverter.ToInt32(BitConverter.GetBytes(v), 0));
            Action<string> t = v => { foreach (char c in v ?? "") h = unchecked(h * 1000003 + c); h = unchecked(h * 31 + 7); };
            t(App.Lang); f(prj.SheetWidth); f(prj.SheetHeight); f(App.Lib == null ? 0 : App.Lib.GetHashCode());
            foreach (Entity e in shown)
            {
                SymbolEntity s = e as SymbolEntity;
                if (s != null)
                {
                    f(s.X); f(s.Y); f(s.Rot); f(s.Mirror ? 1 : 2); t(s.Symbol); t(s.Tag); t(s.Description); t(s.Terminals); t(string.Join(" ", s.Colors)); f(s.Def == null ? 0 : s.Def.GetHashCode());
                    if (s.TagAt != null) { f(s.TagAt.Value.X); f(s.TagAt.Value.Y); }
                    List<Xref.Place> l;
                    if (refs.TryGetValue(s, out l)) foreach (Xref.Place p in l) t(p.Label);
                }
                PolyEntity w = e as PolyEntity;
                if (w != null) { foreach (PointF p in w.Points) { f(p.X); f(p.Y); } if (w is WireEntity) 
                {
                    WireEntity x = (WireEntity)w;
                    t(x.Label + x.Cable + (x.LevelNumber ? "-" : ""));
                    if (x.LabelAt != null) { f(x.LabelAt.X); f(x.LabelAt.Y); f(x.LabelAt.Size); }
                }  }
                else if (s == null) { RectangleF b = e.Bounds(); f(b.X); f(b.Y); f(b.Width); f(b.Height); }
                foreach (TextEntity x in e.OwnTexts) { t(x.DisplayText); f(x.X); f(x.Y); f(x.Size); }
            }
            return h;
        }

        // ---------------------------------------------------------------- placing
        /// <summary>The height the letters themselves take (without the air over the first line).</summary>
        private static float HeightOf(string text, float size) { return (text.Split('\n').Length * 1.15f - 0.2f) * size; }

        public static RectangleF TextBox(TextEntity t)
        {
            float w = TextSize.Width(t.DisplayText, t.Size, t.Bold), h = HeightOf(t.DisplayText, t.Size);
            return Turned(t.X, t.Y, w, h, t.Align, t.VAlign, t.Rot);
        }

        private static RectangleF Turned(float x, float y, float w, float h, HAlign a, VAlign v, float rot)
        {
            float x0 = a == HAlign.Left ? 0 : a == HAlign.Center ? -w / 2 : -w, y0 = v == VAlign.Top ? 0 : v == VAlign.Middle ? -h / 2 : -h;
            if (rot % 360 == 0) return new RectangleF(x + x0, y + y0, w, h);
            RectangleF b = Geo.BoundsOf(new[] { Geo.Rotate(x0, y0, -rot), Geo.Rotate(x0 + w, y0, -rot), Geo.Rotate(x0, y0 + h, -rot), Geo.Rotate(x0 + w, y0 + h, -rot) });
            b.Offset(x, y);
            return b;
        }

        private static void Lines(Map map, Entity e, Entity owner, Func<PointF, PointF> to)
        {
            PolyEntity p = e as PolyEntity;
            if (p != null)
            {
                for (int i = 0; i + 1 < p.Points.Count; i++) map.Line(to(p.Points[i]), to(p.Points[i + 1]), owner);
                if (p.IsClosed && p.Points.Count > 2) map.Line(to(p.Points[p.Points.Count - 1]), to(p.Points[0]), owner);
                return;
            }
            RectEntity r = e as RectEntity;
            if (r != null)
            {
                PointF a = to(new PointF(r.X, r.Y)), b = to(new PointF(r.X + r.W, r.Y)), c = to(new PointF(r.X + r.W, r.Y + r.H)), d = to(new PointF(r.X, r.Y + r.H));
                map.Line(a, b, owner); map.Line(b, c, owner); map.Line(c, d, owner); map.Line(d, a, owner);
                return;
            }
            CircleEntity k = e as CircleEntity;
            ArcEntity arc = e as ArcEntity;
            if (k == null && arc == null) return;
            float cx = k != null ? k.X : arc.X, cy = k != null ? k.Y : arc.Y, rad = k != null ? k.R : arc.R, start = k != null ? 0 : arc.Start, sweep = k != null ? 360 : arc.Sweep;
            int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / 45));
            PointF last = PointF.Empty;
            for (int i = 0; i <= n; i++)
            {
                double w = (start + sweep * i / n) * Math.PI / 180;
                PointF q = to(new PointF(cx + rad * (float)Math.Cos(w), cy + rad * (float)Math.Sin(w)));
                if (i > 0) map.Line(last, q, owner);
                last = q;
            }
        }

        private static Dictionary<SymbolEntity, SymbolLabel> Place(Project prj, List<Entity> shown, Dictionary<SymbolEntity, List<Xref.Place>> refs)
        {
            Map map = new Map();
            foreach (Entity e in shown)
            {
                SymbolEntity s = e as SymbolEntity;
                if (s != null)
                {
                    SymbolDef def = s.Def;
                    if (def == null) continue;
                    foreach (Entity g in def.Graphics) if (!(g is TextEntity)) Lines(map, g, s, p => s.ToPage(p.X, p.Y));
                    foreach (TextEntity t in s.PageTexts()) if (t.DisplayText != "") map.Box(TextBox(t), s);
                    foreach (LabelText t in PinNames(s)) map.Box(t.Box, s);
                    foreach (LabelText t in CoreColors(s)) map.Box(t.Box, s);
                    continue;
                }
                ParamTableEntity table = e as ParamTableEntity;
                if (table != null) { map.Box(table.Bounds(), e); continue; }
                TextEntity text = e as TextEntity;
                if (text != null) { if (text.DisplayText != "") map.Box(TextBox(text), e); continue; }
                Lines(map, e, e, p => p);
                WireEntity w = e as WireEntity;
                if (w != null) foreach (TextEntity t in new[] { WireText.Number(w), WireText.Note(w) }) if (t != null) map.Box(TextBox(t), e);
            }

            Dictionary<SymbolEntity, SymbolLabel> labels = new Dictionary<SymbolEntity, SymbolLabel>();
            List<SymbolEntity> symbols = shown.OfType<SymbolEntity>().Where(s => s.Def != null && (!string.IsNullOrEmpty(s.Tag) || !string.IsNullOrEmpty(s.Description) || s.HasValue && s.Value != "" || refs.ContainsKey(s))).ToList();
            RectangleF sheet = Renderer.DrawingArea(prj);
            // those put by hand first, then the terminals and arrows (they have few places), then the rest
            foreach (SymbolEntity s in symbols.OrderBy(s => s.TagAt != null ? 0 : IsTerminal(s) || Xref.IsReference(s) ? 1 : 2))
            {
                SymbolLabel l = PlaceTag(map, sheet, s, Xref.IsReference(s) ? WireAt(shown, s) : PointF.Empty);
                foreach (LabelText t in l.Texts) map.Box(t.Box, s);
                labels[s] = l;
            }
            foreach (SymbolEntity s in symbols)
            {
                List<Xref.Place> places;
                if (!refs.TryGetValue(s, out places)) continue;
                PlaceReferences(map, sheet, labels[s], places);
                foreach (LabelText t in labels[s].References) map.Box(t.Box, s);
            }
            return labels;
        }

        /// <summary>A terminal of a strip: its tag is strip:number.</summary>
        public static bool IsTerminal(SymbolEntity s)
        {
            SymbolDef d = s.Def;
            if (d == null || (s.Tag ?? "").IndexOf(':') <= 0) return false;
            if (s.Symbol.StartsWith("terminal", StringComparison.OrdinalIgnoreCase)) return true;
            return d.LocalBounds.Width < 40 && d.Graphics.OfType<CircleEntity>().Count(c => c.R <= 1.5f) == 1 && !d.Graphics.Any(g => g is RectEntity || g is TextEntity || g is ArcEntity);
        }

        private static LabelText Text(string text, float x, float y, float size, bool bold, HAlign a, VAlign v, float rot = 0)
        {
            float w = TextSize.Width(text, size, bold), h = HeightOf(text, size);
            return new LabelText { Text = text, At = new PointF(x, y), Size = size, Bold = bold, Align = a, VAlign = v, Rot = rot, Box = Turned(x, y, w, h, a, v, rot) };
        }

        private static RectangleF BodyOf(SymbolEntity s)
        {
            RectangleF b = s.Def.LocalBounds;
            // a line that only leads to a pin is no part of the body: what is beside the body counts
            List<RectangleF> parts = new List<RectangleF>();
            foreach (Entity g in s.Def.Graphics)
            {
                if (g is TextEntity || g is RawEntity) continue;
                PolyEntity p = g as PolyEntity;
                if (p != null && p.Points.Count == 2 && s.Def.Pins.Any(q => Math.Abs(p.Points[0].X - q.X) < 0.3f && Math.Abs(p.Points[1].X - q.X) < 0.3f
                                                                        || Math.Abs(p.Points[0].Y - q.Y) < 0.3f && Math.Abs(p.Points[1].Y - q.Y) < 0.3f)) continue;
                parts.Add(g.Bounds());
            }
            if (parts.Count > 0) b = parts.Skip(1).Aggregate(parts[0], (x, y) => Geo.Union(x, y, true));
            return Geo.BoundsOf(new[] { s.ToPage(b.Left, b.Top), s.ToPage(b.Right, b.Bottom) });
        }

        private static float Outside(RectangleF r, RectangleF sheet)
        {
            float o = Math.Max(0, sheet.Left - r.Left) + Math.Max(0, r.Right - sheet.Right) + Math.Max(0, sheet.Top - r.Top) + Math.Max(0, r.Bottom - sheet.Bottom);
            return o > 0 ? 20 + 4 * o : 0;
        }

        /// <summary>To which side the wire at an arrow's pin goes, as a step of 1 (none: 0, 0).</summary>
        private static PointF WireAt(List<Entity> shown, SymbolEntity s)
        {
            if (s.Def.Pins.Count == 0) return PointF.Empty;
            PointF p = s.ToPage(s.Def.Pins[0].X, s.Def.Pins[0].Y);
            foreach (WireEntity w in shown.OfType<WireEntity>())
            {
                int n = w.Points.Count;
                if (n < 2) continue;
                foreach (int i in new[] { 0, n - 1 })
                {
                    PointF a = w.Points[i], b = w.Points[i == 0 ? 1 : n - 2];
                    if (Geo.Dist(a, p) > 0.05f || Geo.Dist(a, b) < 0.05f) continue;
                    return Math.Abs(b.X - a.X) > Math.Abs(b.Y - a.Y) ? new PointF(Math.Sign(b.X - a.X), 0) : new PointF(0, Math.Sign(b.Y - a.Y));
                }
            }
            return PointF.Empty;
        }

        private static SymbolLabel PlaceTag(Map map, RectangleF sheet, SymbolEntity s, PointF wire)
        {
            SymbolDef def = s.Def;
            SymbolLabel l = new SymbolLabel { Symbol = s };
            bool upright = s.Rot == 90 || s.Rot == 270, flip = !upright && (s.Mirror ^ (s.Rot == 180));
            if (IsTerminal(s) && s.TagAt == null)
            {
                // as on Kaban's sheets: the strip at the left of the circle, the number at its right
                int c = s.Tag.LastIndexOf(':');
                string strip = s.Tag.Substring(0, c), number = s.Tag.Substring(c + 1);
                RectangleF o = Circle(s);
                float my = o.Top + o.Height / 2, mx = o.Left + o.Width / 2;
                l.Texts.Add(Best(map, sheet, new[] {
                    Text(strip, o.Left - 1.2f, my, 2.8f, false, HAlign.Right, VAlign.Middle), Text(strip, o.Left - 1.2f, my - 2.2f, 2.8f, false, HAlign.Right, VAlign.Middle),
                    Text(strip, mx, o.Top - 0.8f, 2.8f, false, HAlign.Center, VAlign.Bottom) }));
                map.Box(l.Texts[0].Box, s);
                l.Texts.Add(Best(map, sheet, new[] {
                    Text(number, o.Right + 1.2f, my, 2.8f, true, HAlign.Left, VAlign.Middle), Text(number, o.Right + 1.2f, my - 1.9f, 2.8f, true, HAlign.Left, VAlign.Middle),
                    Text(number, o.Right + 1.2f, my + 2.1f, 2.8f, true, HAlign.Left, VAlign.Middle), Text(number, o.Right + 0.4f, my - 1f, 2.8f, true, HAlign.Left, VAlign.Bottom, 90),
                    Text(number, mx, o.Bottom + 0.8f, 2.8f, true, HAlign.Center, VAlign.Top), Text(number, mx, o.Top - 0.8f, 2.8f, true, HAlign.Center, VAlign.Bottom) }));
                if (!string.IsNullOrEmpty(s.Description)) l.Texts.Add(Text(s.Description, o.Right + 1.2f, my + 1.8f, DescSize, false, HAlign.Left, VAlign.Top));
                l.TagBox = Geo.Union(l.Texts[0].Box, l.Texts[1].Box, true);
                l.Anchor = new PointF(l.TagBox.Left - s.X, l.TagBox.Bottom - s.Y);
                return l;
            }

            float size = def.TagSize, tagW = TextSize.Width(s.Tag, size, def.TagBold), tagH = string.IsNullOrEmpty(s.Tag) ? 0 : size * 1.15f;
            int descLines = string.IsNullOrEmpty(s.Description) || Xref.IsTypedPlace(s) ? 0 : s.Description.Split('\n').Length;
            float descW = descLines == 0 ? 0 : TextSize.Width(s.Description, DescSize, false), descH = descLines == 0 ? 0 : 0.4f + descLines * DescSize * 1.15f;
            string value = s.HasValue ? s.Value : "";
            float valueH = value == "" ? 0 : 0.5f + value.Split('\n').Length * ValueSize * 1.15f;
            float w = Math.Max(Math.Max(tagW, value == "" ? 0 : TextSize.Width(value, ValueSize, false)), descW), h = tagH + valueH + descH;
            RectangleF at;
            HAlign align = HAlign.Left;
            if (s.TagAt != null) at = new RectangleF(s.X + s.TagAt.Value.X, s.Y + s.TagAt.Value.Y - tagH, w, h);
            else
            {
                PointF p = s.ToPage(def.TagX, def.TagY);
                RectangleF b = BodyOf(s);
                float mx = b.Left + b.Width / 2, my = b.Top + b.Height / 2;
                List<KeyValuePair<RectangleF, HAlign>> places = new List<KeyValuePair<RectangleF, HAlign>>();
                Action<float, float, HAlign> add = (x, y, a) => places.Add(new KeyValuePair<RectangleF, HAlign>(new RectangleF(a == HAlign.Left ? x : a == HAlign.Center ? x - w / 2 : x - w, y, w, h), a));
                HAlign own = upright ? HAlign.Left : !flip ? def.TagAlign : def.TagAlign == HAlign.Left ? HAlign.Right : def.TagAlign == HAlign.Right ? HAlign.Left : HAlign.Center;
                // an arrow's name stands on its wire, wherever that goes
                if (wire.X > 0) { p = s.ToPage(def.Pins[0].X, def.Pins[0].Y); p = new PointF(p.X + 1.1f, p.Y - 0.2f); own = HAlign.Left; }
                else if (wire.X < 0) { p = s.ToPage(def.Pins[0].X, def.Pins[0].Y); p = new PointF(p.X - 4.05f, p.Y - 0.2f); own = HAlign.Right; }
                else if (wire.Y != 0) { p = s.ToPage(def.Pins[0].X, def.Pins[0].Y); p = new PointF(p.X + 0.8f, p.Y + (wire.Y > 0 ? 7.25f : -4.05f)); own = HAlign.Left; }
                add(p.X, p.Y - tagH, own);                       // where the symbol wants it
                add(b.Left - Gap, my - h / 2, HAlign.Right);
                add(b.Right + Gap, my - h / 2, HAlign.Left);
                foreach (float dy in new[] { 0f, 2.5f })
                {
                    add(b.Right + Gap, b.Top - dy, HAlign.Left);
                    add(b.Left - Gap, b.Top - dy, HAlign.Right);
                    add(b.Right + Gap, b.Bottom - h + dy, HAlign.Left);
                    add(b.Left - Gap, b.Bottom - h + dy, HAlign.Right);
                }
                add(b.Left, b.Top - Gap - h, HAlign.Left);
                add(b.Right, b.Top - Gap - h, HAlign.Right);
                add(mx + Gap, b.Top - Gap - h, HAlign.Left);
                add(mx - Gap, b.Top - Gap - h, HAlign.Right);
                add(mx + Gap, b.Bottom + Gap, HAlign.Left);
                add(mx - Gap, b.Bottom + Gap, HAlign.Right);
                add(b.Left, b.Bottom + Gap, HAlign.Left);
                add(b.Left - Gap, b.Top - h - 1, HAlign.Right);
                add(b.Right + Gap, b.Top - h - 1, HAlign.Left);
                add(b.Left - Gap, b.Bottom + 1, HAlign.Right);
                add(b.Right + Gap, b.Bottom + 1, HAlign.Left);
                // a big card holds its own tag; for the others the inside of the body is the last choice, even where no line is
                bool big = b.Width > 25 && b.Height > 15;
                RectangleF body = RectangleF.Inflate(b, -0.2f, -0.2f);
                float best = float.MaxValue;
                at = places[0].Key;
                for (int i = 0; i < places.Count; i++)
                {
                    RectangleF r = places[i].Key;
                    float cost = map.Cost(r) + Outside(r, sheet) + (i == 0 ? 0 : 2 + i * 0.12f);
                    if (!big && r.IntersectsWith(body)) cost += 5;
                    if (i == 0 && b.Width > 60 && body.Contains(r)) cost = 0;                                            // a card's own place for it
                    float away = Math.Max(Math.Max(b.Left - r.Right, r.Left - b.Right), Math.Max(b.Top - r.Bottom, r.Top - b.Bottom));
                    if (away > 4) cost += (away - 4) * 1.5f;                                    // too far to see what it belongs to
                    if (cost < best - 0.001f) { best = cost; at = r; align = places[i].Value; }
                }
            }
            float ax = align == HAlign.Left ? at.Left : align == HAlign.Center ? at.Left + w / 2 : at.Right;
            if (tagH > 0) l.Texts.Add(Text(s.Tag, ax, at.Top + tagH, size, def.TagBold, align, VAlign.Bottom));
            if (valueH > 0)
            {
                LabelText x = Text(value, ax, at.Top + tagH + 0.5f, ValueSize, false, align, VAlign.Top);
                x.Value = true;
                l.Texts.Add(x);
            }
            if (descLines > 0) l.Texts.Add(Text(s.Description, ax, at.Top + tagH + valueH + 0.4f, DescSize, false, align, VAlign.Top));
            l.TagBox = l.Texts.Count > 0 ? l.Texts[0].Box : new RectangleF(at.Left, at.Top, 0, 0);
            l.Anchor = new PointF(l.TagBox.Left - s.X, l.TagBox.Bottom - s.Y);
            return l;
        }

        private static RectangleF Circle(SymbolEntity s)
        {
            CircleEntity k = s.Def.Graphics.OfType<CircleEntity>().FirstOrDefault();
            if (k == null) return BodyOf(s);
            PointF m = s.ToPage(k.X, k.Y);
            return new RectangleF(m.X - k.R, m.Y - k.R, 2 * k.R, 2 * k.R);
        }

        private static LabelText Best(Map map, RectangleF sheet, LabelText[] choices)
        {
            LabelText best = choices[0];
            float least = float.MaxValue;
            for (int i = 0; i < choices.Length; i++)
            {
                float cost = map.Cost(choices[i].Box) + Outside(choices[i].Box, sheet) + i * 0.3f;
                if (cost < least) { least = cost; best = choices[i]; }
            }
            return best;
        }

        private static void PlaceReferences(Map map, RectangleF sheet, SymbolLabel l, List<Xref.Place> places)
        {
            l.Places = places;
            SymbolEntity s = l.Symbol;
            float row = RefSize * 1.2f;
            if (Xref.IsReference(s) && s.Def.Pins.Count > 0)
            {
                // an arrow: the page it continues on stands at the arrow's far end from the wire, as on Kaban's sheets
                RectangleF b = Geo.BoundsOf(new[] { s.ToPage(s.Def.LocalBounds.Left, s.Def.LocalBounds.Top), s.ToPage(s.Def.LocalBounds.Right, s.Def.LocalBounds.Bottom) });
                string t = places[0].Label;
                float mx = b.Left + b.Width / 2, my = b.Top + b.Height / 2;
                LabelText left = Text(t, b.Left - 0.8f, my, RefSize, false, HAlign.Right, VAlign.Middle), right = Text(t, b.Right + 0.8f, my, RefSize, false, HAlign.Left, VAlign.Middle),
                    up = Text(t, mx, b.Top - 0.6f, RefSize, false, HAlign.Center, VAlign.Bottom), down = Text(t, mx, b.Bottom + 0.6f, RefSize, false, HAlign.Center, VAlign.Top);
                LabelText r = Best(map, sheet, Math.Abs(my - s.Y) > Math.Abs(mx - s.X) ? new[] { down, up, right, left } : s.X > (sheet.Left + sheet.Right) / 2 ? new[] { right, left, down, up } : new[] { left, right, down, up });
                r.Link = places[0];
                l.References.Add(r);
                return;
            }
            // one under the other: up to four, the fourth line says how many more there are
            List<LabelText> rows = new List<LabelText>();
            int n = places.Count <= MaxRefs ? places.Count : MaxRefs - 1;
            for (int i = 0; i < n; i++) rows.Add(new LabelText { Text = places[i].Label, Link = places[i] });
            if (places.Count > n) rows.Add(new LabelText { Text = "+" + (places.Count - n), More = true });
            float w = rows.Max(x => TextSize.Width(x.Text, RefSize, false)), h = rows.Count * row;
            RectangleF all = l.Texts.Skip(1).Aggregate(l.Texts[0].Box, (x, y) => Geo.Union(x, y.Box, true)), body = BodyOf(s);
            HAlign side = l.Texts[0].Align;
            float edge = side == HAlign.Right ? all.Right - w : all.Left;
            List<PointF> at = s.Def.Card != "" ? new List<PointF> { new PointF(all.Left + all.Width / 2 - w / 2, all.Top - h - 1.4f) } : new List<PointF>
            {
                new PointF(edge, all.Bottom + 0.4f),                             // under the tag
                new PointF(edge, all.Top - h - 0.2f),                            // over it
                new PointF(all.Right + 1.2f, all.Top), new PointF(all.Left - w - 1.2f, all.Top),
                new PointF(all.Right + 1.2f, all.Bottom - h), new PointF(all.Left - w - 1.2f, all.Bottom - h),
                new PointF(body.Right + Gap, body.Top + body.Height / 2 - h / 2), new PointF(body.Left - Gap - w, body.Top + body.Height / 2 - h / 2),
                new PointF(body.Right + Gap, body.Top), new PointF(body.Left - Gap - w, body.Top),
                new PointF(body.Right + Gap, body.Bottom), new PointF(body.Left - Gap - w, body.Bottom),
                new PointF(body.Right + Gap, body.Top - h), new PointF(body.Left - Gap - w, body.Top - h)
            };
            PointF best = at[0];
            float least = float.MaxValue;
            for (int i = 0; i < at.Count; i++)
            {
                RectangleF r = new RectangleF(at[i].X, at[i].Y, w, h);
                float cost = map.Cost(r) + Outside(r, sheet) + i * 0.4f + (r.IntersectsWith(RectangleF.Inflate(body, -0.2f, -0.2f)) ? 5 : 0);
                if (cost < least - 0.001f) { least = cost; best = at[i]; }
            }
            bool right2 = best.X + w <= body.Left + 0.5f;                        // at the left of the symbol: against it
            for (int i = 0; i < rows.Count; i++)
            {
                LabelText t = Text(rows[i].Text, right2 ? best.X + w : best.X, best.Y + i * row, RefSize, false, right2 ? HAlign.Right : HAlign.Left, VAlign.Top);
                t.Link = rows[i].Link;
                t.More = rows[i].More;
                l.References.Add(t);
            }
        }

        // ---------------------------------------------------------------- other texts of the drawing
        /// <summary>The pin names of a symbol, where they are drawn.</summary>
        public static List<LabelText> PinNames(SymbolEntity s)
        {
            List<LabelText> r = new List<LabelText>();
            SymbolDef def = s.Def;
            if (def == null || !def.ShowPinNames && string.IsNullOrEmpty(s.Terminals)) return r;
            bool sideways = s.Rot == 90 || s.Rot == 270, flip = s.Mirror ^ (s.Rot == 180);
            for (int i = 0; i < def.Pins.Count; i++)
            {
                PinDef pin = def.Pins[i];
                string name = s.PinName(i);
                if (string.IsNullOrEmpty(name)) continue;
                float lx = pin.HasLabelPos ? pin.LabelX : pin.X - 1;
                float ly = pin.HasLabelPos ? pin.LabelY : (pin.Y <= 0 ? pin.Y + 3.5f : pin.Y - 1);
                PointF p = s.ToPage(lx, ly);
                HAlign a = pin.HasLabelPos ? HAlign.Left : HAlign.Right;
                if (flip) a = a == HAlign.Left ? HAlign.Right : HAlign.Left;
                r.Add(Text(name, p.X, p.Y, 2f, false, sideways ? HAlign.Center : a, VAlign.Bottom));
            }
            return r;
        }

        /// <summary>The way a wire leaves a connection point of a symbol: to the nearest side of its drawing (in the symbol's own directions).</summary>
        public static PointF Outward(SymbolDef d, PinDef p, out float toEdge)
        {
            RectangleF b = d.LocalBounds;
            float l = p.X - b.Left, r = b.Right - p.X, u = p.Y - b.Top, w = b.Bottom - p.Y;
            toEdge = Math.Max(0, Math.Min(Math.Min(l, r), Math.Min(u, w)));
            return toEdge == u || u <= 0 ? new PointF(0, -1) : toEdge == w || w <= 0 ? new PointF(0, 1) : toEdge == l || l <= 0 ? new PointF(-1, 0) : new PointF(1, 0);
        }

        /// <summary>The colour words of the cores, each along its wire where it comes out of the symbol.</summary>
        public static List<LabelText> CoreColors(SymbolEntity s)
        {
            List<LabelText> r = new List<LabelText>();
            SymbolDef def = s.Def;
            if (def == null || s.Colors.Count == 0) return r;
            for (int i = 0; i < def.Pins.Count && i < s.Colors.Count; i++)
            {
                string word = WireColor.Text(s.Colors[i], App.Lang);
                if (word == "") continue;
                float edge;
                PinDef pin = def.Pins[i];
                PointF way = Outward(def, pin, out edge);
                edge += 0.5f;
                PointF p = s.ToPage(pin.X, pin.Y), q = s.ToPage(pin.X + way.X * edge, pin.Y + way.Y * edge);
                if (Math.Abs(q.X - p.X) < 0.01f) r.Add(Text(word, q.X + 0.7f, q.Y, 2.1f, false, q.Y < p.Y ? HAlign.Left : HAlign.Right, VAlign.Top, 90));
                else r.Add(Text(word, q.X, q.Y - 0.7f, 2.1f, false, q.X > p.X ? HAlign.Left : HAlign.Right, VAlign.Bottom));
            }
            return r;
        }

    }
}
