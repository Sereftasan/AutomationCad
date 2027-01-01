using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace AutomationCad.Core
{
    /// <summary>What a retired component is replaced by: the new component, how it is turned against the old one, and which of its pins each old pin becomes.</summary>
    public class Replacement
    {
        public string Symbol = "";
        public int Rot;
        public bool Mirror;
        public bool Exact;                      // stands exactly at dx, dy; otherwise where most of its wires need not move
        public float Dx, Dy;                    // where the new origin stands, in the old component's own directions
        public string Terminals = "";           // the terminal numbers the old one had, where they are others
        public List<int> Pins = new List<int>();    // for each old pin the number of the new one, -1: none
        public Dictionary<string, string> Fields = new Dictionary<string, string>();   // texts that got another name
        public Dictionary<string, string> Set = new Dictionary<string, string>();      // texts of the new one that the old one did not have

        /// <summary>Whether two connection points of the old component are one terminal of the present one.</summary>
        public bool Same(int a, int b) { return a != b && a >= 0 && b >= 0 && a < Pins.Count && b < Pins.Count && Pins[a] >= 0 && Pins[a] == Pins[b]; }

        /// <summary>Connection points that the old drawing shows but did not have as such (converted components).</summary>
        public List<PointF> AddPins = new List<PointF>();
        /// <summary>Lines of the old drawing that run on beyond a connection point and stood for a wire: they become wires (from, to).</summary>
        public List<PointF[]> Leads = new List<PointF[]>();

        private static float N(List<object> a, int i) { return a != null && i < a.Count && a[i] is double ? (float)(double)a[i] : 0; }

        public static Replacement FromJson(JsonObject o)
        {
            if (o == null || o.Str("symbol") == "") return null;
            Replacement r = new Replacement { Symbol = o.Str("symbol"), Rot = (int)o.Num("rot"), Mirror = o.Bool("mirror"), Exact = o.Bool("exact"), Terminals = o.Str("terminals"), Dx = o.F("dx"), Dy = o.F("dy") };
            foreach (object x in o.Arr("pins") ?? new List<object>()) r.Pins.Add(x is double ? (int)(double)x : -1);
            foreach (List<object> x in (o.Arr("addPins") ?? new List<object>()).OfType<List<object>>()) r.AddPins.Add(new PointF(N(x, 0), N(x, 1)));
            foreach (List<object> x in (o.Arr("leads") ?? new List<object>()).OfType<List<object>>()) r.Leads.Add(new[] { new PointF(N(x, 0), N(x, 1)), new PointF(N(x, 2), N(x, 3)) });
            JsonObject f = o.Obj("fields");
            if (f != null) foreach (string k in f.Keys) r.Fields[k] = f.Str(k);
            f = o.Obj("set");
            if (f != null) foreach (string k in f.Keys) r.Set[k] = f.Str(k);
            return r;
        }

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["symbol"] = Symbol;
            o.SetIf("rot", Rot, 0);
            o.SetIf("mirror", Mirror);
            o.SetIf("exact", Exact);
            o.SetIf("terminals", Terminals);
            o.SetIf("dx", Dx, 0);
            o.SetIf("dy", Dy, 0);
            o["pins"] = Pins.Select(i => (object)(double)i).ToList();
            if (AddPins.Count > 0) o["addPins"] = AddPins.Select(p => (object)new List<object> { (double)p.X, (double)p.Y }).ToList();
            if (Leads.Count > 0) o["leads"] = Leads.Select(l => (object)new List<object> { (double)l[0].X, (double)l[0].Y, (double)l[1].X, (double)l[1].Y }).ToList();
            if (Fields.Count > 0) { JsonObject f = new JsonObject(); foreach (var kv in Fields) f[kv.Key] = kv.Value; o["fields"] = f; }
            if (Set.Count > 0) { JsonObject f = new JsonObject(); foreach (var kv in Set) f[kv.Key] = kv.Value; o["set"] = f; }
            return o;
        }
    }

    /// <summary>One old component of a project and what takes its place.</summary>
    public class OldUse
    {
        public SymbolDef Old, New;
        public readonly List<KeyValuePair<Page, SymbolEntity>> At = new List<KeyValuePair<Page, SymbolEntity>>();
        /// <summary>Of these places: the ones whose wires had to follow, and the ones that were left as they are.</summary>
        public int WiresMoved, Left;
    }

    /// <summary>
    /// Brings a drawing to the library's present components. A retired component (library\symbols_old) keeps being drawn as it was
    /// until this puts the present one in its place: turned so that it fits, with the wires led to its pins. What is connected
    /// with what is compared before and after each one; where it would not stay the same, the old one stays.
    /// </summary>
    public static class SymbolUpdate
    {
        private const float Tol = 0.05f;

        private static bool Near(PointF a, PointF b) { return Math.Abs(a.X - b.X) < Tol && Math.Abs(a.Y - b.Y) < Tol; }
        private static PointF First(WireEntity w) { return w.Points[0]; }
        private static PointF Last(WireEntity w) { return w.Points[w.Points.Count - 1]; }

        // ------------------------------------------------------------ finding them
        /// <summary>The old components of a project that have a successor.</summary>
        public static List<OldUse> Find(Project p)
        {
            Dictionary<string, OldUse> d = new Dictionary<string, OldUse>(StringComparer.OrdinalIgnoreCase);
            if (p != null)
                foreach (Page pg in p.Pages.Where(x => x.LoadError == null && x.Generated == ""))
                    foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>())
                    {
                        SymbolDef old = s.Def, now = old == null || old.ReplacedBy == null ? null : App.Lib.FindSymbol(old.ReplacedBy.Symbol);
                        if (now == null || now.Retired) continue;
                        OldUse u;
                        if (!d.TryGetValue(old.Id, out u)) d[old.Id] = u = new OldUse { Old = old, New = now };
                        u.At.Add(new KeyValuePair<Page, SymbolEntity>(pg, s));
                    }
            return d.Values.OrderBy(u => u.New.Category).ThenBy(u => u.New.Id).ThenBy(u => u.Old.Id).ToList();
        }

        /// <summary>
        /// A component whose pins were moved (it has a "rev") keeps its earlier drawing as id@1, id@2 ... A place in a page whose wires
        /// end on the earlier pins, not on the present ones, was drawn with that one: it keeps it.
        /// </summary>
        public static void KeepEarlier(Page page)
        {
            List<WireEntity> wires = null;
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>())
            {
                SymbolDef now = s.Def;
                if (now == null || now.Rev < 2) continue;
                if (wires == null) wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
                Func<PointF, bool> wired = q => wires.Any(w => Near(First(w), q) || Near(Last(w), q));
                int best = s.PinPositions().Count(wired);
                SymbolDef pick = null;
                for (int n = now.Rev - 1; n >= 1; n--)
                {
                    SymbolDef old = App.Lib.FindSymbol(now.Id + "@" + n);
                    if (old == null) continue;
                    int hits = old.Pins.Select(x => s.ToPage(x.X, x.Y)).Count(wired);
                    if (hits > best) { best = hits; pick = old; }
                }
                if (pick != null) s.Symbol = pick.Id;
            }
        }

        // ------------------------------------------------------------ putting the present ones in
        /// <summary>Replaces the given ones (null: all). Returns what was done for each old component.</summary>
        public static List<OldUse> Apply(Project p, ICollection<string> only = null)
        {
            List<OldUse> all = Find(p).Where(u => only == null || only.Contains(u.Old.Id)).ToList();
            foreach (OldUse u in all)
                foreach (var at in u.At)
                {
                    bool moved;
                    if (!Replace(at.Key, at.Value, u.New, out moved)) { u.Left++; continue; }
                    if (moved) u.WiresMoved++;
                    at.Key.Modified = true;
                }
            if (all.Any(u => u.At.Count > u.Left)) p.Modified = true;
            return all;
        }

        /// <summary>Puts the present component in the place of one old one. false: it was left as it is.</summary>
        public static bool Replace(Page page, SymbolEntity s, SymbolDef now, out bool wiresMoved)
        {
            wiresMoved = false;
            SymbolDef old = s.Def;
            Replacement r = old == null ? null : old.ReplacedBy;
            if (r == null || r.Pins.Count != old.Pins.Count) return false;

            State before = new State(page);
            AddLeads(page, s, r);
            List<PointF> was = s.PinPositions();
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            List<SymbolEntity> others = page.Entities.OfType<SymbolEntity>().Where(x => x != s && x.Def != null).ToList();
            List<PointF> otherPins = others.SelectMany(x => x.PinPositions()).ToList();
            List<int> used = Enumerable.Range(0, was.Count).Where(i => wires.Any(w => Near(First(w), was[i]) || Near(Last(w), was[i])) || otherPins.Any(q => Near(q, was[i]))).ToList();
            if (used.Any(i => r.Pins[i] < 0 || r.Pins[i] >= now.Pins.Count)) { before.Restore(page); return false; }       // a pin in use that the new one does not have

            string links = Links(page, s, i => r.Pins[i]);
            int open = OpenEnds(page);

            // the new one, turned as the old one was
            PointF o = s.ToPage(r.Dx, r.Dy);
            PointF ax = Turn(Turn(new PointF(1, 0), r.Mirror, r.Rot), s.Mirror, s.Rot), ay = Turn(Turn(new PointF(0, 1), r.Mirror, r.Rot), s.Mirror, s.Rot);
            bool mirror = ax.X * ay.Y - ax.Y * ay.X < 0;
            int rot = new[] { 0, 90, 180, 270 }.First(a => { PointF t = Turn(new PointF(0, 1), mirror, a); return Math.Abs(t.X - ay.X) < 0.01f && Math.Abs(t.Y - ay.Y) < 0.01f; });
            PointF at = new PointF(s.X, s.Y);
            s.Symbol = now.Id; s.X = o.X; s.Y = o.Y; s.Rot = rot; s.Mirror = mirror;

            // where most of the pins in use meet the old ones
            List<PointF> now0 = s.PinPositions();
            if (used.Count > 0 && !r.Exact)
            {
                var shift = used.Select(i => new PointF((float)Math.Round(was[i].X - now0[r.Pins[i]].X, 2), (float)Math.Round(was[i].Y - now0[r.Pins[i]].Y, 2)))
                                .GroupBy(d => d).OrderByDescending(g => g.Count()).ThenBy(g => Math.Abs(g.Key.X) + Math.Abs(g.Key.Y)).First().Key;
                s.X = (float)Math.Round(s.X + shift.X, 3); s.Y = (float)Math.Round(s.Y + shift.Y, 3);
            }
            if (s.TagAt != null) s.TagAt = new PointF(s.TagAt.Value.X + at.X - s.X, s.TagAt.Value.Y + at.Y - s.Y);
            if (r.Terminals != "" && string.IsNullOrEmpty(s.Terminals)) s.Terminals = r.Terminals;
            // the colours go with their connection points
            List<string> cores = s.Colors.ToList();
            s.Colors.Clear();
            for (int i = 0; i < cores.Count && i < r.Pins.Count; i++) if (r.Pins[i] >= 0 && !string.IsNullOrEmpty(cores[i])) s.SetColor(r.Pins[i], cores[i]);
            List<int> free = Enumerable.Range(0, r.Pins.Count).Where(i => r.Pins[i] >= 0 && s.IsLeftOpen(i)).Select(i => r.Pins[i]).ToList();
            s.LeftOpen = "";
            foreach (int i in free) s.SetLeftOpen(i, true);
            foreach (var kv in r.Set) if (s.FieldText(kv.Key) == null) s.SetField(kv.Key, kv.Value, "");
            foreach (TextEntity f in s.Fields) { string n; if (r.Fields.TryGetValue(f.Field, out n)) f.Field = n; }

            List<PointF> pins = s.PinPositions();
            List<KeyValuePair<PointF, PointF>> ways = used.Select(i => new KeyValuePair<PointF, PointF>(was[i], pins[r.Pins[i]])).Where(x => !Near(x.Key, x.Value)).ToList();
            wiresMoved = ways.Count > 0;
            State placed = new State(page);
            foreach (int way in new[] { 0, 1, 2 })
            {
                if (Lead(page, s, ways, way) && Links(page, s, i => i) == links && OpenEnds(page) <= open && !Overlap(page)) return true;
                placed.Restore(page);
            }
            before.Restore(page);
            wiresMoved = false;
            return false;
        }

        /// <summary>The drawn lines beyond the old part's pins become wires, as far as no wire lies there yet.</summary>
        private static void AddLeads(Page page, SymbolEntity s, Replacement r)
        {
            foreach (PointF[] l in r.Leads)
            {
                PointF a = s.ToPage(l[0].X, l[0].Y), b = s.ToPage(l[1].X, l[1].Y);
                for (int turn = 0; turn < 10; turn++)
                {
                    // what a wire covers already from this end
                    PointF? next = null;
                    foreach (WireEntity w in page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2))
                        for (int i = 0; i + 1 < w.Points.Count; i++)
                        {
                            PointF c = w.Points[i], d = w.Points[i + 1];
                            if (Near(d, a)) { PointF x = c; c = d; d = x; }
                            if (!Near(c, a)) continue;
                            float cross = (d.X - a.X) * (b.Y - a.Y) - (d.Y - a.Y) * (b.X - a.X), dot = (d.X - a.X) * (b.X - a.X) + (d.Y - a.Y) * (b.Y - a.Y);
                            if (Math.Abs(cross) < 0.5f && dot > 0) next = d;
                        }
                    if (next == null) break;
                    if (Geo.Dist(a, next.Value) >= Geo.Dist(a, b) - 0.1f) { a = b; break; }
                    a = next.Value;
                }
                if (Geo.Dist(a, b) < 0.4f) continue;
                // it ends at each part on its way
                List<PointF> stops = page.Entities.OfType<SymbolEntity>().Where(x => x != s).SelectMany(x => x.PinPositions())
                    .Concat(page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).SelectMany(w => new[] { First(w), Last(w) }))
                    .Where(q => !Near(q, a) && !Near(q, b) && Geo.DistToSegment(q, a, b) < Tol).OrderBy(q => Geo.Dist(a, q)).ToList();
                if (stops.Count > 0) b = stops[0];          // beyond it stands what belongs to the next part
                WireEntity n = new WireEntity { Opt = s.Opt, NoNumber = true, Id = page.NewId() };
                n.Points.Add(a);
                n.Points.Add(b);
                page.Entities.Add(n);
            }
        }

        private static PointF Turn(PointF p, bool mirror, int rot) { return Geo.Rotate(mirror ? -p.X : p.X, p.Y, rot); }

        // ------------------------------------------------------------ the wires follow
        private static bool Lead(Page page, SymbolEntity s, List<KeyValuePair<PointF, PointF>> ways, int how)
        {
            // 0: whole lines move along; 1: they bend, the outer ones first; 2: they bend, the inner ones first and further away
            bool slide = how == 0;
            Func<KeyValuePair<PointF, PointF>, float> far = x => Math.Abs(x.Value.X - x.Key.X) + Math.Abs(x.Value.Y - x.Key.Y);
            foreach (var way in how == 2 ? ways.OrderBy(far) : ways.OrderByDescending(far))
            {
                float first = how < 2 ? 2.5f : 2.5f * (1 + ways.Count(x => far(x) > far(way) + 0.01f && (Math.Abs(x.Key.Y - way.Key.Y) < 0.1f || Math.Abs(x.Key.X - way.Key.X) < 0.1f)));
                PointF from = way.Key, to = way.Value;
                List<WireEntity> here = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && (Near(First(w), from) || Near(Last(w), from))).ToList();
                bool shared = page.Entities.OfType<SymbolEntity>().Any(x => x != s && x.PinPositions().Any(q => Near(q, from)));
                if (shared || here.Count != 1)
                {
                    // something else is connected at the same point: it stays, and a new piece of wire leads to the pin
                    WireEntity piece = new WireEntity { Opt = s.Opt, NoNumber = true };
                    piece.Points.Add(from);
                    if (Math.Abs(from.X - to.X) > 0.01f && Math.Abs(from.Y - to.Y) > 0.01f) piece.Points.Add(new PointF(to.X, from.Y));
                    piece.Points.Add(to);
                    if (here.Count > 0) { piece.Style = here[0].Style; piece.Color = here[0].Color; }
                    piece.Id = page.NewId();
                    page.Entities.Add(piece);
                    continue;
                }
                WireEntity wire = here[0];
                bool start = Near(First(wire), from);
                List<PointF> pts = new List<PointF>(wire.Points);
                if (!start) pts.Reverse();
                bool upright = Math.Abs(pts[0].X - pts[1].X) < 0.01f, flat = Math.Abs(pts[0].Y - pts[1].Y) < 0.01f;
                float side = upright ? to.X - from.X : to.Y - from.Y;
                if (!upright && !flat || Math.Abs(side) < 0.01f) pts[0] = to;
                else if (Straight(s, from, to)) pts.Insert(0, to);          // the pin only lies further back: straight on to it
                else
                {
                    Plan plan = new Plan(page, s);
                    if (slide && plan.Run(wire, start, upright, side))
                    {
                        plan.Do();
                        pts = new List<PointF>(wire.Points);
                        if (!start) pts.Reverse();
                        pts[0] = to;
                    }
                    else if (!Bend(page, wire, pts, to, upright, first)) return false;
                }
                pts = WireStretch.Normalize(pts);
                if (!start) pts.Reverse();
                wire.Points.Clear();
                wire.Points.AddRange(pts);
            }
            return true;
        }

        private static bool Straight(SymbolEntity s, PointF from, PointF to)
        {
            if (Geo.Dist(from, to) < 2 || Math.Abs(from.X - to.X) > 0.01f && Math.Abs(from.Y - to.Y) > 0.01f) return false;
            RectangleF b = s.Bounds();
            PointF mid = new PointF((from.X + to.X) / 2, (from.Y + to.Y) / 2);
            return !RectangleF.Inflate(b, 0.5f, 0.5f).Contains(mid) && !s.PinPositions().Any(q => !Near(q, to) && Geo.DistToSegment(q, from, to) < 0.5f);
        }

        /// <summary>A short step beside the pin, at a height where it lies on no other wire.</summary>
        private static bool Bend(Page page, WireEntity wire, List<PointF> pts, PointF to, bool upright, float first)
        {
            PointF next = pts[1];
            float way = upright ? next.Y - to.Y : next.X - to.X, dir = Math.Sign(way);
            List<WireEntity> others = page.Entities.OfType<WireEntity>().Where(w => w != wire && w.Points.Count >= 2).ToList();
            for (float d = first; d < Math.Abs(way) - 0.5f || d <= first; d += 2.5f)
            {
                PointF a = upright ? new PointF(to.X, to.Y + dir * d) : new PointF(to.X + dir * d, to.Y), b = upright ? new PointF(next.X, a.Y) : new PointF(a.X, next.Y);
                if (others.Any(w => Lies(w, to, a) || Lies(w, a, b) || w.Hit(a, 0.3f) || w.Hit(b, 0.3f) || w.Points.Any(q => Geo.DistToSegment(q, to, a) < 0.3f && !Near(q, to) || Geo.DistToSegment(q, a, b) < 0.3f))) continue;
                pts.RemoveAt(0);
                pts.InsertRange(0, new[] { to, a, b });
                return true;
            }
            return false;
        }

        /// <summary>Whether a wire runs along the line a - b for more than a point.</summary>
        private static bool Lies(WireEntity w, PointF a, PointF b)
        {
            bool up = Math.Abs(a.X - b.X) < 0.01f;
            for (int i = 0; i + 1 < w.Points.Count; i++)
            {
                PointF c = w.Points[i], d = w.Points[i + 1];
                if (up && Math.Abs(c.X - d.X) < 0.01f && Math.Abs(c.X - a.X) < 0.4f && Math.Min(Math.Max(c.Y, d.Y), Math.Max(a.Y, b.Y)) - Math.Max(Math.Min(c.Y, d.Y), Math.Min(a.Y, b.Y)) > 0.3f) return true;
                if (!up && Math.Abs(c.Y - d.Y) < 0.01f && Math.Abs(c.Y - a.Y) < 0.4f && Math.Min(Math.Max(c.X, d.X), Math.Max(a.X, b.X)) - Math.Max(Math.Min(c.X, d.X), Math.Min(a.X, b.X)) > 0.3f) return true;
            }
            return false;
        }

        /// <summary>
        /// Moves a straight line sideways together with what hangs on it: the small parts in it (terminals, contacts, arrows) and the
        /// lines beyond them, up to a line across, along which the end slides.
        /// </summary>
        private class Plan
        {
            private readonly Page page;
            private readonly SymbolEntity self;
            private readonly List<WireEntity> wires;
            private readonly List<SymbolEntity> parts;
            private readonly Dictionary<WireEntity, List<PointF>> newPoints = new Dictionary<WireEntity, List<PointF>>();
            private readonly Dictionary<SymbolEntity, PointF> newPlaces = new Dictionary<SymbolEntity, PointF>();
            private readonly HashSet<string> done = new HashSet<string>();
            private bool up;
            private float by;

            public Plan(Page page, SymbolEntity self)
            {
                this.page = page; this.self = self;
                wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
                parts = page.Entities.OfType<SymbolEntity>().Where(x => x != self && x.Def != null).ToList();
            }

            private PointF Shift(PointF p) { return up ? new PointF(p.X + by, p.Y) : new PointF(p.X, p.Y + by); }
            private bool Along(PointF a, PointF b) { return up ? Math.Abs(a.X - b.X) < 0.01f : Math.Abs(a.Y - b.Y) < 0.01f; }
            private bool Across(PointF a, PointF b) { return up ? Math.Abs(a.Y - b.Y) < 0.01f : Math.Abs(a.X - b.X) < 0.01f; }
            private List<PointF> Of(WireEntity w) { List<PointF> l; if (!newPoints.TryGetValue(w, out l)) newPoints[w] = l = new List<PointF>(w.Points); return l; }

            public bool Run(WireEntity w, bool fromStart, bool upright, float d) { up = upright; by = d; return Line(w, fromStart, 0); }

            private bool Line(WireEntity w, bool fromStart, int depth)
            {
                if (depth > 12) return false;
                if (!done.Add(wires.IndexOf(w) + (fromStart ? "a" : "b"))) return true;
                int n = w.Points.Count, i = fromStart ? 0 : n - 1, step = fromStart ? 1 : -1, k = i;
                while (k + step >= 0 && k + step < n && Along(w.Points[k], w.Points[k + step])) k += step;
                if (k == i) return false;
                List<PointF> pts = Of(w);
                for (int j = i; ; j += step) { pts[j] = Shift(w.Points[j]); if (j == k) break; }
                PointF a = w.Points[i], b = w.Points[k];
                bool whole = k + step < 0 || k + step >= n;
                if (whole) done.Add(wires.IndexOf(w) + (fromStart ? "b" : "a"));
                // lines that branch off between its ends
                foreach (WireEntity o in wires)
                {
                    if (o == w) continue;
                    foreach (bool s in new[] { true, false })
                    {
                        PointF e = s ? First(o) : Last(o);
                        if (Near(e, a) || Near(e, b) && whole || Geo.DistToSegment(e, a, b) > Tol) continue;
                        if (!End(o, s, depth)) return false;
                    }
                }
                foreach (SymbolEntity x in parts)
                    if (x.PinPositions().Any(q => !Near(q, a) && !(Near(q, b) && whole) && Geo.DistToSegment(q, a, b) < Tol)) return false;
                // a plain drawn line goes on from its open end: it stays there and bends instead
                if (whole && page.Entities.OfType<LineEntity>().Any(l => l.Hit(b, Tol))) return false;
                return !whole || Beyond(w, b, depth);
            }

            /// <summary>The end of another wire moves along: it gets longer or shorter, or its whole line moves too.</summary>
            private bool End(WireEntity o, bool atStart, int depth)
            {
                PointF e = atStart ? First(o) : Last(o), next = atStart ? o.Points[1] : o.Points[o.Points.Count - 2];
                if (Along(e, next)) return Line(o, atStart, depth + 1);
                if (!Across(e, next)) return false;
                float before = up ? next.X - e.X : next.Y - e.Y, after = before - by;
                if (before * after <= 0 || Math.Abs(after) < 0.5f) return false;
                List<PointF> pts = Of(o);
                pts[atStart ? 0 : pts.Count - 1] = Shift(e);
                return true;
            }

            private bool Beyond(object me, PointF at, int depth)
            {
                foreach (WireEntity o in wires)
                {
                    if (o == me || !o.Hit(at, Tol)) continue;
                    bool s = Near(First(o), at), l = Near(Last(o), at);
                    if (s || l) { if (!End(o, s, depth)) return false; continue; }
                    PointF to = Shift(at);
                    bool slides = false;
                    for (int i = 0; i + 1 < o.Points.Count; i++)
                        if (Across(o.Points[i], o.Points[i + 1]) && Geo.DistToSegment(at, o.Points[i], o.Points[i + 1]) < Tol && Geo.DistToSegment(to, o.Points[i], o.Points[i + 1]) < Tol) slides = true;
                    if (!slides) return false;
                }
                foreach (SymbolEntity x in parts)
                    if (x != me && x.PinPositions().Any(q => Near(q, at)) && !Part(x, at, depth)) return false;
                return !self.PinPositions().Any(q => Near(q, at)) || me is SymbolEntity;
            }

            private bool Part(SymbolEntity x, PointF from, int depth)
            {
                if (newPlaces.ContainsKey(x)) return true;
                RectangleF b = x.Bounds();
                if (x.Def.Pins.Count > 3 || Math.Max(b.Width, b.Height) > 32) return false;         // a device: the line bends instead
                newPlaces[x] = Shift(new PointF(x.X, x.Y));
                foreach (PointF q in x.PinPositions())
                {
                    if (Near(q, from)) continue;
                    foreach (WireEntity o in wires.Where(w => Near(First(w), q) || Near(Last(w), q))) if (!End(o, Near(First(o), q), depth)) return false;
                    foreach (SymbolEntity y in parts.Where(y => y != x && y.PinPositions().Any(z => Near(z, q)))) if (!Part(y, q, depth + 1)) return false;
                }
                return true;
            }

            public void Do()
            {
                foreach (var kv in newPoints) { kv.Key.Points.Clear(); kv.Key.Points.AddRange(kv.Value); }
                foreach (var kv in newPlaces) { kv.Key.X = kv.Value.X; kv.Key.Y = kv.Value.Y; }
            }
        }

        // ------------------------------------------------------------ is it still the same circuit?
        /// <summary>What is connected with what on a page, as a text: the pins of each group of wires. The pins of one component can be given other numbers.</summary>
        public static string Links(Page page, SymbolEntity mapped = null, Func<int, int> map = null)
        {
            List<SymbolEntity> syms = page.Entities.OfType<SymbolEntity>().Where(x => x.Def != null).ToList();
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            List<KeyValuePair<PointF, string>> pins = new List<KeyValuePair<PointF, string>>();
            for (int i = 0; i < syms.Count; i++)
            {
                List<PointF> q = syms[i].PinPositions();
                for (int k = 0; k < q.Count; k++) pins.Add(new KeyValuePair<PointF, string>(q[k], syms[i].Id + "#" + i + ":" + (syms[i] == mapped ? map(k) : k)));
            }
            Dictionary<string, string> parent = new Dictionary<string, string>();
            Func<string, string> find = null;
            find = x => { string y; if (!parent.TryGetValue(x, out y)) { parent[x] = x; return x; } return y == x ? x : (parent[x] = find(y)); };
            int n = 0;
            foreach (List<WireEntity> net in WireTools.Nets(wires))
            {
                string me = "w" + n++;
                foreach (WireEntity w in net)
                    foreach (PointF e in new[] { First(w), Last(w) })
                        foreach (var p in pins) if (Near(p.Key, e)) parent[find(p.Value)] = find(me);
            }
            foreach (var g in pins.GroupBy(p => new PointF((float)Math.Round(p.Key.X, 1), (float)Math.Round(p.Key.Y, 1))).Where(g => g.Count() > 1))
                foreach (var p in g.Skip(1)) parent[find(p.Value)] = find(g.First().Value);
            return string.Join("\n", pins.Select(p => p.Value).Distinct().Where(x => parent.ContainsKey(x)).GroupBy(find).Where(g => g.Count() > 1)
                .Select(g => string.Join(" ", g.OrderBy(x => x, StringComparer.Ordinal))).OrderBy(x => x, StringComparer.Ordinal));
        }

        private static int OpenEnds(Page page)
        {
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            List<PointF> pins = page.Entities.OfType<SymbolEntity>().SelectMany(s => s.PinPositions()).ToList();
            return wires.Sum(w => new[] { First(w), Last(w) }.Count(e => !pins.Any(q => Near(q, e)) && !wires.Any(o => o != w && o.Hit(e, Tol))));
        }

        /// <summary>Two wires that are not connected lie on each other: that would look like one.</summary>
        private static bool Overlap(Page page)
        {
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            for (int i = 0; i < wires.Count; i++)
                for (int j = 0; j < wires.Count; j++)
                {
                    if (i == j || wires[i].Opt != wires[j].Opt) continue;
                    for (int k = 0; k + 1 < wires[i].Points.Count; k++) if (Lies(wires[j], wires[i].Points[k], wires[i].Points[k + 1])) { if (!known.Contains(Key(wires[i], wires[j]))) return true; break; }
                }
            return false;
        }

        [ThreadStatic] private static HashSet<string> known;
        private static string Key(WireEntity a, WireEntity b) { return string.CompareOrdinal(a.Id, b.Id) < 0 ? a.Id + "|" + b.Id : b.Id + "|" + a.Id; }

        /// <summary>The page's parts as they were, to go back to.</summary>
        private class State
        {
            private readonly List<Entity> entities;
            private readonly Dictionary<WireEntity, List<PointF>> points;
            private readonly Dictionary<SymbolEntity, SymbolEntity> symbols;
            private readonly Dictionary<TextEntity, string> fields;
            private readonly Dictionary<SymbolEntity, List<string>> colors;
            private readonly Dictionary<SymbolEntity, List<TextEntity>> lists;

            public State(Page page)
            {
                entities = page.Entities.ToList();
                points = page.Entities.OfType<WireEntity>().ToDictionary(w => w, w => new List<PointF>(w.Points));
                symbols = page.Entities.OfType<SymbolEntity>().ToDictionary(s => s, s => new SymbolEntity { Symbol = s.Symbol, X = s.X, Y = s.Y, Rot = s.Rot, Mirror = s.Mirror, TagAt = s.TagAt, Terminals = s.Terminals, LeftOpen = s.LeftOpen });
                colors = page.Entities.OfType<SymbolEntity>().ToDictionary(s => s, s => s.Colors.ToList());
                fields = page.Entities.OfType<SymbolEntity>().SelectMany(s => s.Fields).ToDictionary(f => f, f => f.Field);
                lists = page.Entities.OfType<SymbolEntity>().ToDictionary(s => s, s => s.Fields.ToList());
                // wires that lay on each other before are no new mistake
                known = new HashSet<string>();
                List<WireEntity> l = points.Keys.ToList();
                for (int i = 0; i < l.Count; i++) for (int j = 0; j < l.Count; j++)
                    if (i != j && l[i].Points.Count >= 2 && l[j].Points.Count >= 2) for (int k = 0; k + 1 < l[i].Points.Count; k++) if (Lies(l[j], l[i].Points[k], l[i].Points[k + 1])) { known.Add(Key(l[i], l[j])); break; }
            }

            public void Restore(Page page)
            {
                page.Entities.Clear();
                page.Entities.AddRange(entities);
                foreach (var kv in points) { kv.Key.Points.Clear(); kv.Key.Points.AddRange(kv.Value); }
                foreach (var kv in symbols) { SymbolEntity s = kv.Key, v = kv.Value; s.Symbol = v.Symbol; s.X = v.X; s.Y = v.Y; s.Rot = v.Rot; s.Mirror = v.Mirror; s.TagAt = v.TagAt; s.Terminals = v.Terminals; s.LeftOpen = v.LeftOpen; }
                foreach (var kv in colors) { kv.Key.Colors.Clear(); kv.Key.Colors.AddRange(kv.Value); }
                foreach (var kv in lists) { kv.Key.Fields.Clear(); kv.Key.Fields.AddRange(kv.Value); }
                foreach (var kv in fields) kv.Key.Field = kv.Value;
            }
        }
    }

    /// <summary>
    /// Changes of a library component. Where connection points move or go, the earlier drawing stays in library\symbols_old as
    /// id@1, id@2 ..., so drawings made with it look as they did (SymbolUpdate.KeepEarlier) until they are brought up to date.
    /// </summary>
    public static class ComponentStore
    {
        public const string PinId = "_connection_point";

        private static string FileFor(Library lib, SymbolDef d, string id)
        {
            string folder = d != null && d.ProjectFolder != "" ? d.ProjectFolder : lib.OldSymbolsFolder;
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, id + ".json");
        }

        /// <summary>Which of the changed component's pins each earlier pin is now; -1: it is gone.</summary>
        public static bool PinsStay(SymbolDef old, SymbolDraft now, IList<int> map)
        {
            for (int i = 0; i < old.Pins.Count; i++)
                if (map[i] < 0 || Math.Abs(now.Pins[map[i]].X - old.Pins[i].X) > 0.01f || Math.Abs(now.Pins[map[i]].Y - old.Pins[i].Y) > 0.01f) return false;
            return true;
        }

        /// <summary>Writes the changed component. Returns the id under which the earlier drawing stays, "" where none was needed.</summary>
        public static string Save(Library lib, SymbolDef old, SymbolDraft now, IList<int> map, string lang)
        {
            string kept = "";
            if (!PinsStay(old, now, map))
            {
                kept = old.Id + "@" + old.Rev;
                JsonObject o = Json.ParseObject(File.ReadAllText(old.FilePath, Encoding.UTF8));
                o["id"] = kept;
                o.Remove("rev");
                o["replacedBy"] = new Replacement { Symbol = old.Id, Pins = map.ToList() }.ToJson();
                App.WriteText(FileFor(lib, old, kept), Json.Write(o));
                now.Rev = old.Rev + 1;
            }
            if (kept != "" || map.Where((m, i) => m != i).Any())
            {
                // what was replaced by this one before leads to the new numbers of its pins
                lib.RemapConverted(old.Id, map);
                foreach (SymbolDef d in lib.Symbols.Values.Where(d => !d.Converted && d.ReplacedBy != null && string.Equals(d.ReplacedBy.Symbol, old.Id, StringComparison.OrdinalIgnoreCase) && File.Exists(d.FilePath)).ToList())
                {
                    JsonObject o = Json.ParseObject(File.ReadAllText(d.FilePath, Encoding.UTF8));
                    d.ReplacedBy.Pins = d.ReplacedBy.Pins.Select(i => i >= 0 && i < map.Count ? map[i] : -1).ToList();
                    o["replacedBy"] = d.ReplacedBy.ToJson();
                    App.WriteText(d.FilePath, Json.Write(o));
                }
            }
            App.WriteText(old.FilePath, Json.Write(SymbolBuilder.ToJson(now, lang)));
            return kept;
        }

        /// <summary>A new component beside the others.</summary>
        public static void SaveNew(Library lib, SymbolDraft d, string lang)
        {
            d.Rev = 1;
            Directory.CreateDirectory(lib.SymbolsFolder);
            App.WriteText(Path.Combine(lib.SymbolsFolder, d.Id + ".json"), Json.Write(SymbolBuilder.ToJson(d, lang)));
        }

        /// <summary>A free id made of a name: "Limit switch, short" = limit_switch_short.</summary>
        public static string IdFor(Library lib, string name)
        {
            string s = (name ?? "").ToLowerInvariant();
            foreach (var p in new[] { "\u0131i", "\u015fs", "\u011fg", "\u00fcu", "\u00f6o", "\u00e7c", "\u0307" }) s = p.Length == 2 ? s.Replace(p[0], p[1]) : s.Replace(p, "");
            s = System.Text.RegularExpressions.Regex.Replace(s, "[^a-z0-9]+", "_").Trim('_');
            if (s == "") s = "component";
            if (s.Length > 40) s = s.Substring(0, 40).Trim('_');
            string id = s;
            for (int n = 2; lib.FindSymbol(id) != null; n++) id = s + "_" + n;
            return id;
        }

        /// <summary>Takes a component off the list; drawings that have it keep it. Or puts it back.</summary>
        public static void Retire(Library lib, SymbolDef d, bool retire)
        {
            string to = Path.Combine(retire ? lib.OldSymbolsFolder : lib.SymbolsFolder, d.Id + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (File.Exists(to)) File.Delete(to);
            File.Move(d.FilePath, to);
        }
    }
}
