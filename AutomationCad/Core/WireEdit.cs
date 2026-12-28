using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// Editing a single wire without losing its connections: drag one segment, move a wire whose ends sit on other parts,
    /// drag a corner while keeping horizontal / vertical segments, and join wires that meet end to end.
    /// </summary>
    public static class WireEdit
    {
        private const float Eps = 0.01f, Tol = 0.05f;

        private static bool Same(PointF a, PointF b) { return Math.Abs(a.X - b.X) < Eps && Math.Abs(a.Y - b.Y) < Eps; }
        private static bool Vertical(PointF a, PointF b) { return Math.Abs(a.X - b.X) < Eps && Math.Abs(a.Y - b.Y) >= Eps; }
        private static bool Horizontal(PointF a, PointF b) { return Math.Abs(a.Y - b.Y) < Eps && Math.Abs(a.X - b.X) >= Eps; }

        /// <summary>
        /// Is this point of a wire held by something that does not move: a pin of a symbol that is not moved, or another wire?
        /// moving = parts that move together with the wire (the selection).
        /// </summary>
        public static bool Anchored(Page page, WireEntity w, PointF p, ICollection<Entity> moving, Func<Entity, bool> visible)
        {
            foreach (Entity e in page.Entities)
            {
                if (e == w || !visible(e)) continue;
                SymbolEntity s = e as SymbolEntity;
                if (s != null)
                {
                    if (s.PinPositions().Any(q => Geo.Dist(q, p) < Tol)) return !moving.Contains(s);
                    continue;
                }
                WireEntity o = e as WireEntity;
                if (o != null && o.Points.Count >= 2 && !moving.Contains(o) && o.Hit(p, Tol)) return true;
            }
            return false;
        }

        /// <summary>Points of a wire moved by (dx, dy), with the held ends staying where they are (the wire stretches).</summary>
        public static List<PointF> MoveAnchored(IList<PointF> original, float dx, float dy, bool holdStart, bool holdEnd)
        {
            List<PointF> moved = original.Select(p => new PointF(p.X + dx, p.Y + dy)).ToList();
            if (!holdStart && !holdEnd) return moved;
            return WireStretch.Stretch(moved, holdStart ? original[0] : (PointF?)null, holdEnd ? original[original.Count - 1] : (PointF?)null);
        }

        /// <summary>Index of the segment of the wire under the point (or -1).</summary>
        public static int SegmentAt(IList<PointF> pts, PointF p, float tol)
        {
            int best = -1;
            float bestD = tol;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                float d = Geo.DistToSegment(p, pts[i], pts[i + 1]);
                if (d <= bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>How far a segment moves for a mouse movement: horizontal segments only up/down, vertical only left/right.</summary>
        public static PointF SegmentDelta(IList<PointF> pts, int seg, float dx, float dy)
        {
            PointF a = pts[seg], b = pts[seg + 1];
            if (Horizontal(a, b)) return new PointF(0, dy);
            if (Vertical(a, b)) return new PointF(dx, 0);
            return new PointF(dx, dy);
        }

        /// <summary>
        /// Moves one segment of a wire. The neighbouring segments get longer or shorter; a held end gets a new short
        /// segment so it stays on its pin. Returns the new points (not normalized, so the segment index stays valid while dragging).
        /// </summary>
        public static List<PointF> MoveSegment(IList<PointF> original, int seg, PointF delta, bool holdStart, bool holdEnd)
        {
            List<PointF> pts = new List<PointF>(original);
            if (seg < 0 || seg + 1 >= pts.Count) return pts;
            pts[seg] = new PointF(pts[seg].X + delta.X, pts[seg].Y + delta.Y);
            pts[seg + 1] = new PointF(pts[seg + 1].X + delta.X, pts[seg + 1].Y + delta.Y);
            bool moved = Math.Abs(delta.X) > Eps || Math.Abs(delta.Y) > Eps;
            if (moved && seg + 1 == pts.Count - 1 && holdEnd) pts.Add(original[original.Count - 1]);
            if (moved && seg == 0 && holdStart) pts.Insert(0, original[0]);
            return pts;
        }

        /// <summary>
        /// Moves one corner (or end) of a wire to a new place and keeps the segments horizontal / vertical:
        /// the neighbouring corners slide along. The ends of the wire never move (a new corner is added next to them).
        /// </summary>
        public static List<PointF> MoveCorner(IList<PointF> original, int index, PointF to)
        {
            int last = original.Count - 1;
            if (index == 0) return WireStretch.Stretch(original, to, null);
            if (index == last) return WireStretch.Stretch(original, null, to);
            List<PointF> pts = new List<PointF>(original);
            PointF old = original[index];
            pts[index] = to;

            PointF nb = original[index + 1];                     // next neighbour
            if (Vertical(nb, old) || Horizontal(nb, old))
            {
                bool vert = Vertical(nb, old);
                if (index + 1 == last) pts.Insert(index + 1, vert ? new PointF(nb.X, to.Y) : new PointF(to.X, nb.Y));
                else pts[index + 1] = vert ? new PointF(to.X, nb.Y) : new PointF(nb.X, to.Y);
            }
            PointF pb = original[index - 1];                     // previous neighbour
            if (Vertical(pb, old) || Horizontal(pb, old))
            {
                bool vert = Vertical(pb, old);
                if (index - 1 == 0) pts.Insert(index, vert ? new PointF(pb.X, to.Y) : new PointF(to.X, pb.Y));
                else pts[index - 1] = vert ? new PointF(to.X, pb.Y) : new PointF(pb.X, to.Y);
            }
            return pts;
        }

        /// <summary>
        /// Joins a wire with the wires that continue it end to end (exactly two wire ends meet, no pin, no branch there,
        /// same option and no different numbers). Returns the wires that were removed because they became part of w.
        /// </summary>
        public static List<WireEntity> Join(Page page, WireEntity w, Func<Entity, bool> visible)
        {
            List<WireEntity> removed = new List<WireEntity>();
            if (w == null || w.Points.Count < 2 || !page.Entities.Contains(w)) return removed;
            bool again = true;
            while (again)
            {
                again = false;
                foreach (bool atStart in new[] { true, false })
                {
                    PointF p = atStart ? w.Points[0] : w.Points[w.Points.Count - 1];
                    WireEntity o = Partner(page, w, p, visible);
                    if (o == null) continue;
                    List<PointF> mine = new List<PointF>(w.Points), theirs = new List<PointF>(o.Points);
                    if (atStart) mine.Reverse();                                   // p is now the last point of mine
                    if (!Same(theirs[0], p)) theirs.Reverse();                      // p is now the first point of theirs
                    mine.AddRange(theirs.Skip(1));
                    w.Points.Clear();
                    w.Points.AddRange(WireStretch.Normalize(mine));
                    if (w.Label == "") { w.Label = o.Label; w.LabelAt = o.LabelAt; w.LevelNumber = o.LevelNumber; }
                    w.NoNumber = w.NoNumber && o.NoNumber;
                    if (w.Rail == "" && Math.Abs(w.Points[0].Y - w.Points[w.Points.Count - 1].Y) < 0.05f) w.Rail = o.Rail;
                    page.Entities.Remove(o);
                    removed.Add(o);
                    again = true;
                    break;
                }
            }
            return removed;
        }

        /// <summary>The single wire that continues w at the end point p, or null.</summary>
        private static WireEntity Partner(Page page, WireEntity w, PointF p, Func<Entity, bool> visible)
        {
            WireEntity partner = null;
            foreach (Entity e in page.Entities)
            {
                if (e == w || !visible(e)) continue;
                SymbolEntity s = e as SymbolEntity;
                if (s != null) { if (s.PinPositions().Any(q => Geo.Dist(q, p) < Tol)) return null; continue; }
                WireEntity o = e as WireEntity;
                if (o == null || o.Points.Count < 2 || !o.Hit(p, Tol)) continue;
                bool atEnd = Geo.Dist(o.Points[0], p) < Tol || Geo.Dist(o.Points[o.Points.Count - 1], p) < Tol;
                if (!atEnd || partner != null) return null;                         // branch or third wire: keep separate
                partner = o;
            }
            if (partner == null) return null;
            // a wire whose own other end also lands on p (a loop) is not joined
            if (Geo.Dist(partner.Points[0], p) < Tol && Geo.Dist(partner.Points[partner.Points.Count - 1], p) < Tol) return null;
            if (partner.Opt != w.Opt || partner.Style != w.Style || partner.Color != w.Color) return null;
            if (partner.Label != "" && w.Label != "" && partner.Label != w.Label) return null;
            return partner;
        }
    }
}
