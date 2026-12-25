using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>One place where a connection number stands: a terminal, or the wires of one potential on a page.</summary>
    public class NumberUse
    {
        public Page Page;
        public SymbolEntity Terminal;
        public List<WireEntity> Wires = new List<WireEntity>();
        public int Column;
        public string Opt = "";
        public string Label { get { return Xref.Short(Page.Id) + "." + Column; } }
        public List<Entity> Parts { get { return Terminal != null ? new List<Entity> { Terminal } : Wires.Cast<Entity>().ToList(); } }
    }

    /// <summary>The numbers of one terminal strip (X:1, X:2 ...) or of the wires: where each stands and which are free.</summary>
    public class NumberSet
    {
        public string Strip = "";                                        // "X"; "" = the wire numbers
        public readonly SortedDictionary<int, List<NumberUse>> Used = new SortedDictionary<int, List<NumberUse>>();
        public readonly SortedDictionary<string, List<NumberUse>> Names = new SortedDictionary<string, List<NumberUse>>(StringComparer.OrdinalIgnoreCase);     // L1, PE, 5N
        public int Highest { get { return Used.Count == 0 ? 0 : Used.Keys.Last(); } }
        public int Count { get { return Used.Count + Names.Count; } }

        public int NextFree(int from) { int n = Math.Max(1, from); while (Used.ContainsKey(n)) n++; return n; }

        /// <summary>The free numbers below the highest one, runs in one piece: 5-9, 26.</summary>
        public string FreeText(int most)
        {
            List<string> runs = new List<string>();
            int last = 0;
            foreach (int n in Used.Keys)
            {
                if (n - last == 2) runs.Add((last + 1).ToString());
                else if (n - last > 2) runs.Add(last + 1 + "\u2013" + (n - 1));
                last = n;
            }
            return string.Join(", ", runs.Take(most)) + (runs.Count > most ? " ..." : "");
        }
    }

    public static class Numbers
    {
        public static void Split(string tag, out string strip, out string number)
        {
            int i = (tag ?? "").LastIndexOf(':');
            strip = i > 0 ? tag.Substring(0, i) : "";
            number = i > 0 ? tag.Substring(i + 1).Trim() : "";
        }

        public static bool IsTerminal(SymbolEntity s) { return s.Def != null && s.Def.Category.IndexOf("Connection", StringComparison.OrdinalIgnoreCase) >= 0; }

        private static IEnumerable<Page> Drawn(Project p) { return p.Pages.Where(g => g.LoadError == null && g.Generated == ""); }

        /// <summary>The strips of the project, the one with the most terminals first, then the wire numbers.</summary>
        public static List<NumberSet> Of(Project p)
        {
            Dictionary<string, NumberSet> strips = new Dictionary<string, NumberSet>(StringComparer.OrdinalIgnoreCase);
            NumberSet wires = new NumberSet();
            foreach (Page g in Drawn(p))
            {
                foreach (SymbolEntity s in g.Entities.OfType<SymbolEntity>())
                {
                    string strip, no;
                    Split(s.Tag, out strip, out no);
                    if (strip == "" || no == "" || s.Def == null || !IsTerminal(s) && !s.Def.Unique) continue;
                    NumberSet set;
                    if (!strips.TryGetValue(strip, out set)) strips[strip] = set = new NumberSet { Strip = strip };
                    Add(set, no, new NumberUse { Page = g, Terminal = s, Column = Xref.ColumnOf(p, s.X), Opt = s.Opt });
                }
                List<WireEntity> named = g.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && !string.IsNullOrEmpty(w.Label)).ToList();
                foreach (var same in named.GroupBy(w => w.Label.Trim(), StringComparer.OrdinalIgnoreCase))
                    Add(wires, same.Key, new NumberUse { Page = g, Wires = same.ToList(), Column = Xref.ColumnOf(p, same.First().Points[0].X), Opt = same.First().Opt });
            }
            List<NumberSet> all = strips.Values.OrderByDescending(s => s.Count).ToList();
            all.Add(wires);
            return all;
        }

        private static void Add(NumberSet set, string no, NumberUse u)
        {
            int n;
            List<NumberUse> l;
            if (int.TryParse(no, NumberStyles.None, CultureInfo.InvariantCulture, out n)) { if (!set.Used.TryGetValue(n, out l)) set.Used[n] = l = new List<NumberUse>(); }
            else if (!set.Names.TryGetValue(no, out l)) set.Names[no] = l = new List<NumberUse>();
            l.Add(u);
        }

        /// <summary>Where a terminal's tag stands besides this one.</summary>
        public static List<NumberUse> Others(Project p, string tag, SymbolEntity but)
        {
            return Drawn(p).SelectMany(g => g.Entities.OfType<SymbolEntity>().Where(s => s != but && string.Equals(s.Tag, tag, StringComparison.OrdinalIgnoreCase)).Select(s => new NumberUse { Page = g, Terminal = s, Column = Xref.ColumnOf(p, s.X), Opt = s.Opt })).ToList();
        }

        /// <summary>The potential a point is on, as far as it has a name on this page: an arrow's name, a named terminal's one, the supply line's.</summary>
        public static string PotentialAt(Page g, IEnumerable<PointF> points, List<List<WireEntity>> nets, SymbolEntity but, string strip)
        {
            List<PointF> at = points.ToList();
            foreach (List<WireEntity> net in nets.Where(n => n.Any(w => at.Any(q => w.Hit(q, 0.06f)))))
            {
                WireEntity rail = net.FirstOrDefault(w => w.Rail != "");
                if (rail != null) return rail.Rail;
                foreach (SymbolEntity s in g.Entities.OfType<SymbolEntity>())
                {
                    if (s == but || s.Def == null || string.IsNullOrEmpty(s.Tag) || !s.PinPositions().Any(q => net.Any(w => w.Hit(q, 0.06f)))) continue;
                    if (Xref.IsReference(s)) { if (s.Tag.IndexOf(' ') < 0) return s.Tag; continue; }
                    string of, no;
                    Split(s.Tag, out of, out no);
                    if (no != "" && IsTerminal(s) && string.Equals(of, strip, StringComparison.OrdinalIgnoreCase)) return no;
                }
            }
            return "";
        }

        public class Proposal { public Page Page; public SymbolEntity Terminal; public string Tag = "", Why = ""; public bool Use = true; }

        /// <summary>
        /// Numbers for terminals: on a line that has a name already (a supply, a numbered terminal further on) that name,
        /// otherwise the next free numbers in reading order.
        /// </summary>
        public static List<Proposal> Propose(Project p, List<KeyValuePair<Page, SymbolEntity>> terminals, string strip, int from)
        {
            List<Proposal> list = new List<Proposal>();
            NumberSet set = Of(p).FirstOrDefault(s => string.Equals(s.Strip, strip, StringComparison.OrdinalIgnoreCase)) ?? new NumberSet { Strip = strip };
            HashSet<int> taken = new HashSet<int>(set.Used.Keys);
            foreach (var on in terminals.GroupBy(t => t.Key).OrderBy(g => p.Pages.IndexOf(g.Key)))
            {
                List<List<WireEntity>> nets = WireTools.Nets(on.Key.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList());
                foreach (SymbolEntity s in on.Select(x => x.Value).OrderBy(s => Math.Round(s.X / 5)).ThenBy(s => s.Y))
                {
                    string name = PotentialAt(on.Key, s.PinPositions(), nets, s, strip);
                    Proposal q = new Proposal { Page = on.Key, Terminal = s };
                    if (name != "") { q.Tag = strip + ":" + name; q.Why = "same"; }
                    else
                    {
                        int n = Math.Max(1, from);
                        while (!taken.Add(n)) n++;
                        q.Tag = strip + ":" + n;
                    }
                    list.Add(q);
                }
            }
            return list;
        }

        /// <summary>Terminals that have no number yet.</summary>
        public static List<KeyValuePair<Page, SymbolEntity>> Unnumbered(Project p)
        {
            return Drawn(p).SelectMany(g => g.Entities.OfType<SymbolEntity>().Where(s => IsTerminal(s) && NoNumber(s.Tag)).Select(s => new KeyValuePair<Page, SymbolEntity>(g, s))).ToList();
        }

        private static bool NoNumber(string tag) { string strip, no; Split(tag, out strip, out no); return string.IsNullOrEmpty(tag) || strip != "" && no == ""; }

        /// <summary>The strip new terminals belong to: the one the project uses most.</summary>
        public static string MainStrip(Project p) { NumberSet s = Of(p).FirstOrDefault(x => x.Strip != ""); return s != null ? s.Strip : "X"; }
    }

    /// <summary>
    /// Supply lines: a wire from the left to the right end of the sheet with a name (20, 21, L+). The program keeps its arrows: one
    /// at the left when a page before has the same potential, one at the right when a page after has it.
    /// </summary>
    public static class Rails
    {
        public const string SymbolId = "supply_line";
        private const float Tol = 0.06f;

        public static PointF Left(WireEntity w) { PointF a = w.Points[0], b = w.Points[w.Points.Count - 1]; return a.X <= b.X ? a : b; }
        public static PointF Right(WireEntity w) { PointF a = w.Points[0], b = w.Points[w.Points.Count - 1]; return a.X <= b.X ? b : a; }

        /// <summary>The potentials of a page that go on to other pages: its supply lines and its arrows.</summary>
        private static HashSet<string> Names(Page g)
        {
            HashSet<string> n = new HashSet<string>(g.Entities.OfType<WireEntity>().Where(w => w.Rail != "").Select(w => w.Rail), StringComparer.OrdinalIgnoreCase);
            foreach (SymbolEntity s in g.Entities.OfType<SymbolEntity>()) if (!string.IsNullOrEmpty(s.Tag) && Xref.IsReference(s)) n.Add(s.Tag);
            return n;
        }

        /// <summary>The names a supply line can have, with the pages they are on.</summary>
        public static SortedDictionary<string, List<Page>> Known(Project p)
        {
            SortedDictionary<string, List<Page>> d = new SortedDictionary<string, List<Page>>(Comparer<string>.Create((a, b) => string.CompareOrdinal(Reports.Natural(a), Reports.Natural(b))));
            foreach (Page g in p.Pages.Where(x => x.LoadError == null && x.Generated == ""))
                foreach (string n in Names(g)) { List<Page> l; if (!d.TryGetValue(n, out l)) d[n] = l = new List<Page>(); l.Add(g); }
            return d;
        }

        public static WireEntity Make(Page g, string name, float left, float right, float y, string opt)
        {
            WireEntity w = new WireEntity { Rail = name, NoNumber = true, Opt = opt, Id = g.NewId() };
            w.Points.Add(new PointF(left, y));
            w.Points.Add(new PointF(right, y));
            g.Entities.Add(w);
            return w;
        }

        /// <summary>
        /// Straight lines across the sheet that are drawn as an ordinary wire with arrows put at their ends by hand, with their name.
        /// Not one that begins at a device, turns a corner or has other names at its two ends.
        /// </summary>
        public static List<KeyValuePair<List<WireEntity>, string>> Candidates(Page g)
        {
            List<KeyValuePair<List<WireEntity>, string>> found = new List<KeyValuePair<List<WireEntity>, string>>();
            if (g.LoadError != null || g.Generated != "") return found;
            List<SymbolEntity> symbols = g.Entities.OfType<SymbolEntity>().ToList();
            List<SymbolEntity> arrows = symbols.Where(s => Xref.IsReference(s) && !string.IsNullOrEmpty(s.Tag)).ToList();
            List<WireEntity> flat = g.Entities.OfType<WireEntity>().Where(w => w.Rail == "" && w.Cable == "" && w.Core == "" && w.Points.Count >= 2 && w.Points.All(q => Math.Abs(q.Y - w.Points[0].Y) < Tol)).OrderBy(w => Left(w).X).ToList();
            while (flat.Count > 0)
            {
                List<WireEntity> line = new List<WireEntity> { flat[0] };
                flat.RemoveAt(0);
                // pieces of it, end to end
                for (WireEntity next; (next = flat.FirstOrDefault(w => w.Opt == line[0].Opt && w.Style == line[0].Style && Geo.Dist(Left(w), Right(line[line.Count - 1])) < Tol)) != null; flat.Remove(next)) line.Add(next);
                PointF a = Left(line[0]), b = Right(line[line.Count - 1]);
                if (b.X - a.X < 150) continue;
                Func<PointF, SymbolEntity> arrow = q => arrows.FirstOrDefault(s => s.Opt == line[0].Opt && s.PinPositions().Any(k => Geo.Dist(k, q) < 0.15f));
                Func<PointF, bool> held = q => symbols.Any(s => !Xref.IsReference(s) && s.PinPositions().Any(k => Geo.Dist(k, q) < 0.15f)) || g.Entities.OfType<WireEntity>().Any(w => !line.Contains(w) && w.Points.Count >= 2 && w.Hit(q, Tol));
                SymbolEntity l = arrow(a), r = arrow(b);
                if (l == null && r == null || held(a) || held(b) || l != null && r != null && !string.Equals(l.Tag, r.Tag, StringComparison.OrdinalIgnoreCase)) continue;
                found.Add(new KeyValuePair<List<WireEntity>, string>(line, (l ?? r).Tag));
            }
            return found;
        }

        /// <summary>Makes supply lines of them. The program puts their arrows right afterwards (Update). Returns how many.</summary>
        public static int Convert(Page g)
        {
            List<KeyValuePair<List<WireEntity>, string>> all = Candidates(g);
            foreach (KeyValuePair<List<WireEntity>, string> c in all)
            {
                WireEntity first = c.Key[0], last = c.Key[c.Key.Count - 1];
                float y = Left(first).Y;
                PointF[] ends = { Left(first), Right(last) };
                List<SymbolEntity> mine = g.Entities.OfType<SymbolEntity>().Where(s => Xref.IsReference(s) && s.Opt == first.Opt && string.Equals(s.Tag, c.Value, StringComparison.OrdinalIgnoreCase)).ToList();
                for (int e = 0; e < 2; e++)
                {
                    // an end drawn a little beside the grid (29.9) goes on it, its arrow too
                    PointF to = new PointF((float)Math.Round(ends[e].X), y);
                    if (Math.Abs(to.X - ends[e].X) > 0.25f) to.X = ends[e].X;
                    foreach (SymbolEntity s in mine.Where(s => s.PinPositions().Any(k => Geo.Dist(k, ends[e]) < 0.15f))) { s.X = to.X; s.Y = to.Y; }
                    WireEntity w = e == 0 ? first : last;
                    int i = w.Points[0].X <= w.Points[w.Points.Count - 1].X == (e == 0) ? 0 : w.Points.Count - 1;
                    w.Points[i] = to;
                }
                foreach (WireEntity w in c.Key) { w.Rail = c.Value; w.NoNumber = true; }
            }
            return all.Count;
        }

        /// <summary>The arrows at the ends of a supply line.</summary>
        public static List<SymbolEntity> ArrowsOf(Page g, WireEntity rail)
        {
            PointF a = Left(rail), b = Right(rail);
            return g.Entities.OfType<SymbolEntity>().Where(s => Xref.IsReference(s) && string.Equals(s.Tag, rail.Rail, StringComparison.OrdinalIgnoreCase) && (Geo.Dist(new PointF(s.X, s.Y), a) < Tol || Geo.Dist(new PointF(s.X, s.Y), b) < Tol)).ToList();
        }

        /// <summary>Puts the arrows of all supply lines right. Returns the pages that changed.</summary>
        public static List<Page> Update(Project p)
        {
            List<Page> changed = new List<Page>();
            List<Page> pages = p.Pages.Where(x => x.LoadError == null && x.Generated == "").ToList();
            if (!pages.Any(g => g.Entities.OfType<WireEntity>().Any(w => w.Rail != ""))) return changed;
            List<HashSet<string>> names = pages.Select(Names).ToList();
            for (int i = 0; i < pages.Count; i++)
            {
                Page g = pages[i];
                bool any = false;
                // a part put on the line cuts it: its pieces are one line still
                foreach (var pieces in g.Entities.OfType<WireEntity>().Where(w => w.Rail != "" && w.Points.Count >= 2).GroupBy(w => w.Rail.ToUpperInvariant() + "|" + w.Opt + "|" + Math.Round(w.Points[0].Y, 1)).Select(x => x.OrderBy(w => Left(w).X).ToList()).ToList())
                {
                    WireEntity r = pieces[0];
                    PointF[] ends = { Left(r), Right(pieces[pieces.Count - 1]) };
                    bool[] need = { names.Take(i).Any(n => n.Contains(r.Rail)), names.Skip(i + 1).Any(n => n.Contains(r.Rail)) };
                    // arrows it left behind when it was moved or made shorter, and those that lead nowhere any more
                    foreach (SymbolEntity s in g.Entities.OfType<SymbolEntity>().Where(s => Xref.IsReference(s) && string.Equals(s.Tag, r.Rail, StringComparison.OrdinalIgnoreCase) && s.Opt == r.Opt).ToList())
                    {
                        PointF at = new PointF(s.X, s.Y);
                        int end = Geo.Dist(at, ends[0]) < Tol ? 0 : Geo.Dist(at, ends[1]) < Tol ? 1 : -1;
                        if (end >= 0 ? need[end] : g.Entities.OfType<WireEntity>().Any(w => w.Points.Count >= 2 && !pieces.Contains(w) && w.Hit(at, Tol))) continue;
                        g.Entities.Remove(s);
                        any = true;
                    }
                    for (int e = 0; e < 2; e++)
                    {
                        if (!need[e]) continue;
                        SymbolEntity there = g.Entities.OfType<SymbolEntity>().FirstOrDefault(s => Xref.IsReference(s) && Geo.Dist(new PointF(s.X, s.Y), ends[e]) < Tol);
                        if (there == null) { g.Entities.Add(new SymbolEntity { Id = g.NewId(), Symbol = "ref_continue", X = ends[e].X, Y = ends[e].Y, Tag = r.Rail, Opt = r.Opt }); any = true; }
                        else if (!string.Equals(there.Tag, r.Rail, StringComparison.OrdinalIgnoreCase)) { there.Tag = r.Rail; any = true; }
                    }
                    // without an arrow nothing says its name: then it stands on the line
                    foreach (WireEntity w in pieces)
                    {
                        string label = need[0] || need[1] || w != r ? "" : r.Rail;
                        if (w.Label == label) continue;
                        w.Label = label;
                        w.LabelAt = label == "" ? null : new TextEntity { X = ends[0].X + 1, Y = ends[0].Y - 0.6f, Size = 3 };
                        any = true;
                    }
                }
                if (any) { g.Modified = true; changed.Add(g); }
            }
            return changed;
        }
    }
}
