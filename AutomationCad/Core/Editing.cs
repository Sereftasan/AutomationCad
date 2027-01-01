using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// "Rubber band": when a symbol (or wire) moves, the wires that end on it are stretched so they stay connected.
    /// Wires keep horizontal / vertical segments; corner points are added where needed.
    /// </summary>
    public static class WireStretch
    {
        private const float Eps = 0.01f;

        private static bool Same(PointF a, PointF b) { return Math.Abs(a.X - b.X) < Eps && Math.Abs(a.Y - b.Y) < Eps; }
        private static float Grid(float v) { return (float)(Math.Round(v / 2.5) * 2.5); }

        /// <summary>Removes double points and corner points that lie on a straight run.</summary>
        public static List<PointF> Normalize(IList<PointF> input)
        {
            List<PointF> pts = new List<PointF>();
            foreach (PointF p in input)
                if (pts.Count == 0 || !Same(pts[pts.Count - 1], p)) pts.Add(p);
            for (int i = pts.Count - 2; i >= 1; i--)
            {
                PointF a = pts[i - 1], b = pts[i], c = pts[i + 1];
                bool vertical = Math.Abs(a.X - b.X) < Eps && Math.Abs(b.X - c.X) < Eps;
                bool horizontal = Math.Abs(a.Y - b.Y) < Eps && Math.Abs(b.Y - c.Y) < Eps;
                if (vertical || horizontal) pts.RemoveAt(i);
            }
            if (pts.Count == 1) pts.Add(pts[0]);
            if (pts.Count == 0 && input.Count > 0) { pts.Add(input[0]); pts.Add(input[0]); }
            return pts;
        }

        /// <summary>New point list of a wire whose first and/or last point moves (null = stays).</summary>
        public static List<PointF> Stretch(IList<PointF> original, PointF? newStart, PointF? newEnd)
        {
            List<PointF> pts = Normalize(original);
            if (newStart.HasValue && newEnd.HasValue)
            {
                float dx0 = newStart.Value.X - pts[0].X, dy0 = newStart.Value.Y - pts[0].Y;
                float dx1 = newEnd.Value.X - pts[pts.Count - 1].X, dy1 = newEnd.Value.Y - pts[pts.Count - 1].Y;
                if (Math.Abs(dx0 - dx1) < Eps && Math.Abs(dy0 - dy1) < Eps)      // both ends move the same way: move the whole wire
                    return pts.Select(p => new PointF(p.X + dx0, p.Y + dy0)).ToList();
            }
            if (newStart.HasValue) pts = MoveFirst(pts, newStart.Value);
            if (newEnd.HasValue)
            {
                pts.Reverse();
                pts = MoveFirst(Normalize(pts), newEnd.Value);
                pts.Reverse();
            }
            return Normalize(pts);
        }

        /// <summary>A wire that is not moved itself, but one or both of whose ends sit on moved parts.</summary>
        public class Attachment
        {
            public WireEntity Wire;
            public List<PointF> Orig;
            public bool Start, End;
        }

        /// <summary>Wires outside the selection that end on a pin of a selected symbol or on a selected wire.</summary>
        public static List<Attachment> FindAttached(Page page, ICollection<Entity> selection, Func<Entity, bool> visible)
        {
            List<Attachment> list = new List<Attachment>();
            if (page == null || selection.Count == 0) return list;
            List<PointF> pins = selection.OfType<SymbolEntity>().SelectMany(s => s.PinPositions()).ToList();
            List<WireEntity> selWires = selection.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            Func<PointF, bool> touches = p => pins.Any(q => Geo.Dist(q, p) < 0.05f) || selWires.Any(w => w.Hit(p, 0.05f));
            foreach (WireEntity w in page.Entities.OfType<WireEntity>())
            {
                if (selection.Contains(w) || w.Points.Count < 2 || !visible(w)) continue;
                bool start = touches(w.Points[0]), end = touches(w.Points[w.Points.Count - 1]);
                if (start || end) list.Add(new Attachment { Wire = w, Orig = new List<PointF>(w.Points), Start = start, End = end });
            }
            // a wire that goes along whole takes the ends with it that lie on it
            for (bool more = selection.Any(e => e is SymbolEntity); more; )
            {
                more = false;
                List<Attachment> whole = list.Where(r => r.Start && r.End).ToList();
                foreach (WireEntity w in page.Entities.OfType<WireEntity>())
                {
                    if (selection.Contains(w) || w.Points.Count < 2 || !visible(w)) continue;
                    Attachment r = list.FirstOrDefault(x => x.Wire == w);
                    if (r != null && r.Start && r.End) continue;
                    bool start = r != null && r.Start || whole.Any(x => x.Wire.Hit(w.Points[0], 0.05f)), end = r != null && r.End || whole.Any(x => x.Wire.Hit(w.Points[w.Points.Count - 1], 0.05f));
                    if (!start && !end || r != null && r.Start == start && r.End == end) continue;
                    if (r == null) list.Add(r = new Attachment { Wire = w, Orig = new List<PointF>(w.Points) });
                    r.Start = start;
                    r.End = end;
                    more = true;
                }
            }
            return list;
        }

        /// <summary>
        /// Stretches the attached wires: f gives the new position of a point that moved with the selection.
        /// others: the other wires of the page; stretched wires are kept apart from them and from each other.
        /// </summary>
        public static void Apply(List<Attachment> list, Func<PointF, PointF> f, IEnumerable<WireEntity> others = null)
        {
            foreach (Attachment r in list)
            {
                PointF a = r.Orig[0], b = r.Orig[r.Orig.Count - 1];
                List<PointF> pts = Stretch(r.Orig, r.Start ? f(a) : (PointF?)null, r.End ? f(b) : (PointF?)null);
                r.Wire.Points.Clear();
                r.Wire.Points.AddRange(pts);
            }
            if (list.Count > 0)
            {
                HashSet<WireEntity> moved = new HashSet<WireEntity>(list.Select(x => x.Wire));
                Separate(moved.ToList(), others == null ? new List<WireEntity>() : others.Where(w => !moved.Contains(w) && w.Points.Count >= 2).ToList());
            }
        }

        // ------------------------------------------------------------ keeping wires apart
        private struct Seg
        {
            public WireEntity W;
            public int I;          // segment from point I to I+1
            public bool H;         // horizontal
            public float C;        // y of a horizontal / x of a vertical segment
            public float A, B;     // range along the segment (A < B)
        }

        private static List<Seg> Segs(WireEntity w)
        {
            List<Seg> list = new List<Seg>();
            for (int i = 0; i + 1 < w.Points.Count; i++)
            {
                PointF p = w.Points[i], q = w.Points[i + 1];
                if (Math.Abs(p.Y - q.Y) < Eps && Math.Abs(p.X - q.X) >= Eps)
                    list.Add(new Seg { W = w, I = i, H = true, C = p.Y, A = Math.Min(p.X, q.X), B = Math.Max(p.X, q.X) });
                else if (Math.Abs(p.X - q.X) < Eps && Math.Abs(p.Y - q.Y) >= Eps)
                    list.Add(new Seg { W = w, I = i, H = false, C = p.X, A = Math.Min(p.Y, q.Y), B = Math.Max(p.Y, q.Y) });
            }
            return list;
        }

        private static bool Overlap(Seg s, Seg t)
        {
            return s.H == t.H && Math.Abs(s.C - t.C) < Eps && Math.Min(s.B, t.B) - Math.Max(s.A, t.A) > Eps;
        }

        private static bool Crosses(Seg s, Seg t)
        {
            if (s.H == t.H) return false;
            Seg h = s.H ? s : t, v = s.H ? t : s;
            return v.C > h.A + Eps && v.C < h.B - Eps && h.C > v.A + Eps && h.C < v.B - Eps;
        }

        /// <summary>Overlaps count heavily, crossings lightly.</summary>
        private static int Score(List<WireEntity> moved, List<WireEntity> others)
        {
            List<Seg> mine = moved.SelectMany(Segs).ToList();
            List<Seg> all = mine.Concat(others.SelectMany(Segs)).ToList();
            int score = 0;
            foreach (Seg s in mine)
                foreach (Seg t in all)
                {
                    if (s.W == t.W) continue;
                    bool bothMine = moved.Contains(t.W);
                    if (Overlap(s, t)) score += bothMine ? 50 : 100;    // pairs of moved wires are seen twice
                    else if (Crosses(s, t)) score += bothMine ? 1 : 2;
                }
            return score;
        }

        /// <summary>Moves an inner segment sideways; false when that would fold a neighbour segment back.</summary>
        private static bool CanShift(WireEntity w, int i, bool h, float c)
        {
            if (i < 1 || i + 2 >= w.Points.Count) return false;           // segments that end on a pin never move
            PointF before = w.Points[i - 1], after = w.Points[i + 2];
            float old = h ? w.Points[i].Y : w.Points[i].X;
            float b = h ? before.Y : before.X, a = h ? after.Y : after.X;
            return Math.Sign(Math.Round(c - b, 3)) == Math.Sign(Math.Round(old - b, 3)) && Math.Sign(Math.Round(a - c, 3)) == Math.Sign(Math.Round(a - old, 3))
                   && Math.Abs(c - b) > Eps && Math.Abs(a - c) > Eps;
        }

        private static void Shift(WireEntity w, int i, bool h, float c)
        {
            PointF p = w.Points[i], q = w.Points[i + 1];
            w.Points[i] = h ? new PointF(p.X, c) : new PointF(c, p.Y);
            w.Points[i + 1] = h ? new PointF(q.X, c) : new PointF(c, q.Y);
        }

        /// <summary>
        /// Stretched wires that run on top of each other (or on top of another wire) get their middle steps moved apart
        /// by 5 mm (2.5 mm when there is no room), in the order that crosses the fewest wires.
        /// </summary>
        public static void Separate(List<WireEntity> moved, List<WireEntity> others)
        {
            // groups of overlapping inner segments of the moved wires
            List<Seg> inner = moved.SelectMany(Segs).Where(s => s.I >= 1 && s.I + 2 < s.W.Points.Count).ToList();
            List<List<Seg>> groups = new List<List<Seg>>();
            foreach (Seg s in inner)
            {
                List<List<Seg>> touching = groups.Where(g => g.Any(t => t.W != s.W && Overlap(s, t))).ToList();
                List<Seg> merged = new List<Seg> { s };
                foreach (List<Seg> g in touching) { merged.AddRange(g); groups.Remove(g); }
                groups.Add(merged);
            }
            foreach (List<Seg> g in groups.Where(x => x.Count >= 2))
            {
                int k = g.Count;
                List<Func<Seg, float>> keys = new List<Func<Seg, float>> { x => x.A, x => x.B, x => x.A + x.B };
                List<List<Seg>> orders = new List<List<Seg>>();
                foreach (Func<Seg, float> key in keys)
                {
                    orders.Add(g.OrderBy(key).ToList());
                    orders.Add(g.OrderByDescending(key).ToList());
                }
                List<List<PointF>> saved = moved.Select(w => new List<PointF>(w.Points)).ToList();
                int bestScore = int.MaxValue;
                List<List<PointF>> best = null;
                foreach (float spacing in new[] { 5f, 2.5f })
                    foreach (List<Seg> order in orders)
                    {
                        for (int m = 0; m < moved.Count; m++) { moved[m].Points.Clear(); moved[m].Points.AddRange(saved[m]); }
                        bool ok = true;
                        for (int j = 0; j < k && ok; j++)
                        {
                            Seg s = order[j];
                            float c = s.C + (j - (k - 1) / 2f) * spacing;
                            if (!CanShift(s.W, s.I, s.H, c)) ok = false;
                            else Shift(s.W, s.I, s.H, c);
                        }
                        if (!ok) continue;
                        int score = Score(moved, others);
                        if (score < bestScore) { bestScore = score; best = moved.Select(w => new List<PointF>(w.Points)).ToList(); }
                    }
                List<List<PointF>> use = best ?? saved;
                for (int m = 0; m < moved.Count; m++) { moved[m].Points.Clear(); moved[m].Points.AddRange(use[m]); }
            }

            // a single step that still lies on another wire: move it to the nearest free place
            foreach (WireEntity w in moved)
                foreach (Seg s in Segs(w).Where(x => x.I >= 1 && x.I + 2 < w.Points.Count))
                {
                    List<Seg> rest = moved.Where(x => x != w).Concat(others).SelectMany(Segs).ToList();
                    if (!rest.Any(t => Overlap(s, t))) continue;
                    List<PointF> saved = new List<PointF>(w.Points);
                    int bestScore = Score(moved, others);
                    List<PointF> best = null;
                    foreach (float d in new[] { 2.5f, -2.5f, 5f, -5f, 7.5f, -7.5f, 10f, -10f })
                    {
                        w.Points.Clear();
                        w.Points.AddRange(saved);
                        if (!CanShift(w, s.I, s.H, s.C + d)) continue;
                        Shift(w, s.I, s.H, s.C + d);
                        int score = Score(moved, others);
                        if (score < bestScore) { bestScore = score; best = new List<PointF>(w.Points); }
                    }
                    w.Points.Clear();
                    w.Points.AddRange(best ?? saved);
                }
        }

        private static List<PointF> MoveFirst(List<PointF> pts, PointF e)
        {
            PointF old = pts[0];
            if (Same(old, e)) return pts;
            if (pts.Count >= 3)
            {
                // Slide the first segment along: its neighbour corner follows in the cross direction.
                PointF n = pts[1];
                if (Math.Abs(old.X - n.X) < Eps) pts[1] = new PointF(n.X + (e.X - old.X), n.Y);
                else if (Math.Abs(old.Y - n.Y) < Eps) pts[1] = new PointF(n.X, n.Y + (e.Y - old.Y));
                pts[0] = e;
                return pts;
            }
            PointF f = pts[pts.Count - 1];
            if (Math.Abs(e.X - f.X) < Eps || Math.Abs(e.Y - f.Y) < Eps) return new List<PointF> { e, f };
            if (Math.Abs(old.X - f.X) < Eps)        // was vertical: Z shape with a horizontal step in the middle
            {
                float my = Grid((e.Y + f.Y) / 2);
                return new List<PointF> { e, new PointF(e.X, my), new PointF(f.X, my), f };
            }
            if (Math.Abs(old.Y - f.Y) < Eps)        // was horizontal: step in the middle
            {
                float mx = Grid((e.X + f.X) / 2);
                return new List<PointF> { e, new PointF(mx, e.Y), new PointF(mx, f.Y), f };
            }
            return new List<PointF> { e, new PointF(f.X, e.Y), f };
        }
    }

    /// <summary>What an exploded symbol was, so it can be saved again with the same origin and connection points.</summary>
    public class ExplodeInfo
    {
        public SymbolDef Def;
        public PointF Origin;
        public int Rot;
        public bool Mirror;
        public string Tag = "", Component = "", Description = "", Opt = "";
        public HashSet<string> EntityIds = new HashSet<string>();
    }

    /// <summary>A symbol being created from parts of a page. Graphics and pins are in symbol coordinates.</summary>
    public class SymbolDraft
    {
        public string Id = "", Name = "", Category = "Electrical/User", TagPrefix = "";
        public bool ShowPinNames = true, Unique;
        public Dictionary<string, LocText> FieldNames = new Dictionary<string, LocText>();
        public bool HasTagPos;
        public float TagX, TagY;
        public HAlign TagAlign;
        public float TagSize = 3f;
        public bool TagBold = true;
        public int Rev = 1;
        public string Card = "";
        public Replacement ReplacedBy;
        public List<Placing> Placings = new List<Placing>();
        public LocText ExistingName;                  // other languages of a symbol that is saved again
        public List<Entity> Graphics = new List<Entity>();
        public List<PinDef> Pins = new List<PinDef>();
        public PointF Origin;                         // page position of the symbol origin
        public int Rot;                               // orientation of the instance that replaces the parts
        public bool Mirror;
        public string Opt = "";
        public ExplodeInfo FromExplode;

        public RectangleF GraphicsBounds()
        {
            RectangleF r = RectangleF.Empty;
            bool valid = false;
            foreach (Entity g in Graphics) { r = Geo.Union(r, g.Bounds(), valid); valid = true; }
            foreach (PinDef p in Pins) { r = Geo.Union(r, new RectangleF(p.X, p.Y, 0, 0), valid); valid = true; }
            return valid ? r : new RectangleF(-5, -5, 10, 10);
        }
    }

    public static class SymbolBuilder
    {
        private const float Tol = 0.05f;

        /// <summary>Graphics of a placed symbol in page coordinates (pins and the tag are not included).</summary>
        public static List<Entity> Flatten(SymbolEntity s)
        {
            List<Entity> list = new List<Entity>();
            SymbolDef def = s.Def;
            if (def == null) return list;
            foreach (Entity g in def.Graphics)
            {
                if (g is RawEntity || g is SymbolEntity || g is WireEntity) continue;
                Entity c = g.Clone();
                if (s.Mirror) c.MirrorAround(0);
                for (int k = 0; k < s.Rot / 90; k++) c.RotateAround(0, 0);
                c.Move(s.X, s.Y);
                c.Id = "";
                list.Add(c);
            }
            return list;
        }

        /// <summary>Turns a placed symbol back into lines and texts (to change it and save it again).</summary>
        public static List<Entity> Explode(Page page, SymbolEntity s, out ExplodeInfo info)
        {
            info = new ExplodeInfo
            {
                Def = s.Def, Origin = new PointF(s.X, s.Y), Rot = s.Rot, Mirror = s.Mirror,
                Tag = s.Tag ?? "", Component = s.Component ?? "", Description = s.Description ?? "", Opt = s.Opt ?? ""
            };
            List<Entity> parts = Flatten(s);
            int index = page.Entities.IndexOf(s);
            page.Entities.Remove(s);
            foreach (Entity e in parts)
            {
                e.Opt = s.Opt;
                e.Id = page.NewId();
                page.Entities.Insert(Math.Max(0, Math.Min(index++, page.Entities.Count)), e);
                info.EntityIds.Add(e.Id);
            }
            return parts;
        }

        private static PointF ToLocal(PointF p, PointF origin, int rot, bool mirror)
        {
            PointF q = new PointF(p.X - origin.X, p.Y - origin.Y);
            for (int k = 0; k < (4 - rot / 90) % 4; k++) q = Geo.Rot90(q, 0, 0);
            if (mirror) q = new PointF(-q.X, q.Y);
            return new PointF((float)Math.Round(q.X, 3), (float)Math.Round(q.Y, 3));
        }

        private static void EntityToLocal(Entity e, PointF origin, int rot, bool mirror)
        {
            e.Move(-origin.X, -origin.Y);
            for (int k = 0; k < (4 - rot / 90) % 4; k++) e.RotateAround(0, 0);
            if (mirror) e.MirrorAround(0);
        }

        private static bool OnWire(PointF p, WireEntity w) { return w.Points.Count >= 2 && w.Hit(p, Tol); }

        /// <summary>Prepares a symbol from the selected parts: graphics, proposed connection points and origin.</summary>
        public static SymbolDraft FromSelection(Page page, IList<Entity> selection, ExplodeInfo explode, Func<Entity, bool> visible)
        {
            SymbolDraft d = new SymbolDraft();
            List<Entity> graphics = new List<Entity>();          // page coordinates
            List<KeyValuePair<PointF, string>> proposals = new List<KeyValuePair<PointF, string>>();
            Action<PointF, string> propose = delegate(PointF p, string name)
            {
                if (!proposals.Any(q => Geo.Dist(q.Key, p) < Tol)) proposals.Add(new KeyValuePair<PointF, string>(p, name ?? ""));
            };

            List<WireEntity> selWires = selection.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            List<LineEntity> selLines = selection.OfType<LineEntity>().Where(l => l.Points.Count >= 2).ToList();
            List<SymbolEntity> selSyms = selection.OfType<SymbolEntity>().ToList();
            List<WireEntity> outside = page.Entities.OfType<WireEntity>()
                .Where(w => !selection.Contains(w) && w.Points.Count >= 2 && visible(w)).ToList();
            Func<PointF, bool> outsideEnd = p => outside.Any(w => Geo.Dist(w.Points[0], p) < Tol || Geo.Dist(w.Points[w.Points.Count - 1], p) < Tol);
            // touches another selected part: a wire, any drawn graphic (line, box, circle, arc) or a pin of a symbol
            List<Entity> selGraphics = selection.Where(e => !(e is WireEntity) && !(e is SymbolEntity) && !(e is TextEntity) && !(e is RawEntity)).ToList();
            Func<PointF, Entity, bool> insideTouch = (p, self) =>
                selWires.Any(w => w != self && OnWire(p, w)) || selGraphics.Any(g => g != self && g.Hit(p, Tol)) ||
                selSyms.Any(s => s != self && s.PinPositions().Any(q => Geo.Dist(q, p) < Tol));

            foreach (Entity e in selection)
            {
                if (e is RawEntity) continue;
                SymbolEntity s = e as SymbolEntity;
                if (s != null)
                {
                    graphics.AddRange(Flatten(s));
                    SymbolDef def = s.Def;
                    List<PointF> pins = s.PinPositions();
                    for (int i = 0; i < pins.Count; i++)
                    {
                        // a pin stays a connection point if a wire from outside ends on it, or if nothing inside uses it
                        bool usedInside = selWires.Any(w => Geo.Dist(w.Points[0], pins[i]) < Tol || Geo.Dist(w.Points[w.Points.Count - 1], pins[i]) < Tol);
                        if (outsideEnd(pins[i]) || !usedInside) propose(pins[i], def != null ? def.Pins[i].Name : "");
                    }
                    continue;
                }
                WireEntity wire = e as WireEntity;
                if (wire != null)
                {
                    // inside a symbol a wire is just a line
                    LineEntity line = new LineEntity { Style = wire.Style, Width = wire.Width, Color = wire.Color };
                    line.Points.AddRange(wire.Points);
                    graphics.Add(line);
                    foreach (PointF end in new[] { wire.Points[0], wire.Points[wire.Points.Count - 1] })
                        if (outsideEnd(end) || !insideTouch(end, wire)) propose(end, "");
                    continue;
                }
                Entity c = e.Clone();
                c.Id = "";
                graphics.Add(c);
            }
            // wires from outside that end on the middle of a selected wire / line
            foreach (WireEntity w in outside)
                foreach (PointF end in new[] { w.Points[0], w.Points[w.Points.Count - 1] })
                    if (selWires.Any(x => OnWire(end, x)) || selLines.Any(l => l.Hit(end, Tol))) propose(end, "");
            foreach (Entity g in graphics) g.Opt = "";

            if (explode != null && selection.Any(e => explode.EntityIds.Contains(e.Id)))
            {
                // saving a changed existing symbol: same origin and orientation, same connection points
                d.FromExplode = explode;
                d.Origin = explode.Origin;
                d.Rot = explode.Rot;
                d.Mirror = explode.Mirror;
                d.Opt = explode.Opt;
                if (explode.Def != null)
                {
                    SymbolDef def = explode.Def;
                    d.Id = def.Id; d.Name = def.Name.Get(App.Lang); d.ExistingName = def.Name.Clone();
                    d.Category = def.Category; d.TagPrefix = def.TagPrefix; d.ShowPinNames = def.ShowPinNames; d.Unique = def.Unique;
                    d.FieldNames = def.FieldNames;
                    d.HasTagPos = true; d.TagX = def.TagX; d.TagY = def.TagY; d.TagAlign = def.TagAlign; d.TagSize = def.TagSize; d.TagBold = def.TagBold; d.Rev = def.Rev; d.Card = def.Card; d.Placings = def.Placings;
                    foreach (PinDef p in def.Pins) d.Pins.Add(new PinDef { Name = p.Name, X = p.X, Y = p.Y, HasLabelPos = p.HasLabelPos, LabelX = p.LabelX, LabelY = p.LabelY, Color = p.Color, Spare = p.Spare });
                }
            }
            else
            {
                RectangleF b = RectangleF.Empty;
                bool valid = false;
                foreach (Entity g in graphics) { b = Geo.Union(b, g.Bounds(), valid); valid = true; }
                foreach (KeyValuePair<PointF, string> p in proposals) { b = Geo.Union(b, new RectangleF(p.Key, SizeF.Empty), valid); valid = true; }
                // origin on the 5 mm grid, so connection points that were on the grid stay on it
                d.Origin = new PointF((float)Math.Round((b.Left + b.Right) / 10) * 5, (float)Math.Round((b.Top + b.Bottom) / 10) * 5);
                string opt = selection.Count > 0 ? selection[0].Opt : "";
                d.Opt = selection.All(e => e.Opt == opt) ? opt : "";
                int n = 1;
                foreach (KeyValuePair<PointF, string> p in proposals.OrderBy(q => q.Key.Y).ThenBy(q => q.Key.X))
                {
                    PointF local = ToLocal(p.Key, d.Origin, 0, false);
                    string name = p.Value;
                    if (name == "" || d.Pins.Any(x => x.Name == name)) { while (d.Pins.Any(x => x.Name == n.ToString())) n++; name = (n++).ToString(); }
                    d.Pins.Add(new PinDef { Name = name, X = local.X, Y = local.Y });
                }
            }
            foreach (Entity g in graphics)
            {
                EntityToLocal(g, d.Origin, d.Rot, d.Mirror);
                d.Graphics.Add(g);
            }
            return d;
        }

        public static JsonObject ToJson(SymbolDraft d, string lang)
        {
            JsonObject o = new JsonObject();
            o["id"] = d.Id;
            LocText name = d.ExistingName != null ? d.ExistingName.Clone() : new LocText();
            name.Set(lang, d.Name);
            o["name"] = name.ToJson();
            o["category"] = d.Category;
            o["tagPrefix"] = d.TagPrefix;
            if (!d.HasTagPos)
            {
                RectangleF b = d.GraphicsBounds();
                d.TagX = (float)Math.Round(b.Right + 2, 1);
                d.TagY = (float)Math.Round((b.Top + b.Bottom) / 2 - 1, 1);
            }
            o["tagPos"] = new List<object> { (double)d.TagX, (double)d.TagY };
            if (d.HasTagPos && d.TagAlign != HAlign.Left) o["tagAlign"] = d.TagAlign.ToString().ToLowerInvariant();
            if (d.TagSize != 3f) o["tagSize"] = (double)d.TagSize;
            if (!d.TagBold) o["tagBold"] = false;
            o.SetIf("unique", d.Unique);
            o.SetIf("rev", d.Rev, 1);
            o.SetIf("card", d.Card);
            if (d.Placings.Count > 0)
                o["placings"] = d.Placings.Select(p =>
                {
                    JsonObject x = new JsonObject();
                    x["name"] = p.Name.ToJson();
                    x.SetIf("rot", p.Rot, 0);
                    x.SetIf("mirror", p.Mirror);
                    return (object)x;
                }).ToList();
            if (d.ReplacedBy != null) o["replacedBy"] = d.ReplacedBy.ToJson();
            if (d.FieldNames.Count > 0)
            {
                JsonObject fn = new JsonObject();
                foreach (KeyValuePair<string, LocText> kv in d.FieldNames) fn[kv.Key] = kv.Value.ToJson();
                o["fieldNames"] = fn;
            }
            if (!d.ShowPinNames) o["showPinNames"] = false;
            List<object> pins = new List<object>();
            foreach (PinDef p in d.Pins)
            {
                JsonObject po = new JsonObject();
                po["name"] = p.Name ?? "";
                po["x"] = (double)p.X;
                po["y"] = (double)p.Y;
                po.SetIf("color", p.Color);
                po.SetIf("spare", p.Spare);
                if (p.HasLabelPos) { po["lx"] = (double)p.LabelX; po["ly"] = (double)p.LabelY; }
                pins.Add(po);
            }
            o["pins"] = pins;
            List<object> graphics = new List<object>();
            foreach (Entity g in d.Graphics)
            {
                JsonObject go = g.ToJson();
                go.Remove("id");
                go.Remove("opt");
                graphics.Add(go);
            }
            o["graphics"] = graphics;
            return o;
        }
    }
}
