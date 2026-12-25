using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>One place of a wire: its page, the wires connected there, the components at their ends.</summary>
    public class FollowPlace
    {
        public Page Page;
        public List<WireEntity> Wires = new List<WireEntity>();
        public List<string> Ends = new List<string>();
        public List<SymbolEntity> Parts = new List<SymbolEntity>();
    }

    /// <summary>A wire followed over all pages: by its number, by the reference arrows it ends on, and on through its terminals (X:554).</summary>
    public class Followed
    {
        public string Name = "";                 // the wire's number, else its arrow's name
        public string From = "";                 // the picked component's connection it starts at ("SN95:4")
        public readonly List<FollowPlace> Places = new List<FollowPlace>();

        /// <summary>The wires of what is picked: a wire, or a component (each of its connections).</summary>
        public static List<Followed> Of(Project p, Page page, IEnumerable<Entity> picked, Func<Entity, bool> visible)
        {
            List<Followed> r = new List<Followed>();
            if (p == null || page == null) return r;
            Dictionary<Page, List<List<WireEntity>>> nets = new Dictionary<Page, List<List<WireEntity>>>();
            Func<Page, List<List<WireEntity>>> netsOf = g =>
            {
                List<List<WireEntity>> n;
                if (!nets.TryGetValue(g, out n)) nets[g] = n = WireTools.Nets(g.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && visible(w)).ToList());
                return n;
            };
            List<Entity> list = picked.ToList();
            HashSet<List<WireEntity>> started = new HashSet<List<WireEntity>>();
            foreach (WireEntity w in list.OfType<WireEntity>())
            {
                List<WireEntity> net = netsOf(page).FirstOrDefault(n => n.Contains(w));
                if (net != null && started.Add(net)) r.Add(Whole(p, page, net, netsOf, visible));
            }
            if (r.Count > 0) return r;
            foreach (SymbolEntity s in list.OfType<SymbolEntity>())
            {
                List<PointF> pins = s.PinPositions();
                for (int i = 0; i < pins.Count; i++)
                {
                    PointF pin = pins[i];
                    List<WireEntity> net = netsOf(page).FirstOrDefault(n => n.Any(w => w.Hit(pin, 0.05f)));
                    if (net == null || !started.Add(net)) continue;
                    Followed f = Whole(p, page, net, netsOf, visible);
                    string name = s.PinName(i);
                    f.From = (s.Tag ?? "") + (name != "" ? ":" + name : "");
                    r.Add(f);
                }
            }
            return r;
        }

        /// <summary>A terminal's own name with its number ("X:554"); "" for another component or a terminal without a number.</summary>
        private static string Terminal(SymbolEntity s)
        {
            if (!Numbers.IsTerminal(s)) return "";
            string name = s.PinPositions().Count > 0 ? s.PinName(0) : "", tag = (s.Tag ?? "").Trim();
            if (name != "") tag += ":" + name; else if (!string.IsNullOrEmpty(s.Description) && tag.IndexOf(':') < 0) tag += ":" + s.Description.Trim();
            return tag.Length > 0 && char.IsLetterOrDigit(tag[tag.Length - 1]) && tag.IndexOf(':') >= 0 ? tag : "";
        }

        private static Followed Whole(Project p, Page page, List<WireEntity> start, Func<Page, List<List<WireEntity>>> netsOf, Func<Entity, bool> visible)
        {
            Followed f = new Followed();
            HashSet<string> labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase), arrows = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                terminals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<List<WireEntity>> had = new HashSet<List<WireEntity>>();
            Dictionary<Page, List<SymbolEntity>> refs = new Dictionary<Page, List<SymbolEntity>>();
            Func<Page, List<SymbolEntity>> refsOf = g =>
            {
                List<SymbolEntity> l;
                if (!refs.TryGetValue(g, out l)) refs[g] = l = g.Entities.OfType<SymbolEntity>().Where(s => visible(s) && Xref.IsReference(s) && !string.IsNullOrEmpty(s.Tag)).ToList();
                return l;
            };
            Dictionary<Page, List<KeyValuePair<string, List<PointF>>>> strips = new Dictionary<Page, List<KeyValuePair<string, List<PointF>>>>();
            Func<Page, List<KeyValuePair<string, List<PointF>>>> terminalsOf = g =>
            {
                List<KeyValuePair<string, List<PointF>>> l;
                if (!strips.TryGetValue(g, out l))
                    strips[g] = l = g.Entities.OfType<SymbolEntity>().Where(s => visible(s) && Terminal(s) != "").Select(s => new KeyValuePair<string, List<PointF>>(Terminal(s), s.PinPositions())).ToList();
                return l;
            };
            Action<Page, List<WireEntity>> take = (g, net) =>
            {
                had.Add(net);
                foreach (WireEntity w in net) if (!string.IsNullOrEmpty(w.Label)) labels.Add(w.Label.Trim());
                foreach (SymbolEntity s in refsOf(g)) if (s.PinPositions().Any(q => net.Any(w => w.Hit(q, 0.05f)))) arrows.Add(s.Tag.Trim());
                foreach (KeyValuePair<string, List<PointF>> t in terminalsOf(g)) if (t.Value.Any(q => net.Any(w => w.Hit(q, 0.05f)))) terminals.Add(t.Key);
                FollowPlace at = f.Places.FirstOrDefault(x => x.Page == g);
                if (at == null) f.Places.Add(at = new FollowPlace { Page = g });
                at.Wires.AddRange(net);
            };
            take(page, start);
            WireEntity named = start.FirstOrDefault(w => !string.IsNullOrEmpty(w.Label));
            f.Name = named != null ? named.Label.Trim() : arrows.FirstOrDefault() ?? terminals.FirstOrDefault() ?? "";
            int before;
            do
            {
                before = had.Count;
                foreach (Page g in p.Pages)
                {
                    if (g.LoadError != null || g.Generated != "" || !p.ShowAllOptions && !p.PageActive(g)) continue;
                    foreach (List<WireEntity> net in netsOf(g))
                    {
                        if (had.Contains(net)) continue;
                        if (net.Any(w => !string.IsNullOrEmpty(w.Label) && labels.Contains(w.Label.Trim())) ||
                            refsOf(g).Any(s => arrows.Contains(s.Tag.Trim()) && s.PinPositions().Any(q => net.Any(w => w.Hit(q, 0.05f)))) ||
                            terminalsOf(g).Any(t => terminals.Contains(t.Key) && t.Value.Any(q => net.Any(w => w.Hit(q, 0.05f))))) take(g, net);
                    }
                }
            }
            while (had.Count > before);
            foreach (FollowPlace at in f.Places)
            {
                List<KeyValuePair<SymbolEntity, List<PointF>>> pins = WireTools.PinsOf(at.Page, visible);
                at.Parts = pins.Where(x => !Xref.IsReference(x.Key) && x.Value.Any(q => at.Wires.Any(w => w.Hit(q, 0.05f)))).Select(x => x.Key).ToList();
                at.Ends = WireTools.Ends(pins.Where(x => !Xref.IsReference(x.Key)).ToList(), at.Wires);
                // a component without a tag: its name instead of its file's
                foreach (SymbolEntity s in at.Parts.Where(x => string.IsNullOrEmpty(x.Tag) && x.Def != null))
                    for (int i = 0; i < at.Ends.Count; i++)
                        if (at.Ends[i] == s.Symbol || at.Ends[i].StartsWith(s.Symbol + ":", StringComparison.Ordinal))
                            at.Ends[i] = (s.Def.Name.Get(L.Lang) + "  " + at.Ends[i].Substring(s.Symbol.Length).TrimStart(':')).Trim();
            }
            // the picked page first, then in the project's order
            List<FollowPlace> order = f.Places.OrderBy(x => x.Page == page ? 0 : 1).ThenBy(x => p.Pages.IndexOf(x.Page)).ToList();
            f.Places.Clear();
            f.Places.AddRange(order);
            return f;
        }
    }
}
