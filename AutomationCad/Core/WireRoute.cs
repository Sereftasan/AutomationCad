using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// The way of the wires that follow a moved, turned or mirrored part. Of all the simple ways from the connection point back to the
    /// wire's own course the best one is taken: it lies on no other wire, crosses as few as possible, passes through no part, touches
    /// nothing it is not connected to and has few corners. A wire that ends on a rail slides along it, so it stays straight.
    /// What was connected before is connected after: wires that end on one another go together, and the result is looked over at the end.
    /// </summary>
    public static class WireRoute
    {
        private const float Eps = 0.01f;

        private struct Seg { public bool H; public float C, A, B; public WireEntity W; }

        /// <summary>The end of a wire that stays, on the course of one that takes a new way.</summary>
        private class Tie
        {
            public WireEntity Wire;
            public bool Start;
            public PointF At, Before;                          // the end and the corner before it
        }

        private class Job
        {
            public WireEntity Wire;
            public List<List<PointF>> Ways = new List<List<PointF>>();
            public List<float> Own = new List<float>();        // what each way costs by itself
            public List<List<Seg>> Segs = new List<List<Seg>>();
            public int Now;
            public List<Tie> Ties = new List<Tie>();
            public WireStretch.Attachment From;
            public Func<WireEntity, bool> Never;
            public HashSet<WireEntity> Crossed = new HashSet<WireEntity>();       // the ones it crossed before: it may go on doing so
            public PointF Far;                                 // the end that stays
            public HashSet<Job> On = new HashSet<Job>();       // the ones its far end lies on
            public HashSet<Job> With = new HashSet<Job>();     // the ones that end at the same point
            public HashSet<Job> Apart = new HashSet<Job>();    // the ones of another option: never there together
        }

        private class Scene
        {
            public List<Seg> Wires = new List<Seg>();
            public List<PointF> Ends = new List<PointF>(), Pins = new List<PointF>();
            public List<RectangleF> Bodies = new List<RectangleF>(), Texts = new List<RectangleF>();
        }

        private static float Snap(float v) { return (float)(Math.Round(v / 2.5) * 2.5); }
        private static bool Same(PointF a, PointF b) { return Math.Abs(a.X - b.X) < Eps && Math.Abs(a.Y - b.Y) < Eps; }

        private static List<Seg> Cut(IList<PointF> p, WireEntity w = null)
        {
            List<Seg> l = new List<Seg>();
            for (int i = 0; i + 1 < p.Count; i++)
            {
                if (Math.Abs(p[i].Y - p[i + 1].Y) < Eps) { if (Math.Abs(p[i].X - p[i + 1].X) >= Eps) l.Add(new Seg { W = w, H = true, C = p[i].Y, A = Math.Min(p[i].X, p[i + 1].X), B = Math.Max(p[i].X, p[i + 1].X) }); }
                else if (Math.Abs(p[i].X - p[i + 1].X) < Eps) l.Add(new Seg { W = w, H = false, C = p[i].X, A = Math.Min(p[i].Y, p[i + 1].Y), B = Math.Max(p[i].Y, p[i + 1].Y) });
            }
            return l;
        }

        /// <summary>list: the wires as they were before the move (WireStretch.FindAttached). f: where a point that moved with the parts is now.</summary>
        public static void Apply(List<WireStretch.Attachment> list, Page page, ICollection<Entity> moved, Func<PointF, PointF> f, Func<Entity, bool> visible, Func<string, string, bool> together = null)
        {
            Func<WireEntity, WireEntity, bool> apart = (x, y) => together != null && x.Opt != y.Opt && !together(x.Opt, y.Opt);       // never on one machine
            // wires that only had to follow at the last step of the mouse: back to where they were
            foreach (WireStretch.Attachment r in list.Where(x => !x.Start && !x.End).ToList()) { Set(r.Wire, r.Orig); list.Remove(r); }
            HashSet<WireEntity> mine = new HashSet<WireEntity>(list.Select(x => x.Wire));
            List<WireEntity> others = page.Entities.OfType<WireEntity>().Where(w => !mine.Contains(w) && w.Points.Count >= 2 && visible(w)).ToList();
            List<WireEntity> stay = others.Where(w => !moved.Contains(w)).ToList();
            List<Contact> before = Contacts(list, stay, true, apart);
            // where nobody finds a better way: stretched
            foreach (WireStretch.Attachment r in list)
            {
                PointF a = r.Orig[0], b = r.Orig[r.Orig.Count - 1];
                List<PointF> pts = WireStretch.Stretch(r.Orig, r.Start ? f(a) : (PointF?)null, r.End ? f(b) : (PointF?)null);
                r.Wire.Points.Clear();
                r.Wire.Points.AddRange(pts);
            }

            Scene scene = new Scene();
            foreach (WireEntity w in others) { scene.Wires.AddRange(Cut(w.Points, w)); scene.Ends.Add(w.Points[0]); scene.Ends.Add(w.Points[w.Points.Count - 1]); }
            foreach (Entity e in page.Entities)
            {
                if (!visible(e)) continue;
                SymbolEntity s = e as SymbolEntity;
                TextEntity t = e as TextEntity;
                if (t != null) { if (t.DisplayText != "") scene.Texts.Add(RectangleF.Inflate(Drawing.Labels.TextBox(t), -0.4f, -0.4f)); continue; }
                if (s == null || s.Def == null) continue;
                scene.Pins.AddRange(s.PinPositions());
                RectangleF b = RectangleF.Inflate(s.Bounds(), -0.6f, -0.6f);
                if (b.Width > 0.5f && b.Height > 0.5f) scene.Bodies.Add(b);
                foreach (TextEntity x in s.PageTexts()) if (x.Field != "" && x.DisplayText != "") scene.Texts.Add(RectangleF.Inflate(Drawing.Labels.TextBox(x), -0.4f, -0.4f));
                foreach (Drawing.LabelText x in Drawing.Labels.CoreColors(s)) scene.Texts.Add(x.Box);
            }

            List<Job> jobs = new List<Job>();
            foreach (WireStretch.Attachment r in list)
            {
                if (r.Start && r.End) continue;                     // both ends move: it keeps its form
                if (Doubled(r, list, scene.Pins) != null) continue;             // it lies on another one: goes with it
                Job j = MakeJob(r, f, others.Where(w => !apart(w, r.Wire)).ToList(), list, scene, apart);
                if (j != null) jobs.Add(j);
            }
            foreach (Job a in jobs)
                foreach (Job b in jobs)
                {
                    if (a == b) continue;
                    PointF bf = b.From.Start ? b.From.Orig[0] : b.From.Orig[b.From.Orig.Count - 1];
                    if (apart(a.Wire, b.Wire)) { a.Apart.Add(b); continue; }
                    if (Same(a.Far, b.Far)) a.With.Add(b);
                    else if (!Same(a.Far, bf) && Lies(a.Far, b.From.Orig)) a.On.Add(b);
                }
            foreach (Job a in jobs)
            {
                List<Seg> was = Cut(a.From.Orig);
                foreach (WireEntity w in stay) if (Cut(w.Points).Any(t => was.Any(s => Pair(s, t) == 25))) a.Crossed.Add(w);
                foreach (Job b in jobs) if (a != b && Cut(b.From.Orig).Any(t => was.Any(s => Pair(s, t) == 25))) a.Crossed.Add(b.Wire);
            }
            Dictionary<WireEntity, List<PointF>> plain = list.ToDictionary(r => r.Wire, r => new List<PointF>(r.Wire.Points));
            if (jobs.Count > 0) Choose(list, jobs, scene);
            Follow(list, stay, scene.Pins, apart);
            int faults = Faults(before, list, stay, apart);
            if (faults == 0) return;
            // the best ways do not keep everything: is simply stretched better?
            Dictionary<WireEntity, List<PointF>> routed = list.ToDictionary(r => r.Wire, r => new List<PointF>(r.Wire.Points));
            List<WireStretch.Attachment> third = list.Where(x => !x.Start && !x.End).ToList();
            foreach (WireStretch.Attachment r in third) { Set(r.Wire, r.Orig); list.Remove(r); }
            foreach (WireStretch.Attachment r in list) Set(r.Wire, plain[r.Wire]);
            Follow(list, stay, scene.Pins, apart);
            if (Faults(before, list, stay, apart) < faults) return;
            foreach (WireStretch.Attachment r in list.Where(x => !x.Start && !x.End).ToList()) { Set(r.Wire, r.Orig); list.Remove(r); }
            list.AddRange(third);
            foreach (KeyValuePair<WireEntity, List<PointF>> kv in routed) Set(kv.Key, kv.Value);
        }

        private static void Set(WireEntity w, IEnumerable<PointF> pts)
        {
            List<PointF> p = pts.ToList();
            w.Points.Clear();
            w.Points.AddRange(p);
        }

        private static bool Lies(PointF q, IList<PointF> way)
        {
            for (int i = 0; i + 1 < way.Count; i++) if (Geo.DistToSegment(q, way[i], way[i + 1]) < 0.05f) return true;
            return false;
        }

        /// <summary>The other wire a short leftover lies on from the same connection point; null when it goes its own way.</summary>
        private static WireStretch.Attachment Doubled(WireStretch.Attachment r, List<WireStretch.Attachment> list, List<PointF> pins)
        {
            if (r.Orig.Count != 2 || r.Start == r.End) return null;
            PointF pin = r.Start ? r.Orig[0] : r.Orig[1], far = r.Start ? r.Orig[1] : r.Orig[0];
            if (pins.Any(q => Same(q, far))) return null;
            foreach (WireStretch.Attachment o in list)
            {
                if (o == r || o.Start == o.End) continue;
                PointF a = o.Start ? o.Orig[0] : o.Orig[o.Orig.Count - 1], b = o.Start ? o.Orig[1] : o.Orig[o.Orig.Count - 2];
                if (Same(a, pin) && !Same(far, b) && Geo.DistToSegment(far, a, b) < 0.05f) return o;
            }
            return null;
        }

        // ------------------------------------------------------------ what was connected stays connected
        private struct Contact
        {
            public WireEntity A, B;
            public int End;                                        // 0 / 1: this end of A lies on B; 2: they lie on each other
            public override int GetHashCode() { return A.GetHashCode() * 31 + B.GetHashCode() * 3 + End; }
            public override bool Equals(object o) { Contact c = (Contact)o; return c.A == A && c.B == B && c.End == End; }
        }

        private static List<Contact> Contacts(List<WireStretch.Attachment> list, List<WireEntity> stay, bool asBefore, Func<WireEntity, WireEntity, bool> apart)
        {
            List<Contact> all = new List<Contact>();
            Dictionary<WireEntity, List<PointF>> at = list.ToDictionary(r => r.Wire, r => asBefore ? r.Orig : r.Wire.Points);
            List<WireEntity> mine = at.Keys.ToList();
            foreach (WireEntity w in stay) if (!at.ContainsKey(w)) at[w] = w.Points;
            Dictionary<WireEntity, List<Seg>> cut = at.ToDictionary(k => k.Key, k => Cut(k.Value));
            Dictionary<WireEntity, RectangleF> box = at.ToDictionary(k => k.Key, k => RectangleF.Inflate(Geo.BoundsOf(k.Value), 0.1f, 0.1f));
            HashSet<WireEntity> done = new HashSet<WireEntity>();
            foreach (WireEntity a in mine)
            {
                done.Add(a);
                foreach (KeyValuePair<WireEntity, List<PointF>> kv in at)
                {
                    WireEntity b = kv.Key;
                    if (done.Contains(b) || !box[a].IntersectsWith(box[b]) || apart(a, b)) continue;
                    List<PointF> p = at[a], q = kv.Value;
                    if (Lies(p[0], q)) all.Add(new Contact { A = a, B = b, End = 0 });
                    if (Lies(p[p.Count - 1], q)) all.Add(new Contact { A = a, B = b, End = 1 });
                    if (Lies(q[0], p)) all.Add(new Contact { A = b, B = a, End = 0 });
                    if (Lies(q[q.Count - 1], p)) all.Add(new Contact { A = b, B = a, End = 1 });
                    if (cut[a].Any(s => cut[b].Any(t => s.H == t.H && Math.Abs(s.C - t.C) < Eps && Math.Min(s.B, t.B) - Math.Max(s.A, t.A) > 0.05f))) all.Add(new Contact { A = a, B = b, End = 2 });
                }
            }
            return all;
        }

        /// <summary>Lost connections count most, then new ones and lines that came to lie on others.</summary>
        private static int Faults(List<Contact> before, List<WireStretch.Attachment> list, List<WireEntity> stay, Func<WireEntity, WireEntity, bool> apart)
        {
            HashSet<Contact> was = new HashSet<Contact>(before), now = new HashSet<Contact>(Contacts(list, stay, false, apart));
            // two wires that held together still do, though perhaps at another of their ends
            Func<HashSet<Contact>, Contact, bool> together = (set, c) => set.Any(x => x.End < 2 && (x.A == c.A && x.B == c.B || x.A == c.B && x.B == c.A));
            int n = 0;
            foreach (Contact c in was) if (c.End < 2 && !now.Contains(c) && !together(now, c)) n += 10;
            foreach (Contact c in now) if (!was.Contains(c)) n += c.End == 2 ? 4 : together(was, c) ? 0 : 6;
            return n;
        }

        /// <summary>The ends that lay on a wire which now takes another way are taken to it: straight on where they meet it, else to its nearest point.</summary>
        private static void Follow(List<WireStretch.Attachment> list, List<WireEntity> stay, List<PointF> pins, Func<WireEntity, WireEntity, bool> apart)
        {
            foreach (WireStretch.Attachment r in list)
            {
                WireStretch.Attachment on = Doubled(r, list, pins);
                if (on == null) continue;
                List<PointF> way = new List<PointF>(on.Wire.Points);
                if (!on.Start) way.Reverse();
                float len = Math.Min(Geo.Dist(r.Orig[0], r.Orig[1]), Geo.Dist(way[0], way[1])), full = Geo.Dist(way[0], way[1]);
                if (full < Eps) continue;
                PointF to = new PointF(way[0].X + (way[1].X - way[0].X) * len / full, way[0].Y + (way[1].Y - way[0].Y) * len / full);
                Set(r.Wire, r.Start ? new[] { way[0], to } : new[] { to, way[0] });
            }
            List<WireStretch.Attachment> all = list.ToList();
            foreach (WireStretch.Attachment b in all)
            {
                if (b.Wire.Points.SequenceEqual(b.Orig)) continue;
                foreach (WireStretch.Attachment a in all)
                    if (a != b && a.Start != a.End && Doubled(a, list, pins) == null && !apart(a.Wire, b.Wire) && !pins.Any(q => Same(q, a.Start ? a.Orig[a.Orig.Count - 1] : a.Orig[0]))) Take(a.Wire, a.Orig, !a.Start, b, null);
                foreach (WireEntity w in stay)
                    foreach (bool start in new[] { true, false })
                    {
                        PointF end = start ? w.Points[0] : w.Points[w.Points.Count - 1];
                        if (apart(w, b.Wire) || pins.Any(q => Same(q, end))) continue;               // it belongs to a connection point
                        WireStretch.Attachment known = list.FirstOrDefault(x => x.Wire == w);
                        Take(w, known != null ? known.Orig : new List<PointF>(w.Points), start, b, known == null ? list : null);
                    }
            }
        }

        private static void Take(WireEntity w, List<PointF> orig, bool start, WireStretch.Attachment b, List<WireStretch.Attachment> list)
        {
            PointF was = start ? orig[0] : orig[orig.Count - 1], now = start ? w.Points[0] : w.Points[w.Points.Count - 1], before = start ? w.Points[1] : w.Points[w.Points.Count - 2];
            if (!Lies(was, b.Orig) || Lies(now, b.Wire.Points)) return;
            // it met the wire at its moving or its resting end: only then it may be another part it is connected to
            if (Same(was, b.Orig[0]) && !b.Start || Same(was, b.Orig[b.Orig.Count - 1]) && !b.End) return;
            PointF to;
            if (!Meet(b.Wire.Points, now, before, out to))
            {
                float d;
                to = WireTools.PointAt(b.Wire.Points, WireTools.Param(b.Wire.Points, now, out d));
            }
            if (list != null) list.Add(new WireStretch.Attachment { Wire = w, Orig = orig });
            Set(w, WireStretch.Stretch(w.Points, start ? to : (PointF?)null, start ? (PointF?)null : to));
        }

        /// <summary>Where a wire's end meets a way when it is only made longer or shorter.</summary>
        private static bool Meet(IList<PointF> way, PointF end, PointF before, out PointF to)
        {
            to = end;
            float best = float.MaxValue;
            bool flat = Math.Abs(end.Y - before.Y) < Eps;
            float dir = flat ? Math.Sign(end.X - before.X) : Math.Sign(end.Y - before.Y);
            foreach (Seg s in Cut(way))
            {
                if (s.H == flat) continue;
                float c = flat ? end.Y : end.X;
                if (c < s.A - Eps || c > s.B + Eps || dir * (s.C - (flat ? before.X : before.Y)) < 1.2f) continue;
                float d = Math.Abs(s.C - (flat ? end.X : end.Y));
                if (d < best) { best = d; to = flat ? new PointF(s.C, c) : new PointF(c, s.C); }
            }
            return best < float.MaxValue;
        }

        /// <summary>
        /// Whether a wire that was given another shape by hand came to lie on another wire, or touches one with a corner: it would look connected.
        /// Where it did so before, it may.
        /// </summary>
        public static bool Lands(IList<PointF> was, IList<PointF> now, WireEntity wire, IEnumerable<WireEntity> others)
        {
            List<Seg> a = Cut(was), b = Cut(now);
            foreach (WireEntity o in others)
            {
                if (o == wire || o.Points.Count < 2) continue;
                List<Seg> c = Cut(o.Points);
                Func<List<Seg>, bool> on = l => l.Any(s => c.Any(t => s.H == t.H && Math.Abs(s.C - t.C) < Eps && Math.Min(s.B, t.B) - Math.Max(s.A, t.A) > 0.05f));
                Func<IList<PointF>, bool> corner = l => Enumerable.Range(1, Math.Max(0, l.Count - 2)).Any(i => Lies(l[i], o.Points)) || Lies(o.Points[0], l) || Lies(o.Points[o.Points.Count - 1], l);
                if (on(b) && !on(a) || corner(now) && !corner(was)) return true;
            }
            return false;
        }

        private static void Choose(List<WireStretch.Attachment> list, List<Job> jobs, Scene scene)
        {
            scene.Wires.AddRange(list.Where(r => jobs.All(j => j.Wire != r.Wire)).SelectMany(r => Cut(r.Wire.Points, r.Wire)));

            foreach (Job j in jobs)
                for (int i = 0; i < j.Ways.Count; i++)
                {
                    j.Segs.Add(Cut(j.Ways[i]));
                    j.Own[i] += Alone(j, i, scene);
                }
            // each wire in turn takes its best way beside the others, from two sides; the better result stays
            float best = float.MaxValue;
            int[] keep = new int[jobs.Count];
            int rounds = jobs.Count > 24 ? 2 : 5;
            foreach (int order in new[] { 0, 1, 2 })
            {
                if (order > 0 && jobs.Count > 24) break;
                foreach (Job j in jobs) j.Now = order == 2 ? 0 : Cheapest(j, null);
                List<Job> seq = order == 1 ? Enumerable.Reverse(jobs).ToList() : jobs;
                for (int n = 0; n < rounds; n++)
                {
                    bool changed = false;
                    foreach (Job j in seq) { int was = j.Now; j.Now = Cheapest(j, jobs); changed |= was != j.Now; }
                    // two neighbours that block each other: both at once
                    if (!changed && jobs.Count <= 24) changed = Pairs(jobs);
                    if (!changed) break;
                }
                float total = jobs.Sum(j => j.Own[j.Now]);
                for (int a = 0; a < jobs.Count; a++) for (int b = a + 1; b < jobs.Count; b++) total += Between(jobs[a], jobs[a].Now, jobs[b], jobs[b].Now);
                if (total < best - 0.01f) { best = total; for (int i = 0; i < jobs.Count; i++) keep[i] = jobs[i].Now; }
            }
            for (int i = 0; i < jobs.Count; i++)
            {
                List<PointF> pts = WireStretch.Normalize(jobs[i].Ways[keep[i]]);
                if (!list.First(r => r.Wire == jobs[i].Wire).Start) pts.Reverse();
                jobs[i].Wire.Points.Clear();
                jobs[i].Wire.Points.AddRange(pts);
            }
        }

        private static int Cheapest(Job j, List<Job> all)
        {
            float best = float.MaxValue;
            int at = j.Now;
            for (int i = 0; i < j.Ways.Count; i++)
            {
                float c = j.Own[i];
                if (c >= best) continue;
                if (all != null) foreach (Job o in all) if (o != j && c < best) c += Between(j, i, o, o.Now);
                if (c < best - 0.001f) { best = c; at = i; }
            }
            return at;
        }

        private static bool Pairs(List<Job> jobs)
        {
            for (int a = 0; a < jobs.Count; a++)
                for (int b = a + 1; b < jobs.Count; b++)
                {
                    Job x = jobs[a], y = jobs[b];
                    float now = Between(x, x.Now, y, y.Now);
                    if (now < 10) continue;                         // these two get along
                    Func<Job, int, float> rest = (j, i) => j.Own[i] + jobs.Where(o => o != x && o != y).Sum(o => Between(j, i, o, o.Now));
                    float[] cx = Enumerable.Range(0, x.Ways.Count).Select(i => rest(x, i)).ToArray(), cy = Enumerable.Range(0, y.Ways.Count).Select(i => rest(y, i)).ToArray();
                    float best = cx[x.Now] + cy[y.Now] + now;
                    int bx = x.Now, by = y.Now;
                    float lowY = cy.Min();
                    for (int i = 0; i < cx.Length; i++)
                        if (cx[i] + lowY < best)
                            for (int k = 0; k < cy.Length; k++)
                            {
                                float c = cx[i] + cy[k];
                                if (c < best && (c += Between(x, i, y, k)) < best - 0.01f) { best = c; bx = i; by = k; }
                            }
                    if (bx == x.Now && by == y.Now) continue;
                    x.Now = bx; y.Now = by;
                    return true;
                }
            return false;
        }

        // ------------------------------------------------------------ what a way costs
        private static float Between(Job x, int i, Job y, int k)
        {
            float c = 0;
            if (x.Apart.Contains(y)) return 0;
            bool xOn = x.On.Contains(y), yOn = y.On.Contains(x), with = x.With.Contains(y);
            if (!xOn && !yOn && !with)
            {
                foreach (Seg s in x.Segs[i]) foreach (Seg t in y.Segs[k]) c += Again(x, y, Pair(s, t));
                return c;
            }
            PointF xe = x.Ways[i][x.Ways[i].Count - 1], ye = y.Ways[k][y.Ways[k].Count - 1];
            if (xOn && !y.Segs[k].Any(t => On(t, xe))) c += 3000;
            if (yOn && !x.Segs[i].Any(s => On(s, ye))) c += 3000;
            if (with && !y.Segs[k].Any(t => On(t, xe)) && !x.Segs[i].Any(s => On(s, ye))) c += 3000;
            foreach (Seg s in x.Segs[i])
                foreach (Seg t in y.Segs[k])
                {
                    float p = Pair(s, t);
                    if (p == 400 && ((xOn || with) && On(s, xe) && On(t, xe) || (yOn || with) && On(s, ye) && On(t, ye))) p = 0;
                    c += Again(x, y, p);
                }
            return c;
        }

        /// <summary>A way that runs over a connection point of a part that is not its own.</summary>
        private static bool Bad(List<PointF> way, Scene scene, PointF pin, PointF far)
        {
            List<Seg> l = Cut(way);
            return scene.Pins.Any(q => Geo.Dist(q, pin) > 1.2f && Geo.Dist(q, far) > 1.2f && l.Any(s => Beside(s, q)));
        }

        private static float Again(Job x, Job y, float p) { return p == 25 && x.Crossed.Contains(y.Wire) ? 2 : p; }

        private static float Pair(Seg s, Seg t)
        {
            if (s.H == t.H)
            {
                float along = Math.Min(s.B, t.B) - Math.Max(s.A, t.A), d = Math.Abs(s.C - t.C);
                if (d < Connections.Near && along > Eps) return 1000;                          // on each other, or so close that it looks so
                if (along > -0.4f && d < Eps) return 400;      // on each other, or end to end
                return along > Eps && d < 2.4f ? 30 + Math.Min(20, along) : 0;                  // too close to tell apart
            }
            Seg h = s.H ? s : t, v = s.H ? t : s;
            if (v.C < h.A - Eps || v.C > h.B + Eps || h.C < v.A - Eps || h.C > v.B + Eps) return 0;
            bool through = v.C > h.A + Eps && v.C < h.B - Eps && h.C > v.A + Eps && h.C < v.B - Eps;
            return through ? 25 : 400;                              // a corner or an end on another wire looks connected
        }

        private static float Alone(Job j, int at, Scene scene)
        {
            List<PointF> way = j.Ways[at];
            List<Seg> segs = j.Segs[at];
            float c = 0, length = segs.Sum(s => s.B - s.A);
            c += 6 * Math.Max(0, way.Count - 2) + 0.03f * length;
            PointF far = way[way.Count - 1], pin = way[0];
            for (int k = 0; k < segs.Count; k++)
            {
                Seg s = segs[k];
                foreach (Seg t in scene.Wires)
                {
                    float p = Pair(s, t);
                    if (p > 0 && t.W != null && j.Never(t.W)) continue;
                    // where the wire ends on another one it is connected to it
                    if (p == 400 && On(t, far) && On(s, far)) p = 0;
                    if (p == 400 && On(t, pin) && On(s, pin)) p = 0;
                    if (p == 400 || p == 25) foreach (Tie tie in j.Ties) if (tie.Wire == t.W && On(t, tie.At)) p = 0;
                    if (p == 25 && t.W != null && j.Crossed.Contains(t.W)) p = 2;
                    c += p;
                }
                foreach (PointF q in scene.Ends) if (!Same(q, far) && !Same(q, pin) && On(s, q) && !j.Ties.Any(tie => Same(tie.At, q))) c += 400;
                foreach (PointF q in scene.Pins) if (!Same(q, far) && !Same(q, pin) && (On(s, q) || Beside(s, q) && Geo.Dist(q, far) > 1.2f && Geo.Dist(q, pin) > 1.2f)) c += 800;
                foreach (RectangleF b in scene.Bodies) c += Inside(s, b) > 0 ? 60 + 2 * Inside(s, b) : 0;
                foreach (RectangleF b in scene.Texts) if (Inside(s, b) > 0) c += 9;
                if (s.B - s.A < 2.4f) c += 4;                       // no tiny steps
            }
            return c;
        }

        private static bool On(Seg s, PointF q) { return s.H ? Math.Abs(q.Y - s.C) < 0.05f && q.X > s.A - 0.05f && q.X < s.B + 0.05f : Math.Abs(q.X - s.C) < 0.05f && q.Y > s.A - 0.05f && q.Y < s.B + 0.05f; }

        /// <summary>The line runs so close past a connection point that it looks connected to it.</summary>
        private static bool Beside(Seg s, PointF q) { return s.H ? Math.Abs(q.Y - s.C) < Connections.Near && q.X > s.A && q.X < s.B : Math.Abs(q.X - s.C) < Connections.Near && q.Y > s.A && q.Y < s.B; }

        private static float Inside(Seg s, RectangleF b)
        {
            if (s.H ? s.C <= b.Top || s.C >= b.Bottom : s.C <= b.Left || s.C >= b.Right) return 0;
            return Math.Max(0, Math.Min(s.B, s.H ? b.Right : b.Bottom) - Math.Max(s.A, s.H ? b.Left : b.Top));
        }

        // ------------------------------------------------------------ the ways to choose from
        private static Job MakeJob(WireStretch.Attachment r, Func<PointF, PointF> f, List<WireEntity> others, List<WireStretch.Attachment> list, Scene scene, Func<WireEntity, WireEntity, bool> apart)
        {
            List<PointF> p = WireStretch.Normalize(r.Orig);
            if (!r.Start) p.Reverse();
            PointF from = p[0], e = f(from);
            int n = p.Count - 1;
            for (int i = 0; i < n; i++) if (Math.Abs(p[i].X - p[i + 1].X) > Eps && Math.Abs(p[i].Y - p[i + 1].Y) > Eps) return null;       // a slanted wire is only stretched
            if (Same(from, p[1])) return null;
            Job j = new Job { Wire = r.Wire, From = r, Far = p[n], Never = w => apart(w, r.Wire) };
            // others that end somewhere on this wire must still meet it
            foreach (WireEntity w in others)
                foreach (bool start in new[] { true, false })
                {
                    PointF q = start ? w.Points[0] : w.Points[w.Points.Count - 1];
                    if (!Same(q, from) && !Same(q, p[n]) && Lies(q, p)) j.Ties.Add(new Tie { Wire = w, Start = start, At = q, Before = start ? w.Points[1] : w.Points[w.Points.Count - 2] });
                }
            HashSet<string> seen = new HashSet<string>();
            Action<List<PointF>, float> add = delegate(List<PointF> way, float extra)
            {
                way = WireStretch.Normalize(way);
                for (int i = 0; i + 2 < way.Count; i++)             // back on itself
                {
                    PointF a = way[i], b = way[i + 1], c = way[i + 2];
                    if ((a.X - b.X) * (c.X - b.X) + (a.Y - b.Y) * (c.Y - b.Y) > Eps) return;
                }
                if (way.Count < 2 || !seen.Add(string.Join(";", way.Select(q => Math.Round(q.X, 2) + "," + Math.Round(q.Y, 2))))) return;
                PointF met;
                foreach (Tie tie in j.Ties) if (!Lies(tie.At, way)) extra += Meet(way, tie.At, tie.Before, out met) ? 45 + 0.5f * Geo.Dist(met, tie.At) : 3000;
                j.Ways.Add(way);
                j.Own.Add(extra);
            };
            List<PointF> stretched = new List<PointF>(r.Wire.Points);
            if (!r.Start) stretched.Reverse();
            add(stretched, 0);

            // it leaves the part as before (turned with it)
            float len = Geo.Dist(from, p[1]);
            PointF ahead = f(new PointF(from.X + (p[1].X - from.X) / len, from.Y + (p[1].Y - from.Y) / len));
            float dx = (float)Math.Round(ahead.X - e.X, 2), dy = (float)Math.Round(ahead.Y - e.Y, 2);
            if (Math.Abs(Math.Abs(dx) + Math.Abs(dy) - 1) > 0.05f || Math.Abs(dx) > 0.05f && Math.Abs(dy) > 0.05f) { dx = (p[1].X - from.X) / len; dy = (p[1].Y - from.Y) / len; }
            bool up = Math.Abs(dy) > 0.5f;
            float dir = up ? Math.Sign(dy) : Math.Sign(dx);
            // from here on: u = along the way it leaves, v = across
            Func<PointF, float> U = q => up ? q.Y : q.X, V = q => up ? q.X : q.Y;
            Func<float, float, PointF> P = (u, v) => up ? new PointF(v, u) : new PointF(u, v);
            float eu = U(e), ev = V(e);
            float usual = n >= 2 ? U(p[1]) : Snap((eu + U(p[n])) / 2);          // where the first corner was

            // straight to the rail it ends on: the end slides along
            if (Math.Abs(U(p[n - 1]) - U(p[n])) > Eps && dir * (U(p[n]) - eu) > 2)
            {
                float ru = U(p[n]);
                PointF to = P(ru, ev);
                bool atPin = scene.Pins.Any(q => Same(q, p[n]));
                bool alone = others.All(w => !Same(w.Points[0], p[n]) && !Same(w.Points[w.Points.Count - 1], p[n])) && list.All(o => o.Wire == r.Wire || !Same(o.Orig[0], p[n]) && !Same(o.Orig[o.Orig.Count - 1], p[n]));
                if (!atPin && alone && (others.Any(w => Rail(w.Points, p[n], to, up, 0)) || list.Any(o => o.Wire != r.Wire && Rail(o.Orig, p[n], to, up, 30)))) add(new List<PointF> { e, to }, 0);
            }
            for (int s = 0; s < n; s++)
            {
                List<PointF> rest = p.Skip(s + 1).ToList();
                PointF next = rest[0];
                float change = 0.5f * s;                            // the less of its course is given up, the better
                if (Math.Abs(V(p[s]) - V(next)) < Eps)
                {
                    // onto a piece that runs the way it leaves: a step at any height
                    float v = V(next), end = U(next);
                    if (Math.Abs(v - ev) < Eps) { add(new List<PointF> { e }.Concat(rest).ToList(), change); continue; }
                    for (int k = 0; k < 40; k++)
                    {
                        float u = Snap(eu + dir * 2.5f * (k + 1));
                        if (dir * (u - eu) < 1.2f) continue;
                        if (s == n - 1 && dir * (end - u) < 1.2f) { if (dir * (end - eu) > 0) break; if (k > 6) break; }
                        add(new List<PointF> { e, P(u, ev), P(u, v) }.Concat(rest).ToList(), change + 0.08f * Math.Abs(u - usual));
                    }
                    add(new List<PointF> { e, P(usual, ev), P(usual, v) }.Concat(rest).ToList(), change + (dir * (usual - eu) < 1.2f ? 40 : 0));
                }
                else
                {
                    // onto a piece that runs across: one corner
                    float u = U(next);
                    if (dir * (u - eu) > 1.2f) add(new List<PointF> { e, P(u, ev) }.Concat(rest).ToList(), change);
                    // it lies behind: out, across and back
                    else if (s == n - 1)
                        for (int k = 0; k < 4; k++)
                            foreach (float side in new[] { -1f, 1f })
                            {
                                float o = Snap(eu + dir * 2.5f * (k + 1)), v = Snap(V(next) + side * 5 * (1 + k % 2));
                                add(new List<PointF> { e, P(o, ev), P(o, v), P(u, v) }.Concat(rest).ToList(), 8);
                            }
                }
            }
            // no way past the parts: the piece before the last one is led along another line as well
            if (n >= 2 && up == Math.Abs(V(p[n]) - V(p[n - 1])) > Eps && Enumerable.Range(0, j.Ways.Count).All(i => Bad(j.Ways[i], scene, e, p[n])))
            {
                float end = U(p[n]);
                for (int k = 0; k < 12; k++)
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float v = Snap(V(p[n - 1]) + side * 2.5f * (k + 1));
                        if (Math.Abs(v - V(p[n])) < 1.2f || (v - V(p[n])) * (V(p[n - 1]) - V(p[n])) < 0) continue;
                        for (int m = 0; m < 8; m++)
                        {
                            float u = Snap(eu + dir * 2.5f * (m + 1));
                            if (dir * (u - eu) > 1.2f) add(new List<PointF> { e, P(u, ev), P(u, v), P(end, v), p[n] }, 6 + 0.1f * Math.Abs(v - V(p[n - 1])) + 0.08f * Math.Abs(u - usual));
                        }
                    }
            }
            return j.Ways.Count > 0 ? j : null;
        }

        /// <summary>Whether a wire has one straight piece, across the way the other one comes, that holds both points.</summary>
        private static bool Rail(IList<PointF> w, PointF a, PointF b, bool flat, float beyond)
        {
            for (int i = 0; i + 1 < w.Count; i++)
            {
                PointF p = w[i], q = w[i + 1];
                if (flat ? Math.Abs(p.Y - q.Y) > Eps : Math.Abs(p.X - q.X) > Eps) continue;
                if (Geo.DistToSegment(a, p, q) < 0.05f && Geo.DistToSegment(b, p, q) < beyond + 0.05f) return true;
            }
            return false;
        }
    }
}
