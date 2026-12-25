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
    /// </summary>
    public static class WireRoute
    {
        private const float Eps = 0.01f;

        private struct Seg { public bool H; public float C, A, B; }

        private class Job
        {
            public WireEntity Wire;
            public List<List<PointF>> Ways = new List<List<PointF>>();
            public List<float> Own = new List<float>();        // what each way costs by itself
            public List<List<Seg>> Segs = new List<List<Seg>>();
            public int Now;
        }

        private class Scene
        {
            public List<Seg> Wires = new List<Seg>();
            public List<PointF> Ends = new List<PointF>(), Pins = new List<PointF>();
            public List<RectangleF> Bodies = new List<RectangleF>(), Texts = new List<RectangleF>();
        }

        private static float Snap(float v) { return (float)(Math.Round(v / 2.5) * 2.5); }
        private static bool Same(PointF a, PointF b) { return Math.Abs(a.X - b.X) < Eps && Math.Abs(a.Y - b.Y) < Eps; }

        private static List<Seg> Cut(IList<PointF> p)
        {
            List<Seg> l = new List<Seg>();
            for (int i = 0; i + 1 < p.Count; i++)
            {
                if (Math.Abs(p[i].Y - p[i + 1].Y) < Eps) { if (Math.Abs(p[i].X - p[i + 1].X) >= Eps) l.Add(new Seg { H = true, C = p[i].Y, A = Math.Min(p[i].X, p[i + 1].X), B = Math.Max(p[i].X, p[i + 1].X) }); }
                else if (Math.Abs(p[i].X - p[i + 1].X) < Eps) l.Add(new Seg { H = false, C = p[i].X, A = Math.Min(p[i].Y, p[i + 1].Y), B = Math.Max(p[i].Y, p[i + 1].Y) });
            }
            return l;
        }

        /// <summary>list: the wires as they were before the move (WireStretch.FindAttached). f: where a point that moved with the parts is now.</summary>
        public static void Apply(List<WireStretch.Attachment> list, Page page, ICollection<Entity> moved, Func<PointF, PointF> f, Func<Entity, bool> visible)
        {
            HashSet<WireEntity> mine = new HashSet<WireEntity>(list.Select(x => x.Wire));
            List<WireEntity> others = page.Entities.OfType<WireEntity>().Where(w => !mine.Contains(w) && w.Points.Count >= 2 && visible(w)).ToList();
            // where nobody finds a better way: stretched
            foreach (WireStretch.Attachment r in list)
            {
                PointF a = r.Orig[0], b = r.Orig[r.Orig.Count - 1];
                List<PointF> pts = WireStretch.Stretch(r.Orig, r.Start ? f(a) : (PointF?)null, r.End ? f(b) : (PointF?)null);
                r.Wire.Points.Clear();
                r.Wire.Points.AddRange(pts);
            }

            Scene scene = new Scene();
            foreach (WireEntity w in others) { scene.Wires.AddRange(Cut(w.Points)); scene.Ends.Add(w.Points[0]); scene.Ends.Add(w.Points[w.Points.Count - 1]); }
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
                Job j = MakeJob(r, f, others, list, scene);
                if (j != null) jobs.Add(j);
            }
            if (jobs.Count == 0) return;
            scene.Wires.AddRange(list.Where(r => jobs.All(j => j.Wire != r.Wire)).SelectMany(r => Cut(r.Wire.Points)));

            foreach (Job j in jobs)
                for (int i = 0; i < j.Ways.Count; i++)
                {
                    j.Segs.Add(Cut(j.Ways[i]));
                    j.Own[i] += Alone(j.Ways[i], j.Segs[i], scene);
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
                for (int a = 0; a < jobs.Count; a++) for (int b = a + 1; b < jobs.Count; b++) total += Between(jobs[a].Segs[jobs[a].Now], jobs[b].Segs[jobs[b].Now]);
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
                if (all != null) foreach (Job o in all) if (o != j && c < best) c += Between(j.Segs[i], o.Segs[o.Now]);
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
                    float now = Between(x.Segs[x.Now], y.Segs[y.Now]);
                    if (now < 10) continue;                         // these two get along
                    Func<Job, int, float> rest = (j, i) => j.Own[i] + jobs.Where(o => o != x && o != y).Sum(o => Between(j.Segs[i], o.Segs[o.Now]));
                    float[] cx = Enumerable.Range(0, x.Ways.Count).Select(i => rest(x, i)).ToArray(), cy = Enumerable.Range(0, y.Ways.Count).Select(i => rest(y, i)).ToArray();
                    float best = cx[x.Now] + cy[y.Now] + now;
                    int bx = x.Now, by = y.Now;
                    float lowY = cy.Min();
                    for (int i = 0; i < cx.Length; i++)
                        if (cx[i] + lowY < best)
                            for (int k = 0; k < cy.Length; k++)
                            {
                                float c = cx[i] + cy[k];
                                if (c < best && (c += Between(x.Segs[i], y.Segs[k])) < best - 0.01f) { best = c; bx = i; by = k; }
                            }
                    if (bx == x.Now && by == y.Now) continue;
                    x.Now = bx; y.Now = by;
                    return true;
                }
            return false;
        }

        // ------------------------------------------------------------ what a way costs
        private static float Between(List<Seg> x, List<Seg> y)
        {
            float c = 0;
            foreach (Seg s in x) foreach (Seg t in y) c += Pair(s, t);
            return c;
        }

        private static float Pair(Seg s, Seg t)
        {
            if (s.H == t.H)
            {
                float along = Math.Min(s.B, t.B) - Math.Max(s.A, t.A), d = Math.Abs(s.C - t.C);
                if (d < 2.4f && along > -0.4f && d < Eps) return along > Eps ? 1000 : 400;      // on each other, or end to end
                return along > Eps && d < 2.4f ? 30 + Math.Min(20, along) : 0;                  // too close to tell apart
            }
            Seg h = s.H ? s : t, v = s.H ? t : s;
            if (v.C < h.A - Eps || v.C > h.B + Eps || h.C < v.A - Eps || h.C > v.B + Eps) return 0;
            bool through = v.C > h.A + Eps && v.C < h.B - Eps && h.C > v.A + Eps && h.C < v.B - Eps;
            return through ? 25 : 400;                              // a corner or an end on another wire looks connected
        }

        private static float Alone(List<PointF> way, List<Seg> segs, Scene scene)
        {
            float c = 0, length = segs.Sum(s => s.B - s.A);
            c += 6 * Math.Max(0, way.Count - 2) + 0.03f * length;
            PointF far = way[way.Count - 1], pin = way[0];
            for (int k = 0; k < segs.Count; k++)
            {
                Seg s = segs[k];
                foreach (Seg t in scene.Wires)
                {
                    float p = Pair(s, t);
                    // where the wire ends on another one it is connected to it
                    if (p == 400 && On(t, far) && On(s, far)) p = 0;
                    if (p == 400 && On(t, pin) && On(s, pin)) p = 0;
                    c += p;
                }
                foreach (PointF q in scene.Ends) if (!Same(q, far) && !Same(q, pin) && On(s, q)) c += 400;
                foreach (PointF q in scene.Pins) if (!Same(q, far) && !Same(q, pin) && On(s, q)) c += 800;
                foreach (RectangleF b in scene.Bodies) c += Inside(s, b) > 0 ? 60 + 2 * Inside(s, b) : 0;
                foreach (RectangleF b in scene.Texts) if (Inside(s, b) > 0) c += 9;
                if (s.B - s.A < 2.4f) c += 4;                       // no tiny steps
            }
            return c;
        }

        private static bool On(Seg s, PointF q) { return s.H ? Math.Abs(q.Y - s.C) < 0.05f && q.X > s.A - 0.05f && q.X < s.B + 0.05f : Math.Abs(q.X - s.C) < 0.05f && q.Y > s.A - 0.05f && q.Y < s.B + 0.05f; }

        private static float Inside(Seg s, RectangleF b)
        {
            if (s.H ? s.C <= b.Top || s.C >= b.Bottom : s.C <= b.Left || s.C >= b.Right) return 0;
            return Math.Max(0, Math.Min(s.B, s.H ? b.Right : b.Bottom) - Math.Max(s.A, s.H ? b.Left : b.Top));
        }

        // ------------------------------------------------------------ the ways to choose from
        private static Job MakeJob(WireStretch.Attachment r, Func<PointF, PointF> f, List<WireEntity> others, List<WireStretch.Attachment> list, Scene scene)
        {
            List<PointF> p = WireStretch.Normalize(r.Orig);
            if (!r.Start) p.Reverse();
            PointF from = p[0], e = f(from);
            int n = p.Count - 1;
            for (int i = 0; i < n; i++) if (Math.Abs(p[i].X - p[i + 1].X) > Eps && Math.Abs(p[i].Y - p[i + 1].Y) > Eps) return null;       // a slanted wire is only stretched
            if (Same(from, p[1])) return null;
            Job j = new Job { Wire = r.Wire };
            // others that end somewhere on this wire must still meet it
            List<PointF> joints = others.SelectMany(w => new[] { w.Points[0], w.Points[w.Points.Count - 1] }).Where(q => !Same(q, from) && !Same(q, p[n]) && Enumerable.Range(0, n).Any(i => Geo.DistToSegment(q, p[i], p[i + 1]) < 0.05f)).ToList();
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
                foreach (PointF q in joints) if (!Enumerable.Range(0, way.Count - 1).Any(i => Geo.DistToSegment(q, way[i], way[i + 1]) < 0.05f)) extra += 3000;
                j.Ways.Add(way);
                j.Own.Add(extra);
            };
            List<PointF> stretched = new List<PointF>(r.Wire.Points);
            if (!r.Start) stretched.Reverse();
            add(stretched, 3);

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
                if (!atPin && alone && others.Any(w => Rail(w, p[n], to, up))) add(new List<PointF> { e, to }, 0);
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
            return j.Ways.Count > 0 ? j : null;
        }

        /// <summary>Whether a wire has one straight piece, across the way the other one comes, that holds both points.</summary>
        private static bool Rail(WireEntity w, PointF a, PointF b, bool flat)
        {
            for (int i = 0; i + 1 < w.Points.Count; i++)
            {
                PointF p = w.Points[i], q = w.Points[i + 1];
                if (flat ? Math.Abs(p.Y - q.Y) > Eps : Math.Abs(p.X - q.X) > Eps) continue;
                if (Geo.DistToSegment(a, p, q) < 0.05f && Geo.DistToSegment(b, p, q) < 0.05f) return true;
            }
            return false;
        }
    }
}
