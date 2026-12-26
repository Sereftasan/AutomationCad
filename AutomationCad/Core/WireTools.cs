using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>Trimming, breaking wires under symbols, potentials (connected wires) and wire numbers.</summary>
    public static class WireTools
    {
        private const float Tol = 0.05f;

        // ------------------------------------------------------------ path helpers (position along a polyline)
        public static float Length(IList<PointF> pts)
        {
            float l = 0;
            for (int i = 0; i + 1 < pts.Count; i++) l += Geo.Dist(pts[i], pts[i + 1]);
            return l;
        }

        /// <summary>Distance along the path of the point of the path nearest to p; dist = how far p is from the path.</summary>
        public static float Param(IList<PointF> pts, PointF p, out float dist)
        {
            float best = float.MaxValue, at = 0, run = 0;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                PointF a = pts[i], b = pts[i + 1];
                float len = Geo.Dist(a, b);
                float t = 0;
                if (len > 1e-6f)
                    t = Math.Max(0, Math.Min(1, ((p.X - a.X) * (b.X - a.X) + (p.Y - a.Y) * (b.Y - a.Y)) / (len * len)));
                PointF q = new PointF(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));
                float d = Geo.Dist(p, q);
                if (d < best - 1e-6f) { best = d; at = run + t * len; }
                run += len;
            }
            dist = best;
            return at;
        }

        public static PointF PointAt(IList<PointF> pts, float s)
        {
            float run = 0;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                float len = Geo.Dist(pts[i], pts[i + 1]);
                if (s <= run + len || i + 2 == pts.Count)
                {
                    float t = len < 1e-6f ? 0 : Math.Max(0, Math.Min(1, (s - run) / len));
                    return new PointF((float)Math.Round(pts[i].X + t * (pts[i + 1].X - pts[i].X), 3), (float)Math.Round(pts[i].Y + t * (pts[i + 1].Y - pts[i].Y), 3));
                }
                run += len;
            }
            return pts.Count > 0 ? pts[pts.Count - 1] : PointF.Empty;
        }

        /// <summary>The part of the path between s0 and s1 (s0 &lt; s1), with its corner points.</summary>
        public static List<PointF> SubPath(IList<PointF> pts, float s0, float s1)
        {
            List<PointF> result = new List<PointF> { PointAt(pts, s0) };
            float run = 0;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                run += Geo.Dist(pts[i], pts[i + 1]);
                if (run > s0 + 1e-4f && run < s1 - 1e-4f) result.Add(pts[i + 1]);
            }
            result.Add(PointAt(pts, s1));
            return WireStretch.Normalize(result);
        }

        private static IEnumerable<KeyValuePair<PointF, PointF>> Segments(Entity e)
        {
            PolyEntity poly = e as PolyEntity;
            if (poly != null)
            {
                for (int i = 0; i + 1 < poly.Points.Count; i++) yield return new KeyValuePair<PointF, PointF>(poly.Points[i], poly.Points[i + 1]);
                if (poly.IsClosed && poly.Points.Count > 2) yield return new KeyValuePair<PointF, PointF>(poly.Points[poly.Points.Count - 1], poly.Points[0]);
                yield break;
            }
            RectEntity r = e as RectEntity;
            if (r != null)
            {
                PointF a = new PointF(r.X, r.Y), b = new PointF(r.X + r.W, r.Y), c = new PointF(r.X + r.W, r.Y + r.H), d = new PointF(r.X, r.Y + r.H);
                yield return new KeyValuePair<PointF, PointF>(a, b);
                yield return new KeyValuePair<PointF, PointF>(b, c);
                yield return new KeyValuePair<PointF, PointF>(c, d);
                yield return new KeyValuePair<PointF, PointF>(d, a);
            }
        }

        /// <summary>Intersection of two segments (touching counts), or null. Parallel segments give null.</summary>
        private static PointF? Intersect(PointF p1, PointF p2, PointF q1, PointF q2)
        {
            float rx = p2.X - p1.X, ry = p2.Y - p1.Y, sx = q2.X - q1.X, sy = q2.Y - q1.Y;
            float den = rx * sy - ry * sx;
            if (Math.Abs(den) < 1e-6f) return null;
            float t = ((q1.X - p1.X) * sy - (q1.Y - p1.Y) * sx) / den;
            float u = ((q1.X - p1.X) * ry - (q1.Y - p1.Y) * rx) / den;
            float et = 1e-4f;
            if (t < -et || t > 1 + et || u < -et || u > 1 + et) return null;
            return new PointF(p1.X + t * rx, p1.Y + t * ry);
        }

        private static List<PointF> PathOf(PolyEntity e)
        {
            List<PointF> pts = new List<PointF>(e.Points);
            if (e.IsClosed && pts.Count > 2) pts.Add(pts[0]);
            return pts;
        }

        /// <summary>Places along the path of e where other parts cross or touch it (the edges a trim stops at).</summary>
        public static List<float> CutParams(Page page, PolyEntity e, Func<Entity, bool> visible)
        {
            List<PointF> path = PathOf(e);
            List<float> cuts = new List<float>();
            Action<PointF> add = delegate(PointF p)
            {
                float d;
                float s = Param(path, p, out d);
                if (d < Tol && !cuts.Any(c => Math.Abs(c - s) < 1e-3f)) cuts.Add(s);
            };
            foreach (Entity o in page.Entities)
            {
                if (o == e || !visible(o)) continue;
                SymbolEntity sym = o as SymbolEntity;
                if (sym != null)
                {
                    foreach (PointF pin in sym.PinPositions()) add(pin);
                    continue;
                }
                foreach (KeyValuePair<PointF, PointF> other in Segments(o))
                    for (int i = 0; i + 1 < path.Count; i++)
                    {
                        PointF? x = Intersect(path[i], path[i + 1], other.Key, other.Value);
                        if (x.HasValue) add(x.Value);
                    }
            }
            cuts.Sort();
            return cuts;
        }

        public class TrimResult
        {
            public PolyEntity Original;
            public List<List<PointF>> Pieces = new List<List<PointF>>();     // what remains (0, 1 or 2 pieces)
            public List<PointF> Removed = new List<PointF>();                 // the part that is cut away (for the preview)
        }

        /// <summary>
        /// Trim like in AutoCAD: the clicked part of a wire or line is removed up to the nearest crossing / touching part
        /// (or pin) on each side. Without any crossing the whole wire is removed.
        /// </summary>
        public static TrimResult Trim(Page page, PolyEntity e, PointF click, Func<Entity, bool> visible)
        {
            TrimResult r = new TrimResult { Original = e };
            List<PointF> path = PathOf(e);
            float total = Length(path), d;
            float at = Param(path, click, out d);
            List<float> cuts = CutParams(page, e, visible);
            float a = cuts.Where(c => c < at - 1e-3f).DefaultIfEmpty(0f).Max();
            float b = cuts.Where(c => c > at + 1e-3f).DefaultIfEmpty(total).Min();
            if (e.IsClosed && e.Points.Count > 2)
            {
                // a closed shape opens up: the rest goes from b around to a
                bool cutBefore = cuts.Any(c => c < at - 1e-3f), cutAfter = cuts.Any(c => c > at + 1e-3f);
                if (!cutBefore && cuts.Count > 0) a = cuts.Max() - total;      // wrap around
                if (!cutAfter && cuts.Count > 0) b = cuts.Min() + total;
                if (cuts.Count == 0) { r.Removed = path; return r; }           // nothing to stop at: remove all
                List<PointF> twice = new List<PointF>(path);
                twice.AddRange(path.Skip(1));
                float rs = a < 0 ? a + total : a;
                r.Removed = SubPath(twice, rs, rs + (b - a));
                float from = b, to = a + total;
                if (from > total) { from -= total; to -= total; }
                if (to - from > 1e-3f) r.Pieces.Add(SubPath(twice, from, to));
                return r;
            }
            if (a > 1e-3f) r.Pieces.Add(SubPath(path, 0, a));
            if (total - b > 1e-3f) r.Pieces.Add(SubPath(path, b, total));
            r.Removed = SubPath(path, a, b);
            return r;
        }

        public class Split
        {
            public WireEntity Original;
            public string OriginalLabel = "";
            public List<WireEntity> Pieces = new List<WireEntity>();        // the original first, then the new wires
        }

        /// <summary>Puts the trim result on the page: the original keeps the first piece, the others become new wires/lines.</summary>
        public static Split ApplyTrim(Page page, TrimResult r)
        {
            Split split = new Split { Original = r.Original as WireEntity, OriginalLabel = r.Original is WireEntity ? ((WireEntity)r.Original).Label : "" };
            if (r.Pieces.Count == 0) { page.Entities.Remove(r.Original); return split; }
            int index = page.Entities.IndexOf(r.Original);
            LineEntity line = r.Original as LineEntity;
            if (line != null) line.Closed = false;
            for (int i = 0; i < r.Pieces.Count; i++)
            {
                PolyEntity target = r.Original;
                if (i > 0)
                {
                    target = (PolyEntity)r.Original.Clone();
                    target.Id = page.NewId();
                    page.Entities.Insert(Math.Min(page.Entities.Count, ++index), target);
                }
                target.Points.Clear();
                target.Points.AddRange(r.Pieces[i]);
                if (target is WireEntity) split.Pieces.Add((WireEntity)target);
            }
            return split;
        }

        /// <summary>What a trim at this point would cut away, without changing the page (preview). Null when nothing is there.</summary>
        public static List<PointF> TrimPreview(Page page, PolyEntity poly, RectEntity rect, PointF click, Func<Entity, bool> visible)
        {
            if (rect != null)
            {
                // the rectangle is swapped for a closed line only while the preview is computed
                int i = page.Entities.IndexOf(rect);
                LineEntity temp = new LineEntity { Closed = true, Id = rect.Id, Opt = rect.Opt };
                temp.Points.AddRange(new[] { new PointF(rect.X, rect.Y), new PointF(rect.X + rect.W, rect.Y), new PointF(rect.X + rect.W, rect.Y + rect.H), new PointF(rect.X, rect.Y + rect.H) });
                page.Entities[i] = temp;
                try { return Trim(page, temp, click, visible).Removed; }
                finally { page.Entities[i] = rect; }
            }
            return poly != null ? Trim(page, poly, click, visible).Removed : null;
        }

        /// <summary>A rectangle cannot be trimmed itself: it becomes a closed line first.</summary>
        public static LineEntity RectToLine(Page page, RectEntity rect)
        {
            LineEntity l = new LineEntity { Closed = true, Fill = rect.Fill, Style = rect.Style, Width = rect.Width, Color = rect.Color, Opt = rect.Opt, Id = rect.Id };
            l.Points.AddRange(new[] { new PointF(rect.X, rect.Y), new PointF(rect.X + rect.W, rect.Y), new PointF(rect.X + rect.W, rect.Y + rect.H), new PointF(rect.X, rect.Y + rect.H) });
            int i = page.Entities.IndexOf(rect);
            page.Entities[i] = l;
            return l;
        }

        /// <summary>
        /// A symbol placed on a wire: the part of the wire between two of its pins (running through the symbol) is removed,
        /// so the wire ends on the pins and is connected. Returns the wires that were split.
        /// </summary>
        public static List<Split> BreakUnderSymbol(Page page, SymbolEntity sym, Func<Entity, bool> visible)
        {
            List<Split> result = new List<Split>();
            List<PointF> pins = sym.PinPositions();
            if (pins.Count < 2) return result;
            RectangleF body = sym.Bounds();
            body.Inflate(0.1f, 0.1f);
            foreach (WireEntity w in page.Entities.OfType<WireEntity>().Where(x => x.Points.Count >= 2 && visible(x)).ToList())
            {
                List<PointF> path = new List<PointF>(w.Points);
                List<float> hits = new List<float>();
                foreach (PointF pin in pins)
                {
                    float d;
                    float s = Param(path, pin, out d);
                    if (d < Tol && !hits.Any(h => Math.Abs(h - s) < 1e-3f)) hits.Add(s);
                }
                if (hits.Count < 2) continue;
                hits.Sort();
                List<KeyValuePair<float, float>> gaps = new List<KeyValuePair<float, float>>();
                for (int i = 0; i + 1 < hits.Count; i++)
                {
                    // only the part that runs through this symbol
                    PointF mid = PointAt(path, (hits[i] + hits[i + 1]) / 2);
                    if (body.Contains(mid)) gaps.Add(new KeyValuePair<float, float>(hits[i], hits[i + 1]));
                }
                if (gaps.Count == 0) continue;
                float total = Length(path), start = 0;
                List<List<PointF>> pieces = new List<List<PointF>>();
                foreach (KeyValuePair<float, float> g in gaps)
                {
                    if (g.Key - start > 1e-3f) pieces.Add(SubPath(path, start, g.Key));
                    start = g.Value;
                }
                if (total - start > 1e-3f) pieces.Add(SubPath(path, start, total));
                TrimResult tr = new TrimResult { Original = w, Pieces = pieces };
                Split split = ApplyTrim(page, tr);
                result.Add(split);
            }
            return result;
        }

        // ------------------------------------------------------------ potentials and wire numbers
        /// <summary>Groups of wires that are connected to each other directly (end on end or end on a wire), not through symbols.</summary>
        public static List<List<WireEntity>> Nets(IList<WireEntity> wires, Func<WireEntity, WireEntity, bool> canConnect = null)
        {
            int n = wires.Count;
            int[] parent = Enumerable.Range(0, n).ToArray();
            RectangleF[] boxes = wires.Select(w => { RectangleF r = Geo.BoundsOf(w.Points); r.Inflate(Tol, Tol); return r; }).ToArray();
            Func<int, int> find = null;
            find = i => parent[i] == i ? i : (parent[i] = find(parent[i]));
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    if (!RectangleF.Inflate(boxes[i], Tol, Tol).IntersectsWith(boxes[j])) continue;
                    WireEntity a = wires[i], b = wires[j];
                    bool touch = a.Hit(b.Points[0], Tol) || a.Hit(b.Points[b.Points.Count - 1], Tol) ||
                                 b.Hit(a.Points[0], Tol) || b.Hit(a.Points[a.Points.Count - 1], Tol);
                    if (touch && (canConnect == null || canConnect(a, b))) parent[find(i)] = find(j);
                }
            return Enumerable.Range(0, n).GroupBy(find).Select(g => g.Select(i => wires[i]).ToList()).ToList();
        }

        /// <summary>Pins a group of wires holds at, e.g. "-F2:2" (symbols without a tag use their symbol id): at the wires' ends first, then those a wire runs over.</summary>
        public static List<string> Ends(Page page, IEnumerable<WireEntity> net, Func<Entity, bool> visible) { return Ends(PinsOf(page, visible), net); }

        /// <summary>The symbols of a page with their pins, for Ends of many wires of it.</summary>
        public static List<KeyValuePair<SymbolEntity, List<PointF>>> PinsOf(Page page, Func<Entity, bool> visible)
        {
            return page.Entities.OfType<SymbolEntity>().Where(x => visible(x)).Select(s => new KeyValuePair<SymbolEntity, List<PointF>>(s, s.PinPositions())).ToList();
        }

        public static List<string> Ends(List<KeyValuePair<SymbolEntity, List<PointF>>> syms, IEnumerable<WireEntity> net)
        {
            List<string> list = new List<string>();
            Action<SymbolEntity, int> add = (s, i) =>
            {
                string pin = s.PinName(i), name = (s.Tag != "" ? s.Tag : s.Symbol) + (pin != "" ? ":" + pin : "");
                if (!list.Contains(name)) list.Add(name);
            };
            List<WireEntity> wires = net.ToList();
            foreach (WireEntity w in wires)
                foreach (PointF end in new[] { w.Points[0], w.Points[w.Points.Count - 1] })
                    foreach (KeyValuePair<SymbolEntity, List<PointF>> sp in syms)
                        for (int i = 0; i < sp.Value.Count; i++)
                            if (Math.Abs(sp.Value[i].X - end.X) < Tol && Geo.Dist(sp.Value[i], end) < Tol) add(sp.Key, i);
            foreach (WireEntity w in wires)
            {
                RectangleF box = RectangleF.Inflate(Geo.BoundsOf(w.Points), Tol, Tol);
                foreach (KeyValuePair<SymbolEntity, List<PointF>> sp in syms)
                    for (int i = 0; i < sp.Value.Count; i++)
                        if (box.Contains(sp.Value[i]) && w.Hit(sp.Value[i], Tol)) add(sp.Key, i);
            }
            return list;
        }

        /// <summary>Highest plain number used as a wire number in the project (0 when none).</summary>
        public static int HighestNumber(Project p)
        {
            int max = 0;
            foreach (Page pg in p.Pages)
                foreach (WireEntity w in pg.Entities.OfType<WireEntity>())
                {
                    int v;
                    if (int.TryParse(w.Label, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) max = Math.Max(max, v);
                }
            return max;
        }

        /// <summary>Wire numbers in use on a page with the "page.n" scheme, to continue after the highest one.</summary>
        public static int HighestOnPage(Page pg, string prefix)
        {
            int max = 0;
            foreach (WireEntity w in pg.Entities.OfType<WireEntity>())
            {
                int v;
                if (w.Label.StartsWith(prefix, StringComparison.Ordinal) &&
                    int.TryParse(w.Label.Substring(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) max = Math.Max(max, v);
            }
            return max;
        }

        /// <summary>Page number without leading zeros for page-based wire numbers ("003" gives "3").</summary>
        public static string PagePrefix(Page pg)
        {
            int v;
            return int.TryParse(pg.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v.ToString(CultureInfo.InvariantCulture) : pg.Id;
        }

        /// <summary>Next number after the given label ("12" gives "13", "3.4" gives "3.5", "K12A" gives "K13A"); "" when it has no number.</summary>
        public static string NextLabel(string label, Func<string, bool> used)
        {
            if (string.IsNullOrEmpty(label)) return "";
            int end = label.Length;
            while (end > 0 && !char.IsDigit(label[end - 1])) end--;
            int start = end;
            while (start > 0 && char.IsDigit(label[start - 1])) start--;
            if (start == end) return "";
            string head = label.Substring(0, start), tail = label.Substring(end);
            long n = long.Parse(label.Substring(start, end - start), CultureInfo.InvariantCulture);
            for (int k = 0; k < 10000; k++)
            {
                n++;
                string candidate = head + n.ToString(CultureInfo.InvariantCulture) + tail;
                if (used == null || !used(candidate)) return candidate;
            }
            return "";
        }
    }
}
