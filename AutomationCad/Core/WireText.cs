using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// The texts of a wire - its number and its description - stand along the wire and stay there: when the wire takes another way
    /// they go with it. LabelAt only says at which place and on which side; how far from the line is decided here.
    /// </summary>
    public static class WireText
    {
        private const float Air = 0.6f, Off = 12;

        private static bool Upright(PointF a, PointF b) { return Math.Abs(b.X - a.X) < Math.Abs(b.Y - a.Y); }
        private static PointF Mid(RectangleF r) { return new PointF((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2); }

        private static int Longest(IList<PointF> p)
        {
            int best = 0;
            for (int i = 1; i + 1 < p.Count; i++) if (Geo.Dist(p[i], p[i + 1]) > Geo.Dist(p[best], p[best + 1]) + 0.01f) best = i;
            return best;
        }

        private static TextEntity Of(TextEntity at, string text)
        {
            return new TextEntity { X = at.X, Y = at.Y, Size = at.Size, Rot = at.Rot, Align = at.Align, VAlign = at.VAlign, Text = text };
        }

        /// <summary>The part of the wire a text belongs to; -1: it is too far away from all of them.</summary>
        private static int Nearest(IList<PointF> p, PointF mid, bool upright)
        {
            int best = -1;
            float least = Off;
            for (int i = 0; i + 1 < p.Count; i++)
            {
                if (Geo.Dist(p[i], p[i + 1]) < 0.5f) continue;
                float d = Geo.DistToSegment(mid, p[i], p[i + 1]) + (upright && !Upright(p[i], p[i + 1]) ? 3 : 0);
                if (d < least) { least = d; best = i; }
            }
            return best;
        }

        /// <summary>Whether the wire goes on to that side at this end of one of its parts.</summary>
        private static bool Turns(IList<PointF> p, int seg, bool upright, float end, int side)
        {
            int i = Math.Abs((upright ? p[seg].Y : p[seg].X) - end) < 0.01f ? seg - 1 : seg + 2;
            if (i < 0 || i >= p.Count) return false;
            return Math.Sign(upright ? p[i].X - p[seg].X : p[i].Y - p[seg].Y) == side;
        }

        /// <summary>The text beside one part of the wire. side: -1 = left of it or above, 1 = right or below. gap: from the line to the letters.</summary>
        private static TextEntity Beside(IList<PointF> p, int seg, string text, float size, bool turned, float along, int side, float gap)
        {
            PointF a = p[seg], b = p[seg + 1];
            bool v = Upright(a, b);
            TextEntity t = new TextEntity { Text = text, Size = size, Rot = v && turned ? 90 : 0, Align = HAlign.Center, VAlign = VAlign.Middle };
            RectangleF box = Drawing.Labels.TextBox(t);
            float lo = v ? Math.Min(a.Y, b.Y) : Math.Min(a.X, b.X), hi = v ? Math.Max(a.Y, b.Y) : Math.Max(a.X, b.X), half = (v ? box.Height : box.Width) / 2 + 0.4f;
            if (hi - lo > 2 * half) along = Math.Max(lo + half, Math.Min(hi - half, along));
            else
            {
                // longer than its part of the wire: past the open end, not over the corner
                bool atLo = Turns(p, seg, v, lo, side), atHi = Turns(p, seg, v, hi, side);
                along = atHi && !atLo ? hi - half : atLo && !atHi ? lo + half : atLo ? (lo + hi) / 2 : Math.Max(lo, Math.Min(hi, along));
            }
            float away = side * (gap + (v ? box.Width : box.Height) / 2);
            t.X = (float)Math.Round(v ? a.X + away : along, 2);
            t.Y = (float)Math.Round(v ? along : a.Y + away, 2);
            return t;
        }

        /// <summary>The wire's number as a text on the page, null when it has none.</summary>
        public static TextEntity Number(WireEntity w)
        {
            if (string.IsNullOrEmpty(w.Label) || w.Points.Count < 2) return null;
            if (w.LabelAt != null)
            {
                RectangleF box = Drawing.Labels.TextBox(Of(w.LabelAt, w.Label));
                PointF m = Mid(box);
                bool turned = Math.Abs(w.LabelAt.Rot % 180) > 45;
                int i = Nearest(w.Points, m, turned);
                if (i >= 0)
                {
                    PointF a = w.Points[i], b = w.Points[i + 1];
                    bool v = Upright(a, b);
                    float d = v ? m.X - a.X : m.Y - a.Y, gap = Math.Abs(d) - (v ? box.Width : box.Height) / 2;
                    return Beside(w.Points, i, w.Label, w.LabelAt.Size, !w.LevelNumber, v ? m.Y : m.X, d > 0.3f ? 1 : -1, gap < (v && !w.LevelNumber ? Air : 0.35f) || gap > 1.6f ? Air : gap);
                }
            }
            int n = Longest(w.Points);
            PointF p = w.Points[n], q = w.Points[n + 1];
            return Beside(w.Points, n, w.Label, w.LabelAt != null ? w.LabelAt.Size : 2.5f, !w.LevelNumber, Upright(p, q) ? (p.Y + q.Y) / 2 : (p.X + q.X) / 2, -1, Air);
        }

        /// <summary>The wire's description: on the other side of the line than its number.</summary>
        public static TextEntity Note(WireEntity w)
        {
            string text = w.Note.DisplayText;
            if (string.IsNullOrEmpty(text) || w.Points.Count < 2) return null;
            int n = Longest(w.Points), side = -1;
            PointF p = w.Points[n], q = w.Points[n + 1];
            float along = Upright(p, q) ? (p.Y + q.Y) / 2 : (p.X + q.X) / 2;
            TextEntity no = Number(w);
            if (no != null)
            {
                int at = Nearest(w.Points, new PointF(no.X, no.Y), no.Rot != 0);
                bool there = at >= 0 && (at == n || Geo.Dist(w.Points[at], w.Points[at + 1]) > TextSize.Width(text, 2.5f, false) + 1);
                if (there)
                {
                    n = at;
                    p = w.Points[n];
                    bool v = Upright(p, w.Points[n + 1]);
                    along = v ? no.Y : no.X;
                    side = (v ? no.X > p.X : no.Y > p.Y) ? -1 : 1;
                }
            }
            return Beside(w.Points, n, text, 2.5f, true, along, side, Air);
        }

        /// <summary>Takes the number along after the wire got other points: the same part of the way as before, on the same side.</summary>
        public static void Follow(WireEntity w, IList<PointF> old, TextEntity at)
        {
            if (at == null || string.IsNullOrEmpty(w.Label) || old.Count < 2 || w.Points.Count < 2) return;
            float dx = w.Points[0].X - old[0].X, dy = w.Points[0].Y - old[0].Y;
            TextEntity to = Of(at, "");
            if (old.Count == w.Points.Count && Enumerable.Range(0, old.Count).All(i => Math.Abs(w.Points[i].X - old[i].X - dx) < 0.01f && Math.Abs(w.Points[i].Y - old[i].Y - dy) < 0.01f))
            {
                to.X += dx; to.Y += dy;
                w.LabelAt = to;
                return;
            }
            RectangleF box = Drawing.Labels.TextBox(Of(at, w.Label));
            PointF m = Mid(box);
            bool turned = Math.Abs(at.Rot % 180) > 45;
            int seg = Nearest(old, m, turned);
            if (seg < 0) return;
            PointF a = old[seg], b = old[seg + 1];
            bool v = Upright(a, b);
            float c = v ? m.Y : m.X, from = v ? a.Y : a.X, till = v ? b.Y : b.X, part = Math.Abs(till - from) < 0.1f ? 0.5f : (c - from) / (till - from);
            int side = (v ? m.X - a.X : m.Y - a.Y) > 0.3f ? 1 : -1;
            // the same direction, long enough, the nearest
            float need = (v ? box.Height : box.Width) + 0.8f, least = float.MaxValue;
            int best = -1;
            for (int i = 0; i + 1 < w.Points.Count; i++)
            {
                PointF p = w.Points[i], q = w.Points[i + 1];
                float len = Geo.Dist(p, q);
                if (len < 0.5f) continue;
                float cost = Geo.DistToSegment(m, p, q) + (Upright(p, q) != v ? 60 : 0) + (len < need ? 200 - len : 0);
                if (cost < least) { least = cost; best = i; }
            }
            if (best < 0) return;
            PointF p1 = w.Points[best], q1 = w.Points[best + 1];
            bool now = Upright(p1, q1);
            float lo = now ? Math.Min(p1.Y, q1.Y) : Math.Min(p1.X, q1.X), hi = now ? Math.Max(p1.Y, q1.Y) : Math.Max(p1.X, q1.X);
            float along = now == v && c >= lo && c <= hi ? c : now == v ? (now ? p1.Y : p1.X) + part * (now ? q1.Y - p1.Y : q1.X - p1.X) : (lo + hi) / 2;
            float gap = Math.Abs(v ? m.X - a.X : m.Y - a.Y) - (v ? box.Width : box.Height) / 2;
            TextEntity set = Beside(w.Points, best, w.Label, at.Size, !w.LevelNumber, along, side, gap < 0.35f || gap > 1.6f ? Air : gap);
            set.Text = "";
            w.LabelAt = set;
        }

        /// <summary>Remembers the wires of a page, so that their numbers can be taken along after something moved them.</summary>
        public class Keeper
        {
            private readonly Dictionary<WireEntity, KeyValuePair<List<PointF>, TextEntity>> was = new Dictionary<WireEntity, KeyValuePair<List<PointF>, TextEntity>>();

            public Keeper(Page page)
            {
                foreach (WireEntity w in page.Entities.OfType<WireEntity>())
                    if (w.LabelAt != null && !string.IsNullOrEmpty(w.Label)) was[w] = new KeyValuePair<List<PointF>, TextEntity>(w.Points.ToList(), Of(w.LabelAt, ""));
            }

            /// <summary>turned: these were turned or mirrored, their numbers take a new place by themselves.</summary>
            public void Apply(ICollection<Entity> turned = null)
            {
                foreach (var kv in was)
                {
                    if (turned != null && turned.Contains(kv.Key)) continue;
                    if (kv.Key.Points.SequenceEqual(kv.Value.Key)) { kv.Key.LabelAt = Of(kv.Value.Value, ""); continue; }
                    Follow(kv.Key, kv.Value.Key, kv.Value.Value);
                }
            }
        }
    }
}
