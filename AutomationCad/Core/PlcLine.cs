using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// The PLC as it stands on its rail: cards (components with a "card", their model) side by side. A card put at the side of another
    /// one snaps to it; between two of them the ones to the right make room; one that is taken out leaves no gap. The wires of the
    /// cards that move follow.
    /// </summary>
    public static class PlcLine
    {
        private const float Tol = 0.3f;

        public static bool IsCard(SymbolEntity s) { return s != null && s.Def != null && s.Def.Card != "" && s.Rot == 0; }

        private static RectangleF Box(SymbolEntity s) { RectangleF b = s.Def.CardBox; return new RectangleF(s.X + b.X, s.Y + b.Y, b.Width, b.Height); }

        /// <summary>Where a card would go: its origin, and between which cards.</summary>
        public class Slot
        {
            public SymbolEntity Left, Right;
            public float X, Y;                   // the origin of the new card
            public float Edge;                   // where the two would meet
            public RectangleF Box;
        }

        /// <summary>The cards that stand side by side with this one, from left to right.</summary>
        public static List<SymbolEntity> LineOf(Page page, SymbolEntity one, SymbolEntity without = null)
        {
            List<SymbolEntity> row = page.Entities.OfType<SymbolEntity>().Where(s => s != without && IsCard(s) && Math.Abs(s.Y - one.Y) < Tol).OrderBy(s => Box(s).Left).ToList();
            int i = row.IndexOf(one), a = i, b = i;
            if (i < 0) return new List<SymbolEntity>();
            while (a > 0 && Box(row[a]).Left - Box(row[a - 1]).Right < Tol) a--;
            while (b < row.Count - 1 && Box(row[b + 1]).Left - Box(row[b]).Right < Tol) b++;
            return row.GetRange(a, b - a + 1);
        }

        /// <summary>The place in a line for a card held at this point; null: it stands free.</summary>
        public static Slot Find(Page page, SymbolDef def, PointF at, SymbolEntity self = null)
        {
            if (page == null || def == null || def.Card == "") return null;
            RectangleF b = def.CardBox;
            PointF mid = new PointF(at.X + b.X + b.Width / 2, at.Y + b.Y + b.Height / 2);
            Slot best = null;
            float least = float.MaxValue;
            HashSet<SymbolEntity> seen = new HashSet<SymbolEntity>();
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>().Where(x => x != self && IsCard(x)))
            {
                if (seen.Contains(s)) continue;
                List<SymbolEntity> line = LineOf(page, s, self);
                foreach (SymbolEntity x in line) seen.Add(x);
                RectangleF first = Box(line[0]), last = Box(line[line.Count - 1]);
                if (Math.Abs(mid.Y - (first.Y + first.Height / 2)) > first.Height * 0.75f || mid.X < first.Left - b.Width / 2 - 12 || mid.X > last.Right + b.Width / 2 + 12) continue;
                for (int i = 0; i <= line.Count; i++)
                {
                    float edge = i == 0 ? first.Left : Box(line[i - 1]).Right, far = Math.Abs(mid.X - edge);
                    if (far >= least) continue;
                    least = far;
                    best = new Slot { Left = i == 0 ? null : line[i - 1], Right = i == line.Count ? null : line[i], Edge = edge, Y = s.Y };
                }
            }
            if (best == null) return null;
            float left = best.Left == null ? best.Edge - b.Width : best.Edge;
            best.X = left - b.X;
            best.Box = new RectangleF(left, best.Y + b.Y, b.Width, b.Height);
            return best;
        }

        /// <summary>Puts a card into its place in the line; the others make room. The card's own wires come along.</summary>
        public static void Insert(Page page, SymbolEntity card, Slot slot, float leftEnd, float rightEnd)
        {
            float w = card.Def.CardBox.Width;
            if (slot.Left != null && slot.Right != null) Shift(page, LineOf(page, slot.Right, card).Where(s => Box(s).Left > slot.Edge - Tol).ToList(), w, 0);
            Shift(page, new List<SymbolEntity> { card }, slot.X - card.X, slot.Y - card.Y);
            // a line that would run out of the sheet moves back as a whole, as far as there is room
            List<SymbolEntity> line = LineOf(page, card);
            float over = Box(line[line.Count - 1]).Right - rightEnd, room = Box(line[0]).Left - leftEnd;
            if (over > 0 && room > 0) Shift(page, line, -(float)Math.Ceiling(Math.Min(over, room) / 2.5f) * 2.5f, 0);
            else if (room < 0 && over < 0) Shift(page, line, (float)Math.Ceiling(Math.Min(-room, -over) / 2.5f) * 2.5f, 0);
        }

        /// <summary>A card left this place: the ones to its right close up.</summary>
        public static void Close(Page page, RectangleF gap, float y, SymbolEntity gone = null)
        {
            List<SymbolEntity> row = page.Entities.OfType<SymbolEntity>().Where(s => s != gone && IsCard(s) && Math.Abs(s.Y - y) < Tol).ToList();
            SymbolEntity right = row.FirstOrDefault(s => Math.Abs(Box(s).Left - gap.Right) < Tol);
            if (right == null || !row.Any(s => Math.Abs(Box(s).Right - gap.Left) < Tol)) return;
            Shift(page, LineOf(page, right, gone).Where(s => Box(s).Left > gap.Right - Tol).ToList(), -gap.Width, 0);
        }

        /// <summary>The same place after the old line has closed up.</summary>
        public static Slot Again(Page page, SymbolEntity card, Slot was)
        {
            if (was == null) return null;
            SymbolEntity by = was.Left ?? was.Right;
            float edge = was.Left != null ? Box(was.Left).Right : Box(was.Right).Left;
            List<SymbolEntity> row = page.Entities.OfType<SymbolEntity>().Where(s => s != card && IsCard(s) && Math.Abs(s.Y - by.Y) < Tol).ToList();
            Slot now = new Slot { Left = row.FirstOrDefault(s => Math.Abs(Box(s).Right - edge) < Tol), Right = row.FirstOrDefault(s => Math.Abs(Box(s).Left - edge) < Tol), Edge = edge, Y = by.Y };
            now.X = (now.Left == null ? edge - card.Def.CardBox.Width : edge) - card.Def.CardBox.X;
            return now;
        }

        public static RectangleF BoxOf(SymbolDef d, PointF at) { RectangleF b = d.CardBox; return new RectangleF(at.X + b.X, at.Y + b.Y, b.Width, b.Height); }

        /// <summary>Moves cards with what hangs on them: a straight wire that ends at an arrow goes along whole, others are led on.</summary>
        public static void Shift(Page page, List<SymbolEntity> cards, float dx, float dy)
        {
            if (Math.Abs(dx) < 0.001f && Math.Abs(dy) < 0.001f || cards.Count == 0) return;
            List<PointF> pins = cards.SelectMany(s => s.PinPositions()).ToList();
            Func<PointF, bool> mine = q => pins.Any(k => Geo.Dist(k, q) < 0.1f);
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            HashSet<Entity> along = new HashSet<Entity>();
            foreach (WireEntity w in wires)
            {
                bool a = mine(w.Points[0]), b = mine(w.Points[w.Points.Count - 1]);
                if (!a && !b) continue;
                if (a && b) { w.Move(dx, dy); continue; }
                List<PointF> p = a ? w.Points.ToList() : Enumerable.Reverse(w.Points).ToList();
                PointF far = p[p.Count - 1];
                if (p.Count == 2)
                {
                    List<SymbolEntity> there = page.Entities.OfType<SymbolEntity>().Where(s => !cards.Contains(s) && s.PinPositions().Any(q => Geo.Dist(q, far) < 0.1f)).ToList();
                    if (there.All(Xref.IsReference) && !wires.Any(x => x != w && x.Hit(far, 0.05f)))
                    {
                        w.Move(dx, dy);
                        foreach (SymbolEntity s in there) along.Add(s);
                        continue;
                    }
                }
                PointF from = p[0], to = new PointF(from.X + dx, from.Y + dy);
                bool upright = Math.Abs(p[1].X - from.X) < 0.05f;
                if (p.Count == 2)
                {
                    if (upright && Math.Abs(dx) > 0.01f) { float m = (float)Math.Round((to.Y + far.Y) / 5) * 2.5f; p = new List<PointF> { to, new PointF(to.X, m), new PointF(far.X, m), far }; }
                    else if (!upright && Math.Abs(dy) > 0.01f) { float m = (float)Math.Round((to.X + far.X) / 5) * 2.5f; p = new List<PointF> { to, new PointF(m, to.Y), new PointF(m, far.Y), far }; }
                    else p[0] = to;
                }
                else
                {
                    p[0] = to;
                    if (upright) p[1] = new PointF(to.X, p[1].Y); else p[1] = new PointF(p[1].X, to.Y);
                }
                if (!a) p.Reverse();
                w.Points.Clear();
                w.Points.AddRange(p);
            }
            foreach (Entity e in along) e.Move(dx, dy);
            foreach (SymbolEntity s in cards) { s.X = (float)Math.Round(s.X + dx, 3); s.Y = (float)Math.Round(s.Y + dy, 3); }
        }

        /// <summary>The tag of a new card: the card of this model on the input / output pages that stands in no line yet, else the next free one.</summary>
        public static string TagFor(Project p, SymbolDef def)
        {
            List<SymbolEntity> all = p.Pages.Where(g => g.LoadError == null && g.Generated == "").SelectMany(g => g.Entities.OfType<SymbolEntity>()).ToList();
            HashSet<string> placed = new HashSet<string>(all.Where(s => s.Def != null && s.Def.Card != "").Select(s => s.Tag ?? ""), StringComparer.OrdinalIgnoreCase);
            SymbolEntity io = all.FirstOrDefault(s => s.Def != null && s.Def.Card == "" && !string.IsNullOrEmpty(s.Tag) && !placed.Contains(s.Tag) && string.Equals(s.Component, def.Card, StringComparison.OrdinalIgnoreCase));
            return io != null ? io.Tag : p.NextTag(def.TagPrefix);
        }
    }
}
