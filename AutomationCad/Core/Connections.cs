using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>A connection point of a component as it stands on a page, with the wires that hold there.</summary>
    public class PinPoint
    {
        public SymbolEntity Symbol;
        public int Index;
        public PointF At;
        public readonly List<WireEntity> Wires = new List<WireEntity>(1);
        public bool Joined;                      // another component's connection point stands right on it
        public bool Twin;                        // the same terminal has a second point on the component (an earlier drawing's lead), and a wire holds there

        public bool Held { get { return Wires.Count > 0 || Joined; } }

        /// <summary>"F24:2"; a component without a tag by its name in the library.</summary>
        public string Name
        {
            get
            {
                string pin = Symbol.PinName(Index);
                return Symbol.Called + (pin != "" ? ":" + pin : "");
            }
        }
    }

    /// <summary>
    /// A wire end that looks connected but is not: it stops just beside a connection point or another wire, or the wire is broken
    /// off and goes on a little further.
    /// </summary>
    public class WireGap
    {
        public WireEntity Wire;
        public bool Start;
        public PointF From, To;
        public PinPoint Pin;                     // the connection point beside it ...
        public WireEntity Other;                 // ... or the wire
        public bool Broken;                      // the two ends of a wire that is interrupted (something may be missing between them)
        public float Size { get { return Geo.Dist(From, To); } }
    }

    /// <summary>Two wires that lie on each other for a stretch, or one with its corner on the other: they look connected and cannot be told apart.</summary>
    public class WireClash
    {
        public WireEntity A, B;                 // B null: the wire runs over a connection point
        public PinPoint Pin;
        public PointF From, To;                  // the stretch (a corner: the same point twice)
    }

    /// <summary>
    /// What is connected and what is not, by one rule for the circles on the sheet, the wire list, the problems and the Automation
    /// Suite's wiring file: a wire holds at a connection point when it ends there or runs over it.
    /// </summary>
    public static class Connections
    {
        public const float Tol = 0.05f;

        /// <summary>The connection points of the visible components of a page, in the components' order.</summary>
        public static List<PinPoint> Of(Page page, Func<Entity, bool> visible)
        {
            List<PinPoint> all = new List<PinPoint>();
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>())
            {
                if (!visible(s)) continue;
                List<PointF> at = s.PinPositions();
                for (int i = 0; i < at.Count; i++) all.Add(new PinPoint { Symbol = s, Index = i, At = at[i] });
            }
            // sorted by X: a wire asks only the points between its left and its right
            List<PinPoint> byX = all.OrderBy(p => p.At.X).ToList();
            float[] xs = byX.Select(p => p.At.X).ToArray();
            foreach (WireEntity w in page.Entities.OfType<WireEntity>())
            {
                if (w.Points.Count < 2 || !visible(w)) continue;
                RectangleF b = Geo.BoundsOf(w.Points);
                for (int i = First(xs, b.Left - Tol); i < xs.Length && xs[i] <= b.Right + Tol; i++)
                    if (byX[i].At.Y >= b.Top - Tol && byX[i].At.Y <= b.Bottom + Tol && w.Hit(byX[i].At, Tol)) byX[i].Wires.Add(w);
            }
            for (int i = 0; i < byX.Count; i++)
                for (int k = i + 1; k < byX.Count && xs[k] - xs[i] < Tol; k++)
                    if (byX[k].Symbol != byX[i].Symbol && Geo.Dist(byX[k].At, byX[i].At) < Tol) byX[i].Joined = byX[k].Joined = true;
            for (int i = 0; i < all.Count; i++)
            {
                SymbolDef d = all[i].Symbol.Def;
                if (all[i].Held || d == null || d.ReplacedBy == null) continue;
                for (int k = i - all[i].Index; k < all.Count && all[k].Symbol == all[i].Symbol; k++)
                    if (all[k].Held && d.SameTerminal(all[k].Index, all[i].Index)) all[i].Twin = true;
            }
            return all;
        }

        /// <summary>
        /// The connection points that should have a wire and have none: red on the sheet, a line on the Problems page. Not those that may
        /// stay free (spare in the library, left open by the user), strip terminals, arrows, and a second earth point of a device.
        /// </summary>
        public static List<PinPoint> Missing(List<PinPoint> points)
        {
            List<PinPoint> open = new List<PinPoint>();
            foreach (PinPoint p in points)
            {
                SymbolDef d = p.Symbol.Def;
                if (p.Held || p.Twin || d == null || d.Retired || d.Converted || d.ProjectFolder != "" || p.Index >= d.Pins.Count || d.Pins[p.Index].Spare || p.Symbol.IsLeftOpen(p.Index)) continue;
                if (Numbers.IsTerminal(p.Symbol) || Xref.IsReference(p.Symbol)) continue;
                if (IsEarth(d, p.Index) && points.Any(q => q.Symbol == p.Symbol && q.Held && IsEarth(d, q.Index))) continue;
                open.Add(p);
            }
            return open;
        }

        private static bool IsEarth(SymbolDef d, int pin) { return pin < d.Pins.Count && d.Pins[pin].Name.StartsWith("PE", StringComparison.Ordinal); }

        private static int First(float[] xs, float from)
        {
            int lo = 0, hi = xs.Length;
            while (lo < hi) { int mid = (lo + hi) / 2; if (xs[mid] < from) lo = mid + 1; else hi = mid; }
            return lo;
        }

        /// <summary>The wires of a page that are connected to each other, for Leads.</summary>
        public static List<List<WireEntity>> Nets(Page page, Func<Entity, bool> visible)
        {
            return WireTools.Nets(page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && visible(w)).ToList());
        }

        /// <summary>What one of the connection points is connected to: "25L1 → E21:L"; "" when nothing is.</summary>
        public static string Leads(List<PinPoint> points, List<List<WireEntity>> nets, PinPoint p, int most = 3)
        {
            List<string> to = new List<string>();
            string number = "";
            if (p.Wires.Count > 0)
            {
                HashSet<WireEntity> net = new HashSet<WireEntity>(nets.First(n => n.Contains(p.Wires[0])));
                number = net.Select(w => w.Label).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? "";
                foreach (PinPoint q in points)
                    if ((q.Symbol != p.Symbol || q.Index != p.Index) && q.Wires.Any(net.Contains) && !to.Contains(q.Name)) to.Add(q.Name);
            }
            if (p.Joined)
                foreach (PinPoint q in points)
                    if (q.Symbol != p.Symbol && Geo.Dist(q.At, p.At) < Tol && !to.Contains(q.Name)) to.Insert(0, q.Name);
            to.Remove(number);
            string where = string.Join(", ", to.Take(most)) + (to.Count > most ? " +" + (to.Count - most) : "");
            return number + (where == "" ? "" : (number == "" ? "" : "  ") + "\u2192  " + where);
        }

        /// <summary>
        /// The wire ends of a page that stop just beside what they were drawn to: straight on up to 6 mm before a connection point,
        /// up to 3 mm past it, up to 1.3 mm beside it, or up to 1 mm from another wire; and two loose ends that face each other
        /// in one line up to 15 mm apart: a wire that is interrupted.
        /// </summary>
        public static List<WireGap> Gaps(Page page, Func<string, string, bool> together, List<PointF> open = null)
        {
            List<WireGap> gaps = new List<WireGap>();
            if (open == null) open = Drawing.Renderer.OpenEnds(page, e => true);
            if (open.Count == 0) return gaps;
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(x => x.Points.Count >= 2).ToList();
            List<PinPoint> pins = Of(page, e => e is SymbolEntity);
            foreach (WireEntity w in wires)
                foreach (bool start in new[] { true, false })
                {
                    PointF end = start ? w.Points[0] : w.Points[w.Points.Count - 1], prev = start ? w.Points[1] : w.Points[w.Points.Count - 2];
                    if (!open.Any(o => Geo.Dist(o, end) < Tol)) continue;
                    float len = Geo.Dist(prev, end);
                    if (len < 1e-3f) continue;
                    float ux = (end.X - prev.X) / len, uy = (end.Y - prev.Y) / len;
                    WireGap best = null;
                    foreach (PinPoint q in pins)
                    {
                        float dx = q.At.X - end.X, dy = q.At.Y - end.Y;
                        if (Math.Abs(dx) > 6.1f || Math.Abs(dy) > 6.1f) continue;
                        float t = dx * ux + dy * uy, off = Math.Abs(dx * uy - dy * ux);
                        bool straight = off <= Tol && t <= 6 && t >= -Math.Min(3, len - 0.5f), beside = off <= 1.3f && t <= 2.6f && t >= -1.3f;
                        if (!straight && !beside || !together(q.Symbol.Opt, w.Opt)) continue;
                        WireGap g = new WireGap { Wire = w, Start = start, From = end, To = q.At, Pin = q };
                        if (best == null || g.Size < best.Size) best = g;
                    }
                    foreach (WireEntity o in wires)
                    {
                        if (best != null || o == w || !RectangleF.Inflate(Geo.BoundsOf(o.Points), 1, 1).Contains(end) || !together(o.Opt, w.Opt)) continue;
                        // two ends that face each other: one of them is taken to the other
                        PointF at = new[] { o.Points[0], o.Points[o.Points.Count - 1] }.OrderBy(p => Geo.Dist(p, end)).First();
                        if (Geo.Dist(at, end) > 1)
                        {
                            float d;
                            at = WireTools.PointAt(o.Points, WireTools.Param(o.Points, end, out d));
                            if (d > 1) continue;
                        }
                        best = new WireGap { Wire = w, Start = start, From = end, To = at, Other = o };
                    }
                    if (best == null)
                        foreach (WireEntity o in wires)
                            foreach (bool first in new[] { true, false })
                            {
                                PointF at = first ? o.Points[0] : o.Points[o.Points.Count - 1], before = first ? o.Points[1] : o.Points[o.Points.Count - 2];
                                float dx = at.X - end.X, dy = at.Y - end.Y, t = dx * ux + dy * uy, back = Geo.Dist(before, at);
                                if (t < 1 || t > 15 || best != null && t >= best.Size || Math.Abs(dx * uy - dy * ux) > Tol || back < 1e-3f) continue;
                                if (((at.X - before.X) * ux + (at.Y - before.Y) * uy) / back > -0.99f || !together(o.Opt, w.Opt) || !open.Any(q => Geo.Dist(q, at) < Tol)) continue;
                                best = new WireGap { Wire = w, Start = start, From = end, To = at, Other = o, Broken = true };
                            }
                    if (best != null && !gaps.Any(g => g.Other == w && Geo.Dist(g.To, end) < Tol)) gaps.Add(best);
                }
            return gaps;
        }

        /// <summary>Lines nearer than this cannot be told apart on the sheet.</summary>
        public const float Near = 0.8f;

        /// <summary>
        /// The wires of a page that lie on one another or run on over a connection point, through the component it belongs to. A short piece that begins at the same end as another wire and lies wholly on it does no harm
        /// (converted drawings have them), nor do wires of options that never come together.
        /// </summary>
        public static List<WireClash> Clashes(Page page, Func<Entity, bool> visible, Func<string, string, bool> together)
        {
            List<WireClash> found = new List<WireClash>();
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && visible(w)).ToList();
            RectangleF[] boxes = Drawing.Renderer.WireBoxes(wires);
            for (int i = 0; i < wires.Count; i++)
                for (int k = i + 1; k < wires.Count; k++)
                {
                    WireEntity a = wires[i], b = wires[k];
                    if (!boxes[i].IntersectsWith(boxes[k]) || a.Opt != b.Opt && !together(a.Opt, b.Opt)) continue;
                    WireClash c = Clash(a, b);
                    if (c != null) found.Add(c);
                }
            // a wire that goes on past a connection point runs through the component: it would bridge it
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>())
            {
                if (s.Def == null || !visible(s) || Xref.IsReference(s)) continue;
                List<PointF> pins = s.PinPositions().ToList();
                for (int i = 0; i < pins.Count; i++)
                    foreach (WireEntity w in wires)
                    {
                        PointF q = pins[i];
                        if (Geo.Dist(q, w.Points[0]) < Near || Geo.Dist(q, w.Points[w.Points.Count - 1]) < Near || !w.Hit(q, Near) || w.Opt != s.Opt && !together(w.Opt, s.Opt)) continue;
                        found.Add(new WireClash { A = w, Pin = new PinPoint { Symbol = s, Index = i, At = q }, From = q, To = q });
                    }
            }
            return found;
        }

        private static WireClash Clash(WireEntity a, WireEntity b)
        {
            WireClash worst = null;
            for (int m = 0; m + 1 < a.Points.Count; m++)
                for (int n = 0; n + 1 < b.Points.Count; n++)
                {
                    PointF p = a.Points[m], q = a.Points[m + 1];
                    float len = Geo.Dist(p, q);
                    if (len < Tol) continue;
                    float ux = (q.X - p.X) / len, uy = (q.Y - p.Y) / len;
                    Func<PointF, float> along = x => (x.X - p.X) * ux + (x.Y - p.Y) * uy, off = x => Math.Abs((x.X - p.X) * uy - (x.Y - p.Y) * ux);
                    PointF r = b.Points[n], s = b.Points[n + 1];
                    if (off(r) > Near || off(s) > Near) continue;
                    float from = Math.Max(0, Math.Min(along(r), along(s))), to = Math.Min(len, Math.Max(along(r), along(s)));
                    if (to - from <= Tol || worst != null && Geo.Dist(worst.From, worst.To) >= to - from) continue;
                    worst = new WireClash { A = a, B = b, From = new PointF(p.X + ux * from, p.Y + uy * from), To = new PointF(p.X + ux * to, p.Y + uy * to) };
                }
            if (worst != null) return Doubled(a, b) || Doubled(b, a) ? null : worst;
            foreach (WireEntity w in new[] { a, b })
            {
                WireEntity o = w == a ? b : a;
                for (int i = 1; i + 1 < w.Points.Count; i++)
                    if (o.Hit(w.Points[i], Tol) && Geo.Dist(o.Points[0], w.Points[i]) > Tol && Geo.Dist(o.Points[o.Points.Count - 1], w.Points[i]) > Tol)
                        return new WireClash { A = a, B = b, From = w.Points[i], To = w.Points[i] };
            }
            return null;
        }

        /// <summary>The first lies wholly on the second and shares an end with it.</summary>
        private static bool Doubled(WireEntity w, WireEntity on)
        {
            PointF s = on.Points[0], e = on.Points[on.Points.Count - 1];
            if (!new[] { w.Points[0], w.Points[w.Points.Count - 1] }.Any(p => Geo.Dist(p, s) < Tol || Geo.Dist(p, e) < Tol)) return false;
            for (int i = 0; i < w.Points.Count; i++)
                if (!on.Hit(w.Points[i], Tol) || i > 0 && !on.Hit(new PointF((w.Points[i].X + w.Points[i - 1].X) / 2, (w.Points[i].Y + w.Points[i - 1].Y) / 2), Tol)) return false;
            return true;
        }

        /// <summary>Takes a wire end to where it belongs; its lines stay horizontal and vertical.</summary>
        public static void Close(Page page, WireGap gap)
        {
            int at = gap.Start ? 0 : gap.Wire.Points.Count - 1;
            if (!page.Entities.Contains(gap.Wire) || Geo.Dist(gap.Wire.Points[at], gap.From) > Tol) return;       // it was changed since
            List<PointF> pts = WireEdit.MoveCorner(gap.Wire.Points, at, gap.To);
            gap.Wire.Points.Clear();
            gap.Wire.Points.AddRange(pts);
            page.Modified = true;
        }
    }
}
