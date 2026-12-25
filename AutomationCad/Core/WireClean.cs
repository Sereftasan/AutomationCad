using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutomationCad.Core
{
    /// <summary>
    /// Tidies the wires of converted drawings (Caddy++, a PDF, an AI): there each corner is a small part of its own and a wire
    /// number only a text. Afterwards a wire is one line with corners from pin to pin, and its number belongs to it. The page
    /// looks the same before and after.
    /// </summary>
    public static class WireClean
    {
        public class Result
        {
            public int LinesToWires, WiresBefore, WiresAfter, Numbers, Ends, Steps;
            public readonly List<string> Doubts = new List<string>();            // numbers left as texts, and why
            public bool Changed { get { return LinesToWires > 0 || Numbers > 0 || Ends > 0 || Steps > 0 || WiresBefore != WiresAfter; } }
            public void Add(Result r) { LinesToWires += r.LinesToWires; WiresBefore += r.WiresBefore; WiresAfter += r.WiresAfter; Numbers += r.Numbers; Ends += r.Ends; Steps += r.Steps; Doubts.AddRange(r.Doubts); }
        }

        private const float Tol = 0.06f;
        private static readonly Regex NumberLike = new Regex(@"^(\d{1,4}|\d{0,3}(L\d?|N|U|V|W|PE)\d{0,3}|\d{0,2}[VL][+\-]|0V|24V)$", RegexOptions.CultureInvariant);

        private static readonly Regex Phase = new Regex(@"^[UVW](\d+)$");

        /// <summary>A straight piece: At = its x (vertical) or y, From..To along the other direction.</summary>
        private class Piece
        {
            public bool Vertical;
            public float At, From, To;
            public readonly List<WireEntity> Of = new List<WireEntity>();
            public PointF A { get { return Vertical ? new PointF(At, From) : new PointF(From, At); } }
            public PointF B { get { return Vertical ? new PointF(At, To) : new PointF(To, At); } }
            public bool Has(PointF p) { return Vertical ? Math.Abs(p.X - At) < Tol && p.Y > From - Tol && p.Y < To + Tol : Math.Abs(p.Y - At) < Tol && p.X > From - Tol && p.X < To + Tol; }
            public bool Ends(PointF p) { return Geo.Dist(A, p) < Tol || Geo.Dist(B, p) < Tol; }
        }

        public static Result Run(Page page, bool numbers)
        {
            Result r = new Result { WiresBefore = page.Entities.OfType<WireEntity>().Count() };
            WireText.Keeper texts = new WireText.Keeper(page);
            Boxes(page);
            LinesToWires(page, r);
            ToPins(page, r);
            // wires that may become one: same option, style and colour, no number or cable of their own yet
            foreach (IGrouping<string, WireEntity> g in page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && w.Label == "" && w.Cable == "" && w.Core == "" && w.Rail == "" && Square(w))
                         .GroupBy(w => w.Opt + "|" + w.Style + "|" + w.Color + "|" + w.Width + "|" + w.NoNumber).ToList())
                Rebuild(page, g.ToList());
            foreach (WireEntity w in page.Entities.OfType<WireEntity>().ToList())
                if (page.Entities.Contains(w)) WireEdit.Join(page, w, e => true);
            ToPins(page, r);
            foreach (WireEntity w in page.Entities.OfType<WireEntity>().ToList()) while (Straighten(page, w)) r.Steps++;
            texts.Apply();
            if (numbers) Numbers(page, r);
            r.WiresAfter = page.Entities.OfType<WireEntity>().Count();
            return r;
        }

        /// <summary>Takes a step of about a millimetre out of a wire (it was drawn beside the grid), when nothing else holds on there.</summary>
        private static bool Straighten(Page page, WireEntity w)
        {
            List<PointF> p = w.Points;
            PointF one = p.Count > 0 ? p[0] : PointF.Empty, two = p.Count > 0 ? p[p.Count - 1] : PointF.Empty;       // its own ends stay
            for (int i = 0; i + 1 < p.Count; i++)
            {
                PointF a = p[i], b = p[i + 1];
                float len = Geo.Dist(a, b);
                if (len < 0.05f || len > 1.3f || !Square(w)) continue;
                // the piece behind the step moves in line with the one before it, or the other way round: its far end must be a corner too
                foreach (bool after in new[] { true, false })
                {
                    int j = after ? i + 2 : i - 1, k = after ? i + 1 : i;
                    if (after ? j >= p.Count : j < 0) continue;
                    PointF far = p[j], near = p[k], line = after ? a : b;
                    if (after ? j + 1 >= p.Count : j < 1)
                    {
                        if (Slide(page, w, i, j, k, near, far, line)) return true;
                        continue;
                    }
                    bool upright = Math.Abs(far.X - near.X) < Tol;
                    if (Geo.Dist(far, near) < 1.3f || upright != Math.Abs(a.Y - b.Y) < Tol) continue;
                    Func<PointF, bool> held = q => Geo.Dist(q, one) > Tol && Geo.Dist(q, two) > Tol && (Geo.DistToSegment(q, near, far) < Tol || Geo.DistToSegment(q, a, b) < Tol);
                    if (Pins(page).Any(held) || page.Entities.OfType<WireEntity>().Any(o => o != w && o.Points.Count >= 2 && (held(o.Points[0]) || held(o.Points[o.Points.Count - 1])))) continue;
                    List<PointF> n = new List<PointF>(p);
                    PointF to = upright ? new PointF(line.X, far.Y) : new PointF(far.X, line.Y);
                    // the corner after it must not turn back
                    PointF next = p[after ? j + 1 : j - 1];
                    if ((upright ? (next.X - far.X) * (next.X - to.X) : (next.Y - far.Y) * (next.Y - to.Y)) <= 0) continue;
                    n[j] = to;
                    n[k] = line;
                    List<PointF> done = WireStretch.Normalize(n);
                    if (page.Entities.OfType<WireEntity>().Any(o => o != w && o.Points.Count >= 2 && new[] { o.Points[0], o.Points[o.Points.Count - 1] }.Any(q => Geo.Dist(q, one) > Tol && Geo.Dist(q, two) > Tol && Geo.DistToSegment(q, line, to) < Tol)) || Pins(page).Any(q => Geo.Dist(q, one) > Tol && Geo.DistToSegment(q, line, to) < Tol)) continue;
                    w.Points.Clear();
                    w.Points.AddRange(done);
                    return true;
                }
            }
            return false;
        }

        /// <summary>The same for a wire that ends on another one: its end slides along that wire, so the step is gone.</summary>
        private static bool Slide(Page page, WireEntity w, int i, int j, int k, PointF near, PointF far, PointF line)
        {
            bool upright = Math.Abs(far.X - near.X) < Tol;
            if (Geo.Dist(far, near) < 1.3f || (upright ? Math.Abs(w.Points[i].Y - w.Points[i + 1].Y) : Math.Abs(w.Points[i].X - w.Points[i + 1].X)) > Tol) return false;
            PointF to = upright ? new PointF(line.X, far.Y) : new PointF(far.X, line.Y);
            List<WireEntity> others = page.Entities.OfType<WireEntity>().Where(o => o != w && o.Points.Count >= 2).ToList();
            // only a wire across, running through both places, and nothing else at the end or on the way
            Func<WireEntity, bool> across = o => Enumerable.Range(0, o.Points.Count - 1).Any(n => (upright ? Math.Abs(o.Points[n].Y - o.Points[n + 1].Y) : Math.Abs(o.Points[n].X - o.Points[n + 1].X)) < Tol
                && Geo.DistToSegment(far, o.Points[n], o.Points[n + 1]) < Tol && Geo.DistToSegment(to, o.Points[n], o.Points[n + 1]) < Tol);
            if (others.Count(o => o.Hit(far, Tol)) != 1 || others.Count(o => o.Hit(to, Tol)) != 1 || !others.Any(across)) return false;
            PointF start = w.Points[i], end = w.Points[i + 1];
            if (Pins(page).Any(q => Geo.Dist(q, line) > Tol && (Geo.DistToSegment(q, near, far) < Tol || Geo.DistToSegment(q, line, to) < Tol || Geo.DistToSegment(q, start, end) < Tol))) return false;
            if (others.Any(o => new[] { o.Points[0], o.Points[o.Points.Count - 1] }.Any(q => Geo.Dist(q, line) > Tol && (Geo.DistToSegment(q, near, far) < Tol || Geo.DistToSegment(q, line, to) < Tol)))) return false;
            List<PointF> n2 = new List<PointF>(w.Points);
            n2[j] = to;
            n2[k] = line;
            n2 = WireStretch.Normalize(n2);
            w.Points.Clear();
            w.Points.AddRange(n2);
            return true;
        }

        /// <summary>The pin an open end belongs to: straight on within 3 mm, or up to 5 mm back on the end's own piece (the line runs on
        /// into the symbol). Null when there is none.</summary>
        private static PointF? PinFor(IList<PointF> pts, bool start, List<PointF> pins, float ahead, float back)
        {
            PointF end = start ? pts[0] : pts[pts.Count - 1], prev = start ? pts[1] : pts[pts.Count - 2];
            float len = Geo.Dist(prev, end);
            if (len < 1e-3f) return null;
            float ux = (end.X - prev.X) / len, uy = (end.Y - prev.Y) / len, best = float.MaxValue;
            PointF? found = null;
            foreach (PointF q in pins)
            {
                float t = (q.X - end.X) * ux + (q.Y - end.Y) * uy, off = Math.Abs((q.X - end.X) * uy - (q.Y - end.Y) * ux);
                if (off > Tol || t > ahead || t < -Math.Min(back, len - 0.5f) || Math.Abs(t) >= best) continue;
                best = Math.Abs(t);
                found = q;
            }
            return found;
        }

        /// <summary>Wire ends on nothing with a pin straight on within 6 mm (or 3 mm back): how many, and with move they are taken there.</summary>
        public static int NearPins(Page page, Func<string, string, bool> together, bool move)
        {
            int n = 0;
            List<PointF> open = Drawing.Renderer.OpenEnds(page, e => true);
            if (open.Count == 0) return 0;
            List<SymbolEntity> syms = page.Entities.OfType<SymbolEntity>().ToList();
            foreach (WireEntity w in page.Entities.OfType<WireEntity>().Where(x => x.Points.Count >= 2).ToList())
                foreach (bool start in new[] { true, false })
                {
                    PointF end = start ? w.Points[0] : w.Points[w.Points.Count - 1];
                    if (!open.Any(o => Geo.Dist(o, end) < Tol)) continue;
                    PointF? pin = PinFor(w.Points, start, syms.Where(s => together(s.Opt, w.Opt)).SelectMany(s => s.PinPositions()).ToList(), 6f, 3f);
                    if (pin == null) continue;
                    n++;
                    if (move) w.Points[start ? 0 : w.Points.Count - 1] = pin.Value;
                }
            return n;
        }

        /// <summary>A short piece from a symbol's pin into that symbol, ending on nothing: the symbol draws that part itself.</summary>
        private static bool Stub(Page page, WireEntity w, List<WireEntity> wires)
        {
            PointF a = w.Points[0], b = w.Points[1];
            if (Geo.Dist(a, b) > 8) return false;
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>())
            {
                if (s.Def == null) continue;
                List<PointF> own = s.PinPositions();
                bool atA = own.Any(q => Geo.Dist(q, a) < 0.05f), atB = own.Any(q => Geo.Dist(q, b) < 0.05f);
                if (atA == atB) continue;
                PointF open = atA ? b : a, mid = new PointF((a.X + b.X) / 2, (a.Y + b.Y) / 2);
                if (!RectangleF.Inflate(s.Bounds(), 0.1f, 0.1f).Contains(open) || wires.Any(o => o != w && page.Entities.Contains(o) && o.Hit(open, 0.05f))) continue;
                // the symbol has a line of its own there
                if (s.Def.Graphics.OfType<PolyEntity>().Any(g => { List<PointF> p = g.Points.Select(q => s.ToPage(q.X, q.Y)).ToList(); for (int i = 0; i + 1 < p.Count; i++) if (Geo.DistToSegment(mid, p[i], p[i + 1]) < 0.15f) return true; return false; })) return true;
            }
            return false;
        }

        /// <summary>Wire ends that stop short of their pin, or run past it into the symbol, end on it.</summary>
        private static void ToPins(Page page, Result r)
        {
            List<PointF> pins = Pins(page);
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            foreach (WireEntity w in wires)
            {
                if (w.Points.Count == 2 && Geo.Dist(w.Points[0], w.Points[1]) < 0.6f && w.Label == "" && !pins.Any(q => w.Hit(q, Tol)) && !wires.Any(o => o != w && Touch(o, w))) { page.Entities.Remove(w); continue; }   // a speck
                if (w.Points.Count == 2 && w.Label == "" && Stub(page, w, wires)) { page.Entities.Remove(w); continue; }
                foreach (bool start in new[] { true, false })
                {
                    PointF end = start ? w.Points[0] : w.Points[w.Points.Count - 1];
                    if (pins.Any(q => Geo.Dist(q, end) < 0.05f) || wires.Any(o => o != w && page.Entities.Contains(o) && o.Hit(end, 0.05f))) continue;
                    PointF? pin = PinFor(w.Points, start, pins, 3f, 5f);
                    if (pin == null || Geo.Dist(pin.Value, w.Points[start ? w.Points.Count - 1 : 0]) < 0.5f) continue;
                    w.Points[start ? 0 : w.Points.Count - 1] = pin.Value;
                    r.Ends++;
                }
            }
        }

        /// <summary>A "wire" that is a closed box around something is the drawing of a device: a plain box.</summary>
        private static void Boxes(Page page)
        {
            foreach (WireEntity w in page.Entities.OfType<WireEntity>().ToList())
            {
                if (w.Points.Count < 5 || w.Label != "" || Geo.Dist(w.Points[0], w.Points[w.Points.Count - 1]) > Tol || page.Entities.OfType<SymbolEntity>().Any(s => s.PinPositions().Any(p => w.Hit(p, Tol)))) continue;
                LineEntity l = new LineEntity { Id = w.Id, Opt = w.Opt, Style = w.Style, Width = w.Width, Color = w.Color, Closed = true };
                l.Points.AddRange(w.Points.Take(w.Points.Count - 1));
                page.Entities[page.Entities.IndexOf(w)] = l;
            }
            // a piece drawn once more on the edge of such a box
            List<LineEntity> boxes = page.Entities.OfType<LineEntity>().Where(l => l.Points.Count >= 4 && (l.Closed || Geo.Dist(l.Points[0], l.Points[l.Points.Count - 1]) < Tol)).ToList();
            foreach (WireEntity w in page.Entities.OfType<WireEntity>().Where(x => x.Label == "" && x.Points.Count >= 3).ToList())
                if (boxes.Any(b => w.Points.All(p => b.Hit(p, Tol)) && Enumerable.Range(0, w.Points.Count - 1).All(i => b.Hit(new PointF((w.Points[i].X + w.Points[i + 1].X) / 2, (w.Points[i].Y + w.Points[i + 1].Y) / 2), Tol))))
                    page.Entities.Remove(w);
        }

        /// <summary>How many plain lines of a page are pieces of wires (a trial on a copy; the page is not changed).</summary>
        public static int LoosePieces(Page page)
        {
            if (!page.Entities.Any(e => e is LineEntity && !((LineEntity)e).Closed) || page.Entities.OfType<WireEntity>().Count() < 3) return 0;
            Page copy = new Page { Id = page.Id };
            copy.LoadJson(page.ToJson(), true);
            Result r = new Result();
            Boxes(copy);
            LinesToWires(copy, r);
            return r.LinesToWires;
        }

        private static bool Square(PolyEntity e)
        {
            for (int i = 0; i + 1 < e.Points.Count; i++)
                if (Math.Abs(e.Points[i].X - e.Points[i + 1].X) > Tol && Math.Abs(e.Points[i].Y - e.Points[i + 1].Y) > Tol) return false;
            return true;
        }

        private static List<PointF> Pins(Page page) { return page.Entities.OfType<SymbolEntity>().SelectMany(s => s.PinPositions()).ToList(); }

        // ------------------------------------------------------------ plain lines that are pieces of wires
        private static void LinesToWires(Page page, Result r)
        {
            List<PointF> pins = Pins(page);
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            List<LineEntity> lines = page.Entities.OfType<LineEntity>().Where(l => !l.Closed && !l.Fill && l.Points.Count >= 2 && l.Color == "" && Geo.Dist(l.Points[0], l.Points[l.Points.Count - 1]) > Tol && Square(l) && WireTools.Length(l.Points) > Tol).ToList();
            // a line that ends a little before its pin, or in the symbol behind it, is taken to the pin (on a copy until it is known to be a wire)
            Dictionary<LineEntity, List<PointF>> asDrawn = lines.ToDictionary(l => l, l => l.Points.ToList());
            foreach (LineEntity l in lines)
                foreach (bool start in new[] { true, false })
                {
                    PointF end = start ? l.Points[0] : l.Points[l.Points.Count - 1];
                    if (pins.Any(q => Geo.Dist(q, end) < Tol) || wires.Any(w => w.Hit(end, Tol)) || lines.Any(o => o != l && o.Hit(end, Tol))) continue;
                    PointF? pin = PinFor(l.Points, start, pins, 1f, 5f);
                    if (pin != null) l.Points[start ? 0 : l.Points.Count - 1] = pin.Value;
                }
            // a line with a loose end is a drawing, not a wire: taken out until all that is left holds together
            bool again = true;
            while (again)
            {
                again = false;
                foreach (LineEntity l in lines.ToList())
                {
                    bool held = new[] { l.Points[0], l.Points[l.Points.Count - 1] }.All(p =>
                        pins.Any(q => Geo.Dist(p, q) < Tol) || wires.Any(w => w.Hit(p, Tol)) || lines.Any(o => o != l && o.Hit(p, Tol)));
                    if (!held) { lines.Remove(l); again = true; }
                }
            }
            // what holds together must lead somewhere: to a wire's end or to two pins, and not be a closed box
            List<LineEntity> left = new List<LineEntity>(lines);
            while (left.Count > 0)
            {
                List<LineEntity> group = new List<LineEntity> { left[0] };
                left.RemoveAt(0);
                for (int i = 0; i < group.Count; i++)
                    foreach (LineEntity o in left.Where(o => Touch(group[i], o)).ToList()) { group.Add(o); left.Remove(o); }
                bool atWire = wires.Any(w => group.Any(l => l.Hit(w.Points[0], Tol) || l.Hit(w.Points[w.Points.Count - 1], Tol)));
                int atPins = pins.Count(q => group.Any(l => l.Hit(q, Tol)));
                if (!atWire && atPins < 2 || Boxed(group)) continue;
                foreach (LineEntity l in group)
                {
                    WireEntity w = new WireEntity { Id = l.Id, Opt = l.Opt, Style = l.Style, Width = l.Width };
                    w.Points.AddRange(l.Points);
                    page.Entities[page.Entities.IndexOf(l)] = w;
                    r.LinesToWires++;
                    r.WiresBefore++;
                    asDrawn.Remove(l);
                }
            }
            foreach (KeyValuePair<LineEntity, List<PointF>> l in asDrawn) { l.Key.Points.Clear(); l.Key.Points.AddRange(l.Value); }      // the others stay as they were
        }

        private static bool Touch(PolyEntity a, PolyEntity b)
        {
            return a.Hit(b.Points[0], Tol) || a.Hit(b.Points[b.Points.Count - 1], Tol) || b.Hit(a.Points[0], Tol) || b.Hit(a.Points[a.Points.Count - 1], Tol);
        }

        private static bool Boxed(List<LineEntity> group)
        {
            List<Piece> p = Merge(group.SelectMany(l => Cut(l.Points, null)).ToList(), new List<PointF>());
            HashSet<string> nodes = new HashSet<string>();
            Func<PointF, string> key = q => Math.Round(q.X * 5) + "," + Math.Round(q.Y * 5);
            int edges = 0;
            foreach (Piece x in p)
            {
                List<PointF> on = p.Where(o => o != x).SelectMany(o => new[] { o.A, o.B }).Where(x.Has).Concat(new[] { x.A, x.B }).ToList();
                List<string> k = on.OrderBy(q => x.Vertical ? q.Y : q.X).Select(key).Distinct().ToList();
                foreach (string s in k) nodes.Add(s);
                edges += k.Count - 1;
            }
            return edges >= nodes.Count;                                    // a tree has one edge less than nodes
        }

        // ------------------------------------------------------------ pieces to whole wires
        private static List<Piece> Cut(IList<PointF> pts, WireEntity of)
        {
            List<Piece> list = new List<Piece>();
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                PointF a = pts[i], b = pts[i + 1];
                if (Geo.Dist(a, b) < 1e-3f) continue;
                bool v = Math.Abs(a.X - b.X) <= Math.Abs(a.Y - b.Y);
                Piece p = new Piece { Vertical = v, At = v ? a.X : a.Y, From = v ? Math.Min(a.Y, b.Y) : Math.Min(a.X, b.X), To = v ? Math.Max(a.Y, b.Y) : Math.Max(a.X, b.X) };
                if (of != null) p.Of.Add(of);
                list.Add(p);
            }
            return list;
        }

        /// <summary>Pieces on one line that touch or overlap become one - but not through a pin: there a wire ends.</summary>
        private static List<Piece> Merge(List<Piece> all, List<PointF> pins)
        {
            List<Piece> done = new List<Piece>();
            foreach (Piece p in all.OrderBy(x => x.Vertical).ThenBy(x => Math.Round(x.At, 1)).ThenBy(x => x.From))
            {
                Piece q = done.LastOrDefault(x => x.Vertical == p.Vertical && Math.Abs(x.At - p.At) < Tol && p.From < x.To + Tol && p.From > x.From - Tol);
                if (q != null && p.From > q.To - Tol && pins.Any(k => Geo.Dist(k, q.B) < Tol)) q = null;
                if (q == null) { done.Add(p); continue; }
                q.To = Math.Max(q.To, p.To);
                q.Of.AddRange(p.Of);
            }
            return done;
        }

        private static void Rebuild(Page page, List<WireEntity> wires)
        {
            List<PointF> pins = Pins(page);
            List<WireEntity> others = page.Entities.OfType<WireEntity>().Where(w => !wires.Contains(w) && w.Points.Count >= 2).ToList();
            List<Piece> pieces = Merge(wires.SelectMany(w => Cut(w.Points, w)).ToList(), pins);
            List<PointF> dots = page.Entities.OfType<CircleEntity>().Where(c => c.R < 1.5f).Select(c => new PointF(c.X, c.Y)).ToList();

            // two pieces that meet end to end, with nothing else there, are a corner of one wire
            Dictionary<Piece, List<KeyValuePair<Piece, PointF>>> next = pieces.ToDictionary(p => p, p => new List<KeyValuePair<Piece, PointF>>());
            foreach (Piece p in pieces)
                foreach (PointF end in new[] { p.A, p.B })
                {
                    if (pins.Any(k => Geo.Dist(k, end) < Tol) || dots.Any(k => Geo.Dist(k, end) < 0.3f) || others.Any(w => w.Hit(end, Tol))) continue;
                    List<Piece> there = pieces.Where(o => o != p && o.Has(end)).ToList();
                    if (there.Count == 1 && there[0].Vertical != p.Vertical && there[0].Ends(end)) next[p].Add(new KeyValuePair<Piece, PointF>(there[0], end));
                }

            HashSet<Piece> used = new HashSet<Piece>();
            HashSet<WireEntity> kept = new HashSet<WireEntity>();
            List<WireEntity> made = new List<WireEntity>();
            foreach (Piece start in pieces.OrderBy(p => next[p].Count))
            {
                if (!used.Add(start)) continue;
                List<PointF> pts = new List<PointF>();
                List<WireEntity> from = new List<WireEntity>(start.Of);
                if (next[start].Count == 0) { pts.Add(start.A); pts.Add(start.B); }
                else
                {
                    PointF turn = next[start][0].Value;
                    pts.Add(Geo.Dist(start.A, turn) < Tol ? start.B : start.A);
                    Piece at = start;
                    while (true)
                    {
                        KeyValuePair<Piece, PointF> n = next[at].FirstOrDefault(x => !used.Contains(x.Key));
                        if (n.Key == null) break;
                        used.Add(n.Key);
                        from.AddRange(n.Key.Of);
                        pts.Add(at.Vertical ? new PointF(at.At, n.Key.At) : new PointF(n.Key.At, at.At));       // the exact corner
                        at = n.Key;
                    }
                    PointF last = pts[pts.Count - 1];
                    pts.Add(Geo.Dist(at.A, last) > Geo.Dist(at.B, last) ? at.A : at.B);
                }
                // the first of its wires that is not used yet stays (its id and place in the file), the rest goes
                WireEntity w = from.FirstOrDefault(x => !kept.Contains(x));
                if (w == null)
                {
                    w = (WireEntity)from[0].Clone();
                    w.Id = page.NewId();
                    page.Entities.Add(w);
                    made.Add(w);
                }
                kept.Add(w);
                w.Points.Clear();
                w.Points.AddRange(WireStretch.Normalize(pts));
            }
            foreach (WireEntity w in wires) if (!kept.Contains(w)) page.Entities.Remove(w);
        }

        // ------------------------------------------------------------ texts that are wire numbers
        private static float Gap(RectangleF box, PointF a, PointF b)
        {
            float x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X), y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y);
            float dx = Math.Max(0, Math.Max(box.Left - x1, x0 - box.Right)), dy = Math.Max(0, Math.Max(box.Top - y1, y0 - box.Bottom));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static void Numbers(Page page, Result r)
        {
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            List<List<WireEntity>> nets = WireTools.Nets(wires, (a, b) => a.Opt == "" || b.Opt == "" || a.Opt == b.Opt);
            Dictionary<WireEntity, List<WireEntity>> netOf = new Dictionary<WireEntity, List<WireEntity>>();
            foreach (List<WireEntity> n in nets) foreach (WireEntity w in n) netOf[w] = n;
            List<RectangleF> bodies = page.Entities.OfType<SymbolEntity>().Where(s => s.Def != null).Select(s => s.Bounds()).ToList();

            HashSet<string> all = new HashSet<string>(page.Entities.OfType<TextEntity>().Select(t => (t.Text ?? "").Trim()));
            // nearest text first, so that a number goes to its own wire and not to the neighbour's
            var pairs = new List<KeyValuePair<float, KeyValuePair<TextEntity, WireEntity>>>();
            foreach (TextEntity t in page.Entities.OfType<TextEntity>())
            {
                if (t.Key != "" || !NumberLike.IsMatch((t.Text ?? "").Trim())) continue;
                Match m = Phase.Match(t.Text.Trim());
                if (m.Success && !"UVW".All(c => all.Contains(c + m.Groups[1].Value))) continue;                    // U4 alone is a device, not a motor's wire
                RectangleF box = t.Bounds();
                PointF mid = new PointF(box.Left + box.Width / 2, box.Top + box.Height / 2);
                if (bodies.Any(b => b.Width > 6 && b.Height > 6 && b.Contains(mid) && b.Width * b.Height < 20000 && !Free(page, b, mid))) continue;
                WireEntity best = null;
                float least = 5f;
                foreach (WireEntity w in wires.Where(w => t.Opt == w.Opt || w.Opt == ""))
                    for (int i = 0; i + 1 < w.Points.Count; i++)
                    {
                        PointF a = w.Points[i], b = w.Points[i + 1];
                        if (Geo.Dist(a, b) < 2) continue;
                        bool vertical = Math.Abs(a.X - b.X) < Math.Abs(a.Y - b.Y);
                        float g = Gap(box, a, b) + (vertical || t.Rot == 0 ? 0 : 2);                      // a turned text belongs to an upright wire
                        if (vertical && a.X > mid.X) g -= 1.5f;                             // Kaban's numbers stand at the left of their wire
                        if (g < least) { least = g; best = w; }
                    }
                if (best != null) pairs.Add(new KeyValuePair<float, KeyValuePair<TextEntity, WireEntity>>(least, new KeyValuePair<TextEntity, WireEntity>(t, best)));
            }
            foreach (var p in pairs.OrderBy(x => x.Key))
            {
                TextEntity t = p.Value.Key;
                WireEntity w = p.Value.Value;
                string number = t.Text.Trim(), has = netOf[w].Select(x => x.Label).FirstOrDefault(x => x != "") ?? "";
                if (has != "" && has != number) { r.Doubts.Add(string.Format("{0}: {1} ({2})", page.Id, number, has)); continue; }
                if (w.Label != "") continue;                                                              // the number is written twice at this wire
                w.Label = number;
                w.NoNumber = false;
                w.LabelAt = new TextEntity { X = t.X, Y = t.Y, Size = t.Size, Rot = t.Rot, Align = t.Align, VAlign = t.VAlign };
                page.Entities.Remove(t);
                r.Numbers++;
            }
        }

        /// <summary>Whether a point in a symbol's outer box is beside its lines (a breaker's box is much larger than what is drawn).</summary>
        private static bool Free(Page page, RectangleF box, PointF p)
        {
            SymbolEntity s = page.Entities.OfType<SymbolEntity>().FirstOrDefault(x => x.Def != null && x.Bounds() == box);
            return s == null || !s.Def.Graphics.Any(g => { RectangleF b = g.Bounds(); return (g is RectEntity || g is CircleEntity || g is PolyEntity && ((PolyEntity)g).IsClosed) && Geo.BoundsOf(new[] { s.ToPage(b.Left, b.Top), s.ToPage(b.Right, b.Bottom) }).Contains(p); });
        }
    }
}
