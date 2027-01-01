using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Text;

namespace AutomationCad.Core
{
    public enum FrameStyle { None, Solid, Dashed, Dotted, DashDot }

    /// <summary>A machine option (variant). Entities and pages refer to it through their "opt" expression.</summary>
    public class OptionDef
    {
        public string Id = "";
        public LocText Name = new LocText();
        public string Group = "";                       // options with the same group exclude each other
        public string Color = "";                       // colour the parts of this option are drawn in ("" = black)
        public FrameStyle Frame = FrameStyle.Dashed;    // frame drawn around the parts of this option
        public bool Default;                            // active when the project is opened

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["id"] = Id;
            o["name"] = Name.ToJson();
            o.SetIf("group", Group);
            o.SetIf("color", Color);
            o["frame"] = Frame.ToString().ToLowerInvariant();
            o.SetIf("default", Default);
            return o;
        }

        public static OptionDef FromJson(JsonObject o)
        {
            return new OptionDef
            {
                Id = o.Str("id").Trim(),
                Name = LocText.FromJson(o["name"]),
                Group = o.Str("group").Trim(),
                Color = o.Str("color"),
                Frame = Geo.ParseEnum(o.Str("frame"), FrameStyle.Dashed),
                Default = o.Bool("default")
            };
        }
    }

    public struct OptTerm
    {
        public string Id;
        public bool Neg;
    }

    /// <summary>
    /// Option expressions: terms joined with "&amp;". "COOLING" = only with the option, "!COOLING" = only without it.
    /// An empty expression is always true.
    /// </summary>
    public static class OptionExpr
    {
        private static readonly char[] Separators = { '&', ',', ';', ' ', '\t' };

        private static readonly OptTerm[] NoTerms = new OptTerm[0];
        // Expressions are evaluated for every part on every repaint: each text is split only once.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, OptTerm[]> cache =
            new System.Collections.Concurrent.ConcurrentDictionary<string, OptTerm[]>(StringComparer.Ordinal);

        /// <summary>The terms of an expression (shared array: do not change it).</summary>
        private static OptTerm[] Terms(string expr)
        {
            if (string.IsNullOrEmpty(expr)) return NoTerms;
            OptTerm[] terms;
            if (cache.TryGetValue(expr, out terms)) return terms;
            List<OptTerm> list = new List<OptTerm>();
            foreach (string raw in expr.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            {
                bool neg = raw[0] == '!';
                string id = neg ? raw.Substring(1) : raw;
                if (id != "") list.Add(new OptTerm { Id = id, Neg = neg });
            }
            terms = list.ToArray();
            if (cache.Count > 5000) cache.Clear();
            cache[expr] = terms;
            return terms;
        }

        public static List<OptTerm> Parse(string expr)
        {
            return new List<OptTerm>(Terms(expr));
        }

        public static string Format(IEnumerable<OptTerm> terms)
        {
            return string.Join("&", terms.Select(t => (t.Neg ? "!" : "") + t.Id));
        }

        public static string And(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b ?? "";
            if (string.IsNullOrEmpty(b)) return a;
            return a + "&" + b;
        }

        public static bool Eval(string expr, ICollection<string> active)
        {
            foreach (OptTerm t in Terms(expr))
                if (active.Contains(t.Id) == t.Neg) return false;
            return true;
        }

        /// <summary>The option an entity "belongs to" (first positive term). "" when it only excludes options.</summary>
        public static string Primary(string expr)
        {
            foreach (OptTerm t in Terms(expr)) if (!t.Neg) return t.Id;
            return "";
        }

        /// <summary>Sets, negates (state = false) or removes (state = null) one option in an expression.</summary>
        public static string With(string expr, string id, bool? state)
        {
            List<OptTerm> terms = Parse(expr).Where(t => !string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (state != null) terms.Add(new OptTerm { Id = id, Neg = !state.Value });
            return Format(terms);
        }

        public static string Rename(string expr, string oldId, string newId)
        {
            if (string.IsNullOrEmpty(expr)) return "";
            return Format(Parse(expr).Select(t => new OptTerm { Id = string.Equals(t.Id, oldId, StringComparison.OrdinalIgnoreCase) ? newId : t.Id, Neg = t.Neg }));
        }
    }

    /// <summary>The options a project is shown with, kept per project; one opened for the first time shows all of them (or its default ones).</summary>
    public static class OptionView
    {
        public static void Restore(Project p)
        {
            if (p.Options.Count == 0) return;
            JsonObject views = App.Settings.Obj("optionView");
            string key = p.Folder.ToLowerInvariant();
            string v = views != null && views.Has(key) ? views.Str(key) : p.Options.Any(o => o.Default) ? null : "*";
            if (v == null) return;
            p.ShowAllOptions = v == "*";
            if (v == "*") return;
            p.ActiveOptions.Clear();
            foreach (string id in v.Split('+')) if (p.FindOption(id) != null) p.ActiveOptions.Add(id);
        }

        public static void Keep(Project p)
        {
            if (p == null || p.Options.Count == 0 || p.EditOption != "") return;
            JsonObject views = App.Settings.Obj("optionView") ?? new JsonObject();
            string v = p.ShowAllOptions ? "*" : string.Join("+", p.ActiveOptions.OrderBy(x => x)), key = p.Folder.ToLowerInvariant();
            if (views.Has(key) && views.Str(key) == v) return;
            views[key] = v;
            App.Settings["optionView"] = views;
            App.SaveSettings();
        }
    }

    /// <summary>A way to correct a problem. Safe fixes may be applied together with "Apply all safe fixes".</summary>
    public class IssueFix
    {
        public string Text = "";
        public Action Apply;            // changes the project / library
        public string Command = "";     // or: a window the program opens (e.g. "wire-numbers")
        public bool Safe;
    }

    public class Issue
    {
        public bool Error;
        public string PageId = "";
        public string EntityId = "";
        public string Message = "";
        /// <summary>The exact place on the sheet when the part is larger than what is wrong with it (a gap in a long wire); else empty.</summary>
        public RectangleF Near;
        public readonly List<IssueFix> Fixes = new List<IssueFix>();
        public IssueFix Primary { get { return Fixes.Count > 0 ? Fixes[0] : null; } }

        /// <summary>Put aside in this revision of the project (another revision shows it again).</summary>
        public bool Waits(Project p) { string r; return p.Aside.Count > 0 && p.Aside.TryGetValue(Key, out r) && r == p.Revision; }

        /// <summary>What an issue is remembered by when it is put aside for the next revision: its place and the names in it (the same in every language).</summary>
        public string Key
        {
            get
            {
                return PageId + "|" + EntityId + "|" + string.Join(" ", System.Text.RegularExpressions.Regex.Matches(Message, @"[A-Z][A-Z0-9_\-.:/]*\d[A-Z0-9_\-.:/]*").Cast<System.Text.RegularExpressions.Match>()
                    .Select(m => m.Value).Distinct().OrderBy(x => x, StringComparer.Ordinal));
            }
        }
    }

    /// <summary>Checks a project, taking the options into account (what can exist together, what loses its connection).</summary>
    public static class Verifier
    {
        public const int MaxCombinations = 512;
        private static readonly string[] Palette = { "#0A84FF", "#E0245E", "#2E9E4F", "#F08C00", "#A259E6", "#009E9E", "#8B5E3C" };

        private class Item
        {
            public Page Page;
            public SymbolEntity Symbol;
            public string Expr;
        }

        private static void Around(Issue i, PointF a, PointF b)
        {
            i.Near = RectangleF.FromLTRB(Math.Min(a.X, b.X) - 1, Math.Min(a.Y, b.Y) - 1, Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
        }

        private static IssueFix Fix(string text, Action apply, bool safe)
        {
            return new IssueFix { Text = text, Apply = apply, Safe = safe };
        }

        /// <summary>A symbol without a tag in words: its name in the library, not its file name.</summary>
        private static string NameOf(SymbolEntity s) { string n = s.Def == null ? "" : s.Def.Name.Get(L.Lang); return n != "" ? n : s.Symbol; }

        /// <summary>A symbol that is a whole device by itself (a motor, a drive, a sensor), not a part of one like a contact, a coil or a PLC card's half.</summary>
        private static bool IsWholeDevice(SymbolEntity s)
        {
            string c = s.Def == null ? "" : s.Def.Category;
            return new[] { "/Motors", "/Drives", "/Loads", "/Sensors", "/Signalling", "/Power" }.Any(x => c.EndsWith(x, StringComparison.OrdinalIgnoreCase));
        }

        public static List<Issue> Run(Project prj, Library lib)
        {
            List<Issue> issues = new List<Issue>();
            Func<string, string, bool> together = prj.Together();
            HashSet<string> seen = new HashSet<string>();
            Issue dummy = new Issue();
            Func<bool, Page, Entity, string, Issue> add = delegate(bool error, Page pg, Entity e, string msg)
            {
                string key = (pg != null ? pg.Id : "") + "|" + (e != null ? e.Id : "") + "|" + msg;
                if (!seen.Add(key)) return new Issue();          // already reported: fixes added to it are dropped
                Issue issue = new Issue { Error = error, PageId = pg != null ? pg.Id : "", EntityId = e != null ? e.Id : "", Message = msg };
                issues.Add(issue);
                return issue;
            };

            // ----- option definitions
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (OptionDef o in prj.Options.ToList())
            {
                OptionDef opt = o;
                if (o.Id == "" || o.Id.IndexOfAny(new[] { '&', '!', ',', ';', ' ' }) >= 0)
                {
                    Issue issue = add(true, null, null, string.Format(L.T("Option id '{0}' is empty or contains a character that is not allowed (& ! , ; space)."), o.Id));
                    string clean = new string(o.Id.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
                    if (clean == "") clean = "OPTION";
                    while (prj.Options.Any(x => x != opt && string.Equals(x.Id, clean, StringComparison.OrdinalIgnoreCase))) clean += "_";
                    issue.Fixes.Add(Fix(string.Format(L.T("Rename it to '{0}'"), clean), delegate { string old = opt.Id; opt.Id = clean; prj.RenameOption(old, clean); }, true));
                }
                if (!ids.Add(o.Id))
                {
                    Issue issue = add(true, null, null, string.Format(L.T("Option id '{0}' is defined twice."), o.Id));
                    issue.Fixes.Add(Fix(L.T("Remove the second definition"), delegate { prj.Options.Remove(opt); prj.Modified = true; }, true));
                }
            }
            foreach (IGrouping<string, OptionDef> g in prj.Options.Where(o => o.Group != "").GroupBy(o => o.Group))
                if (g.Count(o => o.Default) > 1)
                {
                    List<OptionDef> defaults = g.Where(o => o.Default).ToList();
                    Issue issue = add(true, null, null, string.Format(L.T("Option group '{0}' has more than one default option."), g.Key));
                    foreach (OptionDef keep in defaults)
                    {
                        OptionDef k = keep;
                        issue.Fixes.Add(Fix(string.Format(L.T("Keep only '{0}' as the default"), k.Id),
                            delegate { foreach (OptionDef x in defaults) x.Default = x == k; prj.Modified = true; }, false));
                    }
                }

            // ----- per page / entity checks
            List<Item> symbols = new List<Item>();
            string lastNumeric = "";
            bool orderReported = false;
            Dictionary<string, KeyValuePair<Page, List<SymbolEntity>>> unknownParts = new Dictionary<string, KeyValuePair<Page, List<SymbolEntity>>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<SymbolEntity, Page> pageOf = new Dictionary<SymbolEntity, Page>();
            int ownTexts = 0, leftovers = 0, plainRails = 0;
            List<Page> untidy = new List<Page>();
            Dictionary<Page, int> numberless = new Dictionary<Page, int>();
            foreach (Page pg in prj.Pages)
            {
                Page page = pg;
                if (pg.LoadError != null) { add(true, pg, null, L.T("This page file could not be read:") + " " + pg.LoadError); continue; }
                CheckExpr(prj, pg.Opt, pg, null, add);
                int cut = 0;
                while (cut < pg.Id.Length && char.IsDigit(pg.Id[cut])) cut++;
                if (cut > 0)
                {
                    string numeric = pg.Id.Substring(0, cut);
                    if (lastNumeric != "" && string.CompareOrdinal(numeric.PadLeft(8, '0'), lastNumeric.PadLeft(8, '0')) < 0 && !orderReported)
                    {
                        Issue issue = add(false, pg, null, L.T("Page numbers are not in ascending order."));
                        issue.Fixes.Add(Fix(L.T("Sort the pages by their numbers (numbers stay)"), delegate { prj.SortPagesByNumber(); }, true));
                        issue.Fixes.Add(Fix(L.T("Renumber all pages in their current order (references are updated)"), delegate { prj.RenumberPages(); }, false));
                        orderReported = true;
                    }
                    lastNumeric = numeric;
                }
                foreach (Entity e in pg.Entities)
                {
                    Entity ent = e;
                    CheckExpr(prj, e.Opt, pg, e, add);
                    if (!together(pg.Opt, e.Opt))
                    {
                        Issue issue = add(true, pg, e, string.Format(L.T("Option expression '{0}' can never be true on this page."), e.Opt));
                        issue.Fixes.Add(Fix(L.T("Remove the option condition (the part becomes common)"), delegate { ent.Opt = ""; page.Modified = true; }, false));
                    }

                    SymbolEntity s = e as SymbolEntity;
                    if (s != null)
                    {
                        if (lib.FindSymbol(s.Symbol) == null)
                        {
                            Issue issue = add(true, pg, e, string.Format(L.T("Component '{0}' is not in the library."), s.Symbol));
                            issue.Fixes.Add(Fix(L.T("Delete this part"), delegate { page.Entities.Remove(ent); page.Modified = true; }, false));
                        }
                        if (s.Component != "" && lib.FindComponent(s.Component) == null && Stock.Find(s.Component) == null)
                        {
                            // once per part number, however many devices have it
                            KeyValuePair<Page, List<SymbolEntity>> uses;
                            if (!unknownParts.TryGetValue(s.Component, out uses)) unknownParts[s.Component] = uses = new KeyValuePair<Page, List<SymbolEntity>>(pg, new List<SymbolEntity>());
                            uses.Value.Add(s);
                            pageOf[s] = pg;
                        }
                        symbols.Add(new Item { Page = pg, Symbol = s, Expr = OptionExpr.And(pg.Opt, s.Opt) });
                    }
                    foreach (TextEntity t in e.OwnTexts)
                    if (t.Key != "" && App.FindTranslationIn(prj, lib, t.Key) == null)
                    {
                        TextEntity text = t;
                        Issue issue = add(false, pg, e, string.Format(L.T("Translation key '{0}' does not exist."), t.Key));
                        issue.Fixes.Add(Fix(string.Format(L.T("Add '{0}' to this project's translations"), t.Key), delegate
                        {
                            if (!prj.Translations.ContainsKey(text.Key)) { prj.Translations[text.Key] = new LocText(text.Text); prj.TranslationsModified = true; }
                        }, true));
                        issue.Fixes.Add(Fix(string.Format(L.T("Add '{0}' to the shared translations"), t.Key), delegate
                        {
                            if (!lib.Translations.ContainsKey(text.Key)) { lib.Translations[text.Key] = new LocText(text.Text); lib.SaveTranslations(); }
                        }, false));
                        issue.Fixes.Add(Fix(L.T("Remove the key from this text (keep the text)"), delegate { text.Key = ""; page.Modified = true; }, false));
                    }
                    WireEntity w = e as WireEntity;
                    if (w != null)
                    {
                        WireEntity wire = w;
                        if (w.Points.Count < 2)
                        {
                            Issue issue = add(true, pg, e, L.T("Wire has fewer than two points."));
                            issue.Fixes.Add(Fix(L.T("Delete the wire"), delegate { page.Entities.Remove(ent); page.Modified = true; }, true));
                        }
                        for (int i = 0; i + 1 < w.Points.Count; i++)
                            if (Math.Abs(w.Points[i].X - w.Points[i + 1].X) > 0.01f && Math.Abs(w.Points[i].Y - w.Points[i + 1].Y) > 0.01f)
                            {
                                Issue issue = add(false, pg, e, L.T("Wire has a diagonal segment."));
                                issue.Fixes.Add(Fix(L.T("Straighten it (add corner points)"), delegate
                                {
                                    List<System.Drawing.PointF> pts = new List<System.Drawing.PointF>();
                                    for (int k = 0; k < wire.Points.Count; k++)
                                    {
                                        if (k > 0)
                                        {
                                            System.Drawing.PointF a = wire.Points[k - 1], b = wire.Points[k];
                                            if (Math.Abs(a.X - b.X) > 0.01f && Math.Abs(a.Y - b.Y) > 0.01f) pts.Add(new System.Drawing.PointF(b.X, a.Y));
                                        }
                                        pts.Add(wire.Points[k]);
                                    }
                                    wire.Points.Clear();
                                    wire.Points.AddRange(WireStretch.Normalize(pts));
                                    page.Modified = true;
                                }, true));
                                break;
                            }
                    }
                }

                // wires that run straight through a symbol instead of ending on its pins
                List<WireEntity> pageWires = pg.Entities.OfType<WireEntity>().Where(x => x.Points.Count >= 2).ToList();
                foreach (SymbolEntity sym in pg.Entities.OfType<SymbolEntity>())
                {
                    List<System.Drawing.PointF> pins = sym.PinPositions();
                    if (pins.Count < 2) continue;
                    System.Drawing.RectangleF body = sym.Bounds();
                    foreach (WireEntity wire in pageWires)
                    {
                        if (!together(wire.Opt, sym.Opt)) continue;
                        List<float> hits = new List<float>();
                        foreach (System.Drawing.PointF pin in pins)
                        {
                            float d;
                            float at = WireTools.Param(wire.Points, pin, out d);
                            if (d < 0.05f) hits.Add(at);
                        }
                        hits.Sort();
                        bool through = false;
                        for (int i = 0; i + 1 < hits.Count && !through; i++)
                            if (hits[i + 1] - hits[i] > 0.01f && body.Contains(WireTools.PointAt(wire.Points, (hits[i] + hits[i + 1]) / 2))) through = true;
                        if (!through) continue;
                        SymbolEntity target = sym;
                        Issue issue = add(false, pg, wire, string.Format(L.T("A wire runs straight through {0} instead of ending on its pins."), sym.Tag != "" ? sym.Tag : NameOf(sym)));
                        issue.Fixes.Add(Fix(L.T("Cut the wire at the pins"), delegate
                        {
                            WireTools.BreakUnderSymbol(page, target, x => together(x.Opt, target.Opt));
                            page.Modified = true;
                        }, true));
                    }
                }

                foreach (WireClash c in Connections.Clashes(pg, x => true, together))
                    Around(add(true, pg, c.A, c.B == null ? string.Format(L.T("A wire{0} runs over the connection point {1} and on through the component: move one of them aside (red on the sheet)."), string.IsNullOrEmpty(c.A.Label) ? "" : " (" + c.A.Label + ")", c.Pin.Name) : string.Format(L.T("Two wires{0} lie on one another: move one of them aside (red on the sheet)."),
                        string.IsNullOrEmpty(c.A.Label + c.B.Label) ? "" : " (" + string.Join(", ", new[] { c.A.Label, c.B.Label }.Select(x => string.IsNullOrEmpty(x) ? "-" : x)) + ")")), c.From, c.To);

                // terminals without a wire, one line for each component
                foreach (IGrouping<SymbolEntity, PinPoint> open in Connections.Missing(Connections.Of(pg, x => true)).GroupBy(x => x.Symbol))
                {
                    SymbolEntity part = open.Key;
                    List<PinPoint> free = open.ToList();
                    string names = string.Join(", ", free.Select(x => part.PinName(x.Index)).Where(x => !string.IsNullOrEmpty(x))), who = part.Tag != "" ? part.Tag : NameOf(part);
                    Issue issue = add(false, pg, part, names == "" ? string.Format(L.T("{0} has {1} connection point(s) without a wire (red on the sheet)."), who, free.Count)
                        : string.Format(L.T("{0}: no wire at {1} (red on the sheet)."), who, names));
                    issue.Fixes.Add(Fix(L.T("It stays open on purpose"), delegate { foreach (PinPoint x in free) part.SetLeftOpen(x.Index, true); page.Modified = true; }, false));
                }

                // looks connected and is not: the wire list and the machine's wiring file would miss it
                foreach (WireGap gap in Connections.Gaps(pg, together))
                {
                    WireGap g = gap;
                    string size = Json.Num(Math.Round(g.Size, 1)), number = string.IsNullOrEmpty(g.Wire.Label) ? string.IsNullOrEmpty(g.Other == null ? "" : g.Other.Label) ? "" : g.Other.Label : g.Wire.Label;
                    Issue issue = add(true, pg, g.Wire, g.Broken ? string.Format(L.T("A wire{0} is interrupted: its two ends face each other {1} mm apart."), number == "" ? "" : " (" + number + ")", size)
                        : g.Pin != null ? string.Format(L.T("A wire stops {0} mm beside {1}: it looks connected, but is not."), size, g.Pin.Name)
                        : string.Format(L.T("Two wires{0} stop {1} mm apart: they look connected, but are not."), number == "" ? "" : " (" + number + ")", size));
                    Around(issue, g.From, g.To);
                    issue.Fixes.Add(Fix(g.Pin != null ? L.T("Take the wire to it") : L.T("Join them"), delegate { Connections.Close(page, g); }, !g.Broken));
                }

                int own = LooseTexts.Find(pg).Count + LooseTexts.Descriptions(pg, false) + LooseTexts.FindNotes(pg).Count; int rails = Rails.Candidates(pg).Count, left = LooseTexts.Leftovers(pg).Count;
                if (own + left + rails > 0) { plainRails += rails; ownTexts += own; leftovers += left; untidy.Add(pg); }

                int loose = WireClean.LoosePieces(pg);
                if (loose > 0)
                {
                    Issue issue = add(false, pg, null, string.Format(L.T("{0} piece(s) of wires are plain lines (corners of a converted drawing): the wires are not whole."), loose));
                    issue.Fixes.Add(Fix(L.T("Make them whole wires"), delegate { WireClean.Run(page, true); page.Modified = true; }, true));
                }

                // potentials (wires connected to each other) without any wire number; wires marked "no number needed" do not count
                int unnumbered = WireTools.Nets(pageWires, (x, y) => together(x.Opt, y.Opt))
                    .Count(net => net.All(x => string.IsNullOrEmpty(x.Label)) && net.Any(x => !x.NoNumber));
                if (unnumbered > 0) numberless[pg] = unnumbered;
            }
            int coilCopies = Contacts.Copies(prj).Count + Contacts.Loaded(prj).Count;
            if (coilCopies > 0)
            {
                Issue issue = add(false, null, null, string.Format(L.T("{0} contactor(s) have their coil or part number drawn at the contacts too: it belongs to the coil only."), coilCopies));
                issue.Fixes.Add(new IssueFix { Text = L.T("Tidy up the Drawing..."), Command = "tidy" });
            }
            if (untidy.Count > 0)
            {
                Issue issue = add(false, untidy.Count == 1 ? untidy[0] : null, null, string.Format(L.T("On {0} page(s): {1} text(s) loose beside their component, {2} line(s) hidden under a wire or drawn twice, {3} supply line(s) drawn as an ordinary wire with arrows put by hand."), untidy.Count, ownTexts, leftovers, plainRails));
                issue.Fixes.Add(new IssueFix { Text = L.T("Tidy up the Drawing..."), Command = "tidy" });
            }
            // PLC inputs and outputs whose wire ends before it reaches a component: the wiring file has no device for them
            foreach (IoLine io in IoMap.Build(prj, MachineLink.Of(prj.Folder)).Where(x => x.Fault != ""))
            {
                string who = io.Address + (io.Plc > 1 ? " (PLC" + io.Plc + ")" : "");
                add(true, io.LostOn, io.LostAt, io.Fault == "free" ? string.Format(L.T("{0} has a function text ({1}) but no wire at its terminal."), who, io.TextOf.DisplayText.Replace("\r", "").Replace("\n", " ").Trim())
                    : io.Fault == "strip" ? string.Format(L.T("{0} goes no further than terminal {1}: nothing is connected behind it."), who, ((SymbolEntity)io.LostAt).Tag)
                    : string.Format(L.T("{0} leads to no component: its wire ends open{1}. The wiring list has no device for it."), who,
                        io.LostOn == io.Page ? "" : string.Format(L.T(" (it comes from page {0})"), Xref.Short(io.Page.Id))));
            }

            // a drawing that numbers only some of its wires gets one line for all its pages, not one for each
            foreach (KeyValuePair<Page, int> n in numberless.Count > 5 ? numberless.Take(1) : numberless)
            {
                Issue issue = numberless.Count > 5 ? add(false, null, null, string.Format(L.T("{0} potential(s) on {1} pages have no wire number."), numberless.Values.Sum(), numberless.Count))
                    : add(false, n.Key, null, string.Format(L.T("{0} potential(s) have no wire number."), n.Value));
                issue.Fixes.Add(new IssueFix { Text = L.T("Open wire numbering..."), Command = "wire-numbers" });
            }
            foreach (KeyValuePair<string, KeyValuePair<Page, List<SymbolEntity>>> u in unknownParts)
            {
                List<SymbolEntity> devices = u.Value.Value;
                SymbolEntity first = devices[0];
                string partNo = first.Component;
                List<string> tags = devices.Select(x => x.Tag).Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                string who = tags.Count == 0 ? L.T("no tag") : string.Join(", ", tags.Take(4)) + (tags.Count > 4 ? string.Format(L.T(" and {0} more"), tags.Count - 4) : "");
                Issue issue = add(false, u.Value.Key, first, string.Format(L.T("Component '{0}' ({1}) is not in the component database."), partNo, who));
                issue.Fixes.Add(Fix(string.Format(L.T("Add '{0}' to the component database"), partNo), delegate
                {
                    if (lib.FindComponent(partNo) != null) return;
                    lib.Components.Add(new Component { PartNo = partNo, Symbol = first.Symbol, Category = first.Def != null ? first.Def.Category.Split('/').Last() : "" });
                    lib.SaveComponents();
                }, true));
                issue.Fixes.Add(Fix(devices.Count == 1 ? L.T("Remove the component from this part") : string.Format(L.T("Remove the component from these {0} parts"), devices.Count), delegate
                {
                    foreach (SymbolEntity x in devices) { x.Component = ""; pageOf[x].Modified = true; }
                }, false));
            }

            // ----- designations that must be unique, unless the options make sure the two never exist together
            HashSet<string> allTags = new HashSet<string>(symbols.Select(x => x.Symbol.Tag ?? ""), StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, Item> g in symbols.Where(x => !string.IsNullOrEmpty(x.Symbol.Tag)).GroupBy(x => x.Symbol.Tag, StringComparer.OrdinalIgnoreCase))
            {
                List<Item> list = g.ToList();
                for (int i = 0; i < list.Count; i++)
                    for (int j = i + 1; j < list.Count; j++)
                    {
                        Item a = list[i], b = list[j];
                        if (!together(a.Expr, b.Expr)) continue;    // never together
                        SymbolDef da = a.Symbol.Def, db = b.Symbol.Def;
                        string where = a.Page.Id == b.Page.Id ? "" : " (" + L.T("also on page") + " " + a.Page.Id + ")";
                        if (da != null && db != null && da.Unique && db.Unique)
                        {
                            Issue issue = add(true, b.Page, b.Symbol, string.Format(L.T("Connection number '{0}' is used more than once in the same option combination."), g.Key) + where);
                            string next = WireTools.NextLabel(b.Symbol.Tag, allTags.Contains);
                            if (next != "")
                            {
                                Item item = b;
                                issue.Fixes.Add(Fix(string.Format(L.T("Change it to the next free number '{0}'"), next), delegate
                                {
                                    allTags.Add(next);
                                    item.Symbol.Tag = next;
                                    item.Page.Modified = true;
                                }, false));
                            }
                        }
                        else if (a.Symbol.Component != "" && b.Symbol.Component != "" &&
                                 !string.Equals(a.Symbol.Component, b.Symbol.Component, StringComparison.OrdinalIgnoreCase))
                        {
                            Issue issue = add(true, b.Page, b.Symbol, string.Format(L.T("Device '{0}' has two different components ({1} / {2}) in the same option combination."),
                                g.Key, a.Symbol.Component, b.Symbol.Component) + where);
                            Item x = a, y = b;
                            issue.Fixes.Add(Fix(string.Format(L.T("Use '{0}' for both"), a.Symbol.Component), delegate { y.Symbol.Component = x.Symbol.Component; y.Page.Modified = true; }, false));
                            issue.Fixes.Add(Fix(string.Format(L.T("Use '{0}' for both"), b.Symbol.Component), delegate { x.Symbol.Component = y.Symbol.Component; x.Page.Modified = true; }, false));
                        }
                    }
            }

            // ----- arrows to another page that lead nowhere
            Dictionary<string, List<Xref.Place>> places = Xref.Build(prj);
            foreach (Item x in symbols)
            {
                if (!Xref.IsReference(x.Symbol) || Xref.NameOf(x.Symbol) == "" || !prj.Visible(x.Symbol.Opt) || !prj.ShowAllOptions && !prj.PageActive(x.Page)) continue;
                if (Xref.Shown(places, x.Symbol, x.Page).Count > 0) continue;
                add(false, x.Page, x.Symbol, string.Format(L.T("The arrow '{0}' leads nowhere: nothing in the project has this name."), Xref.NameOf(x.Symbol)));
            }

            // ----- one tag for two different devices (a servo motor and an inverter's motor both M15)
            foreach (IGrouping<string, Item> g in symbols.Where(x => !string.IsNullOrEmpty(x.Symbol.Tag) && IsWholeDevice(x.Symbol)).GroupBy(x => x.Symbol.Tag.TrimStart('-'), StringComparer.OrdinalIgnoreCase))
            {
                Item a = g.First();
                foreach (Item other in g.Skip(1))
                {
                    if (other.Page == a.Page && other.Symbol.Symbol == a.Symbol.Symbol && Geo.Dist(new System.Drawing.PointF(a.Symbol.X, a.Symbol.Y), new System.Drawing.PointF(other.Symbol.X, other.Symbol.Y)) < 1) continue;
                    if (!together(a.Expr, other.Expr)) continue;
                    Item b = other;
                    Issue issue = add(false, b.Page, b.Symbol, string.Format(L.T("Tag '{0}' is on two devices: {1} (page {2}) and {3} (page {4})."), b.Symbol.Tag,
                        a.Symbol.Def.Name.Get(L.Lang), Xref.Short(a.Page.Id), b.Symbol.Def.Name.Get(L.Lang), Xref.Short(b.Page.Id)));
                    string next = WireTools.NextLabel(b.Symbol.Tag, allTags.Contains);
                    if (next != "") issue.Fixes.Add(Fix(string.Format(L.T("Call this one '{0}' (the next free tag)"), next), delegate { allTags.Add(next); b.Symbol.Tag = next; b.Page.Modified = true; }, false));
                }
            }

            // ----- connections that exist in the complete drawing but are lost in some option combination
            List<HashSet<string>> combos = prj.Combinations(MaxCombinations);
            if (combos == null)
            {
                add(false, null, null, string.Format(L.T("More than {0} option combinations: only the current combination is checked for lost connections."), MaxCombinations));
                combos = new List<HashSet<string>> { new HashSet<string>(prj.ActiveOptions) };
            }
            // key = page | entity | text; value = the combinations in which it happens (reported as one line)
            Dictionary<string, List<string>> lost = new Dictionary<string, List<string>>();
            Dictionary<string, KeyValuePair<Page, Entity>> lostWhere = new Dictionary<string, KeyValuePair<Page, Entity>>();
            Dictionary<string, string> lostCondition = new Dictionary<string, string>();       // option of the part(s) the connection depends on
            Action<Page, Entity, string, string, string> addLost = delegate(Page pg, Entity e, string text, string combination, string condition)
            {
                string key = pg.Id + "|" + e.Id + "|" + text;
                List<string> names;
                if (!lost.TryGetValue(key, out names))
                {
                    lost[key] = names = new List<string>();
                    lostWhere[key] = new KeyValuePair<Page, Entity>(pg, e);
                    lostCondition[key] = condition;
                }
                if (!names.Contains(combination)) names.Add(combination);
            };
            foreach (Page pg in prj.Pages)
            {
                if (pg.LoadError != null) continue;
                if (!pg.Entities.Any(e => e.Opt != "")) continue;      // nothing optional on this page
                List<WireEntity> allWires = pg.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
                List<KeyValuePair<SymbolEntity, List<System.Drawing.PointF>>> allPins = WireTools.PinsOf(pg, x => true);
                System.Drawing.RectangleF[] boxes = allWires.Select(w => System.Drawing.RectangleF.Inflate(Geo.BoundsOf(w.Points), 0.1f, 0.1f)).ToArray();
                // which parts exist in which combination: the few different conditions of the page
                var there = combos.Where(c => OptionExpr.Eval(pg.Opt, c)).Select(c => new
                {
                    Name = c.Count == 0 ? L.T("no option") : string.Join("+", c.OrderBy(x => x)),
                    On = pg.Entities.Select(e => e.Opt ?? "").Distinct().ToDictionary(o => o, o => OptionExpr.Eval(o, c))
                }).ToList();
                foreach (WireEntity w in allWires)
                    foreach (System.Drawing.PointF end in new[] { w.Points[0], w.Points[w.Points.Count - 1] })
                    {
                        List<Entity> to = Targets(end, w, allWires, boxes, allPins);
                        if (to.Count == 0 || to.Any(x => (x.Opt ?? "") == "" || x.Opt == w.Opt)) continue;       // it is there whenever the wire is
                        foreach (var c in there)
                            if (c.On[w.Opt ?? ""] && !to.Any(x => c.On[x.Opt ?? ""]))
                                addLost(pg, w, string.Format(L.T("Wire end at ({0}, {1}) loses its connection with:"), Json.Num(end.X), Json.Num(end.Y)), c.Name, CommonCondition(to));
                    }
                // (an input or output of a PLC card that only an option uses is simply free without it)
                foreach (KeyValuePair<SymbolEntity, List<System.Drawing.PointF>> sp in allPins)
                {
                    SymbolEntity s = sp.Key;
                    if (s.Def != null && s.Def.Category.IndexOf("PLC", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    foreach (System.Drawing.PointF pin in sp.Value)
                    {
                        List<Entity> ends = allWires.Where(x => Geo.Dist(x.Points[0], pin) < 0.05f || Geo.Dist(x.Points[x.Points.Count - 1], pin) < 0.05f).Cast<Entity>().ToList();
                        if (ends.Count == 0 || ends.Any(x => (x.Opt ?? "") == "" || x.Opt == s.Opt)) continue;
                        foreach (var c in there)
                            if (c.On[s.Opt ?? ""] && !ends.Any(x => c.On[x.Opt ?? ""]))
                                addLost(pg, s, string.Format(L.T("A pin of {0} at ({1}, {2}) loses its wire with:"),
                                    s.Tag == "" ? s.Symbol : s.Tag, Json.Num(pin.X), Json.Num(pin.Y)), c.Name, CommonCondition(ends));
                    }
                }
            }
            foreach (KeyValuePair<string, List<string>> kv in lost)
            {
                string text = kv.Key.Substring(kv.Key.IndexOf('|', kv.Key.IndexOf('|') + 1) + 1);
                string names = string.Join(", ", kv.Value.Take(3)) + (kv.Value.Count > 3 ? " (+" + (kv.Value.Count - 3) + ")" : "");
                Page page = lostWhere[kv.Key].Key;
                Entity ent = lostWhere[kv.Key].Value;
                Issue issue = add(false, page, ent, text + " " + names);
                string condition = lostCondition[kv.Key];
                if (condition != null)
                {
                    string combined = Merge(ent.Opt, condition);
                    if (combined != ent.Opt && together(page.Opt, combined))
                        issue.Fixes.Add(Fix(string.Format(ent is WireEntity
                                ? L.T("Show this wire only when the part it connects to exists (option: {0})")
                                : L.T("Show this part only when its wire exists (option: {0})"), combined),
                            delegate { ent.Opt = combined; page.Modified = true; }, false));
                }
            }
            CheckCables(prj, add);
            return issues.OrderByDescending(i => i.Error).ToList();
        }

        /// <summary>Cables: every cable of a wire is defined, every wire in a cable has a core, a core is used for one connection only,
        /// and a cable does not use more cores than it has.</summary>
        private static void CheckCables(Project prj, Func<bool, Page, Entity, string, Issue> add)
        {
            Dictionary<string, List<string>> coreUse = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> undefined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Page pg in prj.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "") continue;
                List<WireEntity> wires = pg.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
                if (!wires.Any(w => w.Cable != "")) continue;
                List<List<WireEntity>> nets = WireTools.Nets(wires);
                for (int n = 0; n < nets.Count; n++)
                    foreach (WireEntity w in nets[n].Where(x => x.Cable != ""))
                    {
                        string tag = w.Cable;
                        if (!prj.Cables.Any(c => string.Equals(c.Tag, tag, StringComparison.OrdinalIgnoreCase)))
                        {
                            Issue issue = add(false, pg, w, string.Format(L.T("Cable {0} is not defined (Tools > Cables)."), tag));
                            if (undefined.Add(tag))
                                issue.Fixes.Add(Fix(string.Format(L.T("Define cable {0}"), tag), delegate
                                {
                                    if (!prj.Cables.Any(c => string.Equals(c.Tag, tag, StringComparison.OrdinalIgnoreCase))) { prj.Cables.Add(new CableDef { Tag = tag }); prj.Modified = true; }
                                }, true));
                        }
                        if (w.Core == "") { add(false, pg, w, string.Format(L.T("A wire in cable {0} has no core (property Core)."), tag)); continue; }
                        string key = tag + "\u0001" + w.Core, place = pg.Id + "#" + n;
                        List<string> list;
                        if (!coreUse.TryGetValue(key, out list)) coreUse[key] = list = new List<string>();
                        if (!list.Contains(place)) list.Add(place);
                        if (list.Count == 2)
                            add(false, pg, w, string.Format(L.T("Core {1} of cable {0} is used for two different connections (pages {2})."), tag, w.Core,
                                string.Join(", ", list.Select(x => x.Substring(0, x.IndexOf('#'))).Distinct())));
                    }
            }
            foreach (CableDef c in prj.Cables)
            {
                if (c.Cores <= 0) continue;
                int used = Reports.CoresUsed(prj, c.Tag);
                if (used > c.Cores) add(false, null, null, string.Format(L.T("Cable {0} has {1} cores but {2} are used."), c.Tag, c.Cores, used));
            }
        }

        /// <summary>Parts a wire end is connected to in the complete drawing.</summary>
        private static List<Entity> Targets(System.Drawing.PointF end, WireEntity self, List<WireEntity> wires, System.Drawing.RectangleF[] boxes,
            List<KeyValuePair<SymbolEntity, List<System.Drawing.PointF>>> pins)
        {
            List<Entity> list = new List<Entity>();
            foreach (KeyValuePair<SymbolEntity, List<System.Drawing.PointF>> s in pins)
                foreach (System.Drawing.PointF p in s.Value)
                    if (Math.Abs(p.X - end.X) < 0.05f && Geo.Dist(p, end) < 0.05f) { list.Add(s.Key); break; }
            for (int i = 0; i < wires.Count; i++)
                if (wires[i] != self && boxes[i].Contains(end) && wires[i].Hit(end, 0.05f)) list.Add(wires[i]);
            return list;
        }

        /// <summary>The option expression all these parts share, or null when they differ or have none.</summary>
        private static string CommonCondition(List<Entity> parts)
        {
            if (parts.Count == 0) return null;
            string first = parts[0].Opt ?? "";
            if (first == "" || parts.Any(p => !string.Equals(p.Opt ?? "", first, StringComparison.OrdinalIgnoreCase))) return null;
            return first;
        }

        /// <summary>Both expressions together, without repeating a term.</summary>
        private static string Merge(string a, string b)
        {
            List<OptTerm> terms = OptionExpr.Parse(a);
            foreach (OptTerm t in OptionExpr.Parse(b))
                if (!terms.Any(x => string.Equals(x.Id, t.Id, StringComparison.OrdinalIgnoreCase) && x.Neg == t.Neg)) terms.Add(t);
            return OptionExpr.Format(terms);
        }

        private static void CheckExpr(Project prj, string expr, Page pg, Entity e, Func<bool, Page, Entity, string, Issue> add)
        {
            foreach (OptTerm t in OptionExpr.Parse(expr))
                if (prj.FindOption(t.Id) == null)
                {
                    string id = t.Id;
                    Issue issue = add(true, pg, e, string.Format(L.T("Option '{0}' is used but not defined in the project."), t.Id));
                    issue.Fixes.Add(Fix(string.Format(L.T("Add option '{0}' to the project"), id), delegate
                    {
                        if (prj.FindOption(id) != null) return;
                        prj.Options.Add(new OptionDef { Id = id, Color = Palette[prj.Options.Count % Palette.Length], Frame = FrameStyle.Dashed });
                        prj.Modified = true;
                    }, true));
                    if (e != null)
                        issue.Fixes.Add(Fix(string.Format(L.T("Remove '{0}' from this part"), id), delegate { e.Opt = OptionExpr.With(e.Opt, id, null); pg.Modified = true; }, false));
                    else
                        issue.Fixes.Add(Fix(string.Format(L.T("Remove '{0}' from this page"), id), delegate { pg.Opt = OptionExpr.With(pg.Opt, id, null); pg.Modified = true; prj.Modified = true; }, false));
                }
        }
    }
}
