using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AutomationCad.Core
{
    /// <summary>One PLC input or output as it is drawn: the terminal of a card, what is wired to it, its function text.</summary>
    public class IoLine
    {
        public int Plc = 1;
        public string Address = "";
        public string Terminal = "";                   // its name on the card (X31 on a card that starts at X40)
        public Page Page;
        public SymbolEntity Card;                      // the PLC card, or the single plc_input / plc_output symbol
        public PointF Pin;
        public Page DevicePage;                        // the device is on another page (an arrow leads there); null: on this one
        public SymbolEntity Device;                    // the first device on the wire (null: a free terminal)
        public readonly List<SymbolEntity> Through = new List<SymbolEntity>();      // the terminals in between
        public readonly List<WireEntity> Wires = new List<WireEntity>();            // the wires from the card to the device
        public string Wire = "";                       // the wire number
        public TextEntity Loose;                       // a single symbol's function text (a text on the page)
        // what is wrong with its connection: "open" its wire ends open, "strip" it goes no further than a strip terminal, "free" it has a
        // function text and nothing is connected - with the page and the part where it is seen
        public string Fault = "";
        public Page LostOn;
        public Entity LostAt;
        public bool IsInput { get { return Address.StartsWith("X"); } }
        public bool IsCard { get { return Card.Def != null && Card.Def.Pins.Count > 2; } }
        public string Key { get { return Plc + "|" + Address; } }
        public string Opt { get { return Device != null && Device.Opt != "" ? Device.Opt : Page.Opt; } }
        public TextEntity TextOf { get { return IsCard ? Card.FieldText(Terminal) : Loose; } }
        public bool Free { get { return Device == null && Through.Count == 0 && Wires.Count == 0; } }

        /// <summary>The function text in a language of the project.</summary>
        public string Text(Project p, string lang)
        {
            TextEntity t = TextOf;
            if (t == null) return "";
            if (!string.IsNullOrEmpty(t.Key))
            {
                LocText l = App.FindTranslation(t.Key);
                if (l != null) return l.GetExact(lang);
            }
            return lang == p.Languages[0] || string.IsNullOrEmpty(t.Key) && lang == IoMap.TextLang(p) ? t.Text ?? "" : "";
        }
    }

    /// <summary>
    /// The PLC inputs and outputs of a drawing, read from its pages with their addresses (the cards counted as the Automation
    /// Suite counts them), and the changes made to them as a list: a text, a device, a wire number, a new device at a free
    /// terminal, one taken away. Call BeginChanges / EndChanges of the project around them, so they can be undone.
    /// </summary>
    public static class IoMap
    {
        private static readonly Regex PinName = new Regex("^([XY])([0-7]{1,3})$");
        private static readonly Regex PointTag = new Regex(@"^([XY])([0-7]{1,4})(?:@(\d+))?$", RegexOptions.IgnoreCase);
        private static readonly Regex TerminalTag = new Regex(@"^-?([A-Za-z]*\d*):(\d+[A-Za-z]?)(\.\d+)?$");
        private const float Tol = 0.3f;

        /// <summary>The language of texts without a translation key: the drawing's Turkish when it has one, else its first.</summary>
        public static string TextLang(Project p) { return p.Languages.Contains("tr") ? "tr" : p.Languages[0]; }

        public static List<IoLine> Build(Project p, MachineLink machine)
        {
            List<IoLine> lines = new List<IoLine>();
            if (p == null) return lines;
            int station = 0;
            string cpuModel = null;
            Dictionary<string, long> next = new Dictionary<string, long> { { "X", 0 }, { "Y", 0 } };
            HashSet<string> extensions = new HashSet<string>();
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "") continue;
                List<SymbolEntity> syms = pg.Entities.OfType<SymbolEntity>().Where(s => s.Def != null).ToList();
                List<IoLine> here = new List<IoLine>();
                foreach (SymbolEntity s in syms.Where(x => x.Def.Pins.Count(q => PinName.IsMatch(q.Name)) >= 4).OrderBy(x => x.X))
                {
                    List<PinDef> pins = s.Def.Pins.Where(q => PinName.IsMatch(q.Name)).ToList();
                    Match cpu = Regex.Match(s.Component + " " + s.Symbol.Replace('_', '-'), @"FX5UC?J?-\d+M[A-Z]*", RegexOptions.IgnoreCase);
                    HashSet<string> kinds = new HashSet<string>(pins.Select(q => q.Name.Substring(0, 1)));
                    if (cpu.Success)
                    {
                        string model = cpu.Value.ToUpperInvariant();
                        if (station == 0 || kinds.Overlaps(extensions) || cpuModel != null && model.Substring(0, 6) != cpuModel.Substring(0, 6))
                        { station++; next["X"] = 0; next["Y"] = 0; extensions.Clear(); }
                        cpuModel = model;
                    }
                    else extensions.UnionWith(kinds);
                    if (station == 0) station = 1;
                    foreach (string kind in kinds)
                    {
                        List<PinDef> mine = pins.Where(q => q.Name.StartsWith(kind)).ToList();
                        List<long> no = mine.Select(q => Convert.ToInt64(q.Name.Substring(1), 8)).ToList();
                        if (!cpu.Success) { long first = no.Min() / 8 * 8; no = no.Select(x => x - first).ToList(); }
                        long start = cpu.Success ? 0 : next[kind];
                        int plc = station;
                        KeyValuePair<int, string> set;
                        if (machine != null && machine.Cards.TryGetValue(pg.Id + "|" + kind, out set))
                        {
                            Match m = PointTag.Match(set.Value);
                            if (m.Success) start = Convert.ToInt64(m.Groups[2].Value, 8);
                            plc = set.Key;
                        }
                        if (plc == station) next[kind] = Math.Max(next[kind], (start + no.Max() + 1 + 7) / 8 * 8);
                        for (int i = 0; i < mine.Count; i++)
                            here.Add(new IoLine { Plc = plc, Address = kind + Convert.ToString(start + no[i], 8), Terminal = mine[i].Name, Page = pg, Card = s, Pin = s.ToPage(mine[i].X, mine[i].Y) });
                    }
                }
                foreach (SymbolEntity s in syms.Where(x => x.Symbol == "plc_input" || x.Symbol == "plc_output"))
                {
                    Match m = PointTag.Match(s.Tag ?? "");
                    if (!m.Success) m = PointTag.Match(s.Description ?? "");
                    if (!m.Success) continue;
                    string num = Convert.ToString(Convert.ToInt64(m.Groups[2].Value, 8), 8);
                    IoLine l = new IoLine { Plc = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : Math.Max(1, station), Address = m.Groups[1].Value.ToUpperInvariant() + num, Terminal = "", Page = pg, Card = s, Pin = s.PinPositions().FirstOrDefault() };
                    l.Loose = pg.Entities.OfType<TextEntity>().Where(t => Math.Abs(t.X - s.X) <= 4 && t.Y > s.Y && t.Y - s.Y < 60 && t.Size >= 2.2f).OrderBy(t => t.Y).FirstOrDefault();
                    here.Add(l);
                }
                if (here.Count == 0) continue;
                Follow(pg, here, syms);
                lines.AddRange(here);
            }
            // a terminal with a function and no wire; one whose line stops at the strip
            foreach (IoLine l in lines.Where(x => x.Device == null && x.IsCard))
                if (l.Free && l.TextOf != null && l.TextOf.DisplayText.Trim() != "" && l.TextOf.Key != "SPARE" && l.TextOf.Key != "YEDEK") { l.Fault = "free"; l.LostOn = l.Page; l.LostAt = l.Card; }
                else if (l.Through.Count > 0) { l.Fault = "strip"; l.LostOn = l.Page; l.LostAt = l.Through[l.Through.Count - 1]; }
            // a line that goes on to another page with an arrow (an inverter's start signal): the device there
            List<IoLine> open = lines.Where(l => l.Device == null && l.Wires.Count > 0).ToList();
            if (open.Count == 0) return lines;
            Dictionary<string, List<KeyValuePair<Page, SymbolEntity>>> arrows = new Dictionary<string, List<KeyValuePair<Page, SymbolEntity>>>(StringComparer.OrdinalIgnoreCase);
            foreach (Page pg in p.Pages.Where(x => x.LoadError == null && x.Generated == ""))
                foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>().Where(x => !string.IsNullOrEmpty(x.Tag) && Xref.IsReference(x)))
                {
                    if (!arrows.ContainsKey(s.Tag)) arrows[s.Tag] = new List<KeyValuePair<Page, SymbolEntity>>();
                    arrows[s.Tag].Add(new KeyValuePair<Page, SymbolEntity>(pg, s));
                }
            foreach (IoLine l in open)
            {
                SymbolEntity arrow = l.Page.Entities.OfType<SymbolEntity>().FirstOrDefault(s => !string.IsNullOrEmpty(s.Tag) && Xref.IsReference(s) && s.PinPositions().Any(q => l.Wires.Any(w => w.Hit(q, 0.1f))));
                if (arrow == null) { Lost(l, l.Page, l.Wires); continue; }
                l.Fault = ""; l.LostOn = null; l.LostAt = null;
                if (!char.IsDigit(arrow.Tag[0]) || arrows[arrow.Tag].Count > 4) continue;      // a supply line is not followed
                if (l.Wire == "") l.Wire = arrow.Tag;
                foreach (KeyValuePair<Page, SymbolEntity> to in arrows[arrow.Tag].Where(x => x.Value != arrow))
                {
                    IoLine there = new IoLine { Page = to.Key, Card = to.Value, Pin = to.Value.PinPositions().FirstOrDefault() };
                    Follow(to.Key, new List<IoLine> { there }, to.Key.Entities.OfType<SymbolEntity>().Where(s => s.Def != null).ToList());
                    if (there.Device == null) { if (l.LostOn == null) Lost(l, to.Key, there.Wires); continue; }
                    l.Device = there.Device; l.DevicePage = to.Key; l.LostOn = null; l.LostAt = null; l.Fault = "";
                    break;
                }
            }
            return lines;
        }

        /// <summary>A wire that ends on nothing on this page (one that ends on a component without a tag, or a free arrow, is not lost).</summary>
        private static void Lost(IoLine l, Page page, List<WireEntity> wires)
        {
            List<PointF> open = Drawing.Renderer.OpenEnds(page, e => true);
            WireEntity w = wires.FirstOrDefault(x => open.Any(q => Geo.Dist(q, x.Points[0]) < 0.05f || Geo.Dist(q, x.Points[x.Points.Count - 1]) < 0.05f));
            if (w == null) return;
            l.Fault = "open";
            l.LostOn = page;
            l.LostAt = w;
        }

        private static bool Near(PointF a, PointF b) { return Math.Abs(a.X - b.X) < Tol && Math.Abs(a.Y - b.Y) < Tol; }

        private static bool IsTerminal(SymbolEntity s)
        {
            return TerminalTag.IsMatch(s.Tag ?? "") || s.Symbol.StartsWith("terminal", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>From each terminal of the cards along the wires, through strip terminals, to the first device.</summary>
        private static void Follow(Page pg, List<IoLine> lines, List<SymbolEntity> syms)
        {
            List<WireEntity> wires = pg.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && w.Label != "24V" && w.Label != "0V").ToList();
            List<List<WireEntity>> nets = WireTools.Nets(wires);
            Dictionary<SymbolEntity, List<PointF>> pins = syms.ToDictionary(s => s, s => s.PinPositions());
            foreach (IoLine l in lines)
            {
                PointF at = l.Pin;
                HashSet<object> done = new HashSet<object> { l.Card };
                for (int step = 0; step < 8; step++)
                {
                    List<WireEntity> net = nets.FirstOrDefault(n => !done.Contains(n) && n.Any(w => w.Hit(at, 0.1f)));
                    if (net != null)
                    {
                        done.Add(net);
                        l.Wires.AddRange(net);
                        WireEntity named = net.FirstOrDefault(w => w.Label != "");
                        if (l.Wire == "" && named != null) l.Wire = named.Label;
                    }
                    List<SymbolEntity> on = syms.Where(s => !done.Contains(s) && s.Tag != "" && !Xref.IsReference(s) && pins[s].Any(q => Near(q, at) || net != null && net.Any(w => w.Hit(q, 0.1f)))).ToList();
                    SymbolEntity dev = on.FirstOrDefault(s => !IsTerminal(s) && s.Symbol != "plc_input" && s.Symbol != "plc_output" && !lines.Any(x => x.Card == s));
                    if (dev != null)
                    {
                        l.Device = dev;
                        if (l.Wire != "") break;
                        // a device drawn down to the card: the number of the strip terminal standing on its line
                        SymbolEntity on2 = syms.Where(s => Math.Abs(s.X - l.Pin.X) < 0.5f && TerminalTag.IsMatch(s.Tag ?? "") && (s.Y - l.Pin.Y) * (s.Y - dev.Y) < 0).OrderBy(s => Math.Abs(s.Y - l.Pin.Y)).FirstOrDefault();
                        if (on2 != null) { l.Wire = TerminalTag.Match(on2.Tag).Groups[2].Value; l.Through.Add(on2); }
                        break;
                    }
                    SymbolEntity term = on.FirstOrDefault(IsTerminal);
                    if (term == null) break;
                    done.Add(term);
                    l.Through.Add(term);
                    if (l.Wire == "") { Match m = TerminalTag.Match(term.Tag); if (m.Success) l.Wire = m.Groups[2].Value; }
                    List<PointF> other = pins[term].Where(q => !Near(q, at) && !(net != null && net.Any(w => w.Hit(q, 0.1f)))).ToList();
                    if (other.Count == 0) break;
                    at = other[0];
                }
            }
        }

        // ================================================================== changes

        /// <summary>Writes the function text of a terminal in one language; the project's own translation keeps the others.</summary>
        public static void SetText(Project p, IoLine l, string lang, string text)
        {
            text = (text ?? "").Trim().Replace(" / ", "\n");
            if (text.IndexOf('\n') < 0 && text.Length > 22) text = PlcIo.Wrap(text, 20, 4);
            TextEntity t = l.TextOf;
            if (t == null)
            {
                if (l.IsCard) { l.Card.SetField(l.Terminal, "", ""); t = l.Card.FieldText(l.Terminal); }
                else
                {
                    l.Loose = t = new TextEntity { X = l.Card.X + 2, Y = l.Card.Y + 18, Size = 2.5f, Id = l.Page.NewId() };
                    l.Page.Entities.Add(t);
                }
            }
            string plain = TextLang(p);
            if (string.IsNullOrEmpty(t.Key) && (lang == plain || p.Languages.Count < 2)) { t.Text = text; return; }
            LocText own;
            if (string.IsNullOrEmpty(t.Key) || !p.Translations.TryGetValue(t.Key, out own) || Uses(p, t.Key) > 1)
            {
                // a text of its own for this terminal: the shared text stays as it is for the others
                LocText from = string.IsNullOrEmpty(t.Key) ? null : App.FindTranslation(t.Key);
                own = new LocText();
                foreach (string g in p.Languages) { string v = from != null ? from.GetExact(g) : g == plain ? t.Text : ""; if (v != "") own.Set(g, v); }
                string key = "IO_" + (l.Plc > 1 ? l.Plc + "_" : "") + l.Address, k = key;
                for (int i = 2; App.FindTranslation(k) != null || p.Translations.ContainsKey(k); i++) k = key + "_" + i;
                p.Translations[k] = own;
                t.Key = k;
            }
            own.Set(lang, text);
            if (lang == plain) t.Text = text;
            p.TranslationsModified = true;
        }

        private static int Uses(Project p, string key)
        {
            return p.Pages.Where(g => g.LoadError == null && g.Generated == "").Sum(g => g.Entities.SelectMany(e => e.OwnTexts).Count(t => t.Key == key));
        }

        /// <summary>The wire number of a terminal: the number of the strip terminal it goes through and of the wires' labels.</summary>
        public static void SetWire(IoLine l, string number)
        {
            number = (number ?? "").Trim();
            string old = l.Wire;
            SymbolEntity term = l.Through.FirstOrDefault(s => { Match m = TerminalTag.Match(s.Tag); return m.Success && m.Groups[2].Value == old; });
            if (term != null && number != "") term.Tag = term.Tag.Substring(0, term.Tag.IndexOf(':') + 1) + number;
            List<WireEntity> named = l.Wires.Where(w => w.Label != "" && w.Label == old).ToList();
            foreach (WireEntity w in named) w.Label = number;
            if (named.Count == 0 && term == null && l.Wires.Count > 0) l.Wires[0].Label = number;
            l.Wire = number;
        }

        /// <summary>
        /// Draws a device at a free terminal as it is drawn at the nearest used one of the same card: the same component with the
        /// same strip terminal on its wire and the same supply lines. False when the card has no example to follow.
        /// </summary>
        public static bool Add(Project p, IoLine l, List<IoLine> all, string tag, string symbol = "")
        {
            if (!l.Free) return false;
            List<IoLine> like = all.Where(x => x.Card == l.Card && x.Device != null && x.Wires.Count > 0 && x.IsInput == l.IsInput && Math.Abs(x.Device.X - x.Pin.X) < 25).ToList();
            string letters = Regex.Match(tag ?? "", "^-?[A-Za-z]+").Value.TrimStart('-');
            IoLine ex = like.OrderBy(x => letters != "" && Regex.Match(x.Device.Tag, "^-?[A-Za-z]+").Value.TrimStart('-').Equals(letters, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                            .ThenBy(x => x.Device.Def.Pins.Count).ThenBy(x => Math.Abs(x.Pin.X - l.Pin.X)).FirstOrDefault();
            if (ex == null) return false;
            float dx = l.Pin.X - ex.Pin.X;
            Page pg = l.Page;
            SymbolEntity dev = new SymbolEntity { Symbol = symbol != "" ? symbol : ex.Device.Symbol, X = ex.Device.X + dx, Y = ex.Device.Y, Rot = ex.Device.Rot, Mirror = ex.Device.Mirror, Component = ex.Device.Component, Opt = l.Page.Opt == "" ? "" : "" };
            if (dev.Def == null) return false;
            dev.Tag = !string.IsNullOrEmpty(tag) ? tag : FreeTag(p, ex.Device.Tag);
            // which pin of the example is on its signal wire
            List<PointF> exPins = ex.Device.PinPositions();
            int signal = exPins.FindIndex(q => ex.Wires.Any(w => w.Hit(q, 0.1f)) || Near(q, ex.Pin) || ex.Through.Any(t => t.PinPositions().Any(z => Near(z, q))));
            if (signal < 0) return false;
            Put(pg, dev);
            PointF at = l.Pin;
            List<PointF> devPins = dev.PinPositions();
            foreach (SymbolEntity t in ex.Through)
            {
                SymbolEntity n = new SymbolEntity { Symbol = t.Symbol, X = t.X + dx, Y = t.Y, Rot = t.Rot, Mirror = t.Mirror, Component = t.Component };
                int cut = (t.Tag ?? "").IndexOf(':');
                n.Tag = cut > 0 ? FreeTag(p, t.Tag) : t.Tag;
                Put(pg, n);
                List<PointF> q = n.PinPositions().OrderBy(z => Geo.Dist(z, at)).ToList();
                if (q.Count == 0) continue;
                Wire(pg, at, q[0]);
                at = q[q.Count - 1];
            }
            Wire(pg, at, devPins[signal]);
            // the other pins go to the lines the example's pins are on
            List<WireEntity> wires = pg.Entities.OfType<WireEntity>().ToList();
            for (int i = 0; i < devPins.Count && i < exPins.Count; i++)
            {
                if (i == signal) continue;
                float? y = Supply(pg, wires, exPins[i], devPins[i].X);
                if (y != null) Wire(pg, devPins[i], new PointF(devPins[i].X, y.Value));
            }
            return true;
        }

        /// <summary>The height of the long horizontal line a pin is fed from (through strip terminals), over the given x.</summary>
        private static float? Supply(Page pg, List<WireEntity> wires, PointF pin, float x)
        {
            List<List<WireEntity>> nets = WireTools.Nets(wires);
            PointF at = pin;
            HashSet<object> done = new HashSet<object>();
            Queue<PointF> todo = new Queue<PointF>();
            todo.Enqueue(at);
            for (int guard = 0; todo.Count > 0 && guard < 60; guard++)
            {
                PointF q = todo.Dequeue();
                foreach (List<WireEntity> net in nets.Where(n => !done.Contains(n) && n.Any(w => w.Hit(q, 0.1f))).ToList())
                {
                    done.Add(net);
                    foreach (WireEntity w in net)
                        for (int i = 0; i + 1 < w.Points.Count; i++)
                        {
                            PointF a = w.Points[i], b = w.Points[i + 1];
                            if (Math.Abs(a.Y - b.Y) < 0.05f && Math.Abs(a.X - b.X) > 150 && x >= Math.Min(a.X, b.X) && x <= Math.Max(a.X, b.X)) return a.Y;
                        }
                    foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>().Where(s => !done.Contains(s) && IsTerminal(s)))
                    {
                        List<PointF> sp = s.PinPositions();
                        if (!sp.Any(z => net.Any(w => w.Hit(z, 0.1f)))) continue;
                        done.Add(s);
                        foreach (PointF z in sp) todo.Enqueue(z);
                    }
                }
            }
            return null;
        }

        private static void Put(Page pg, Entity e) { e.Id = pg.NewId(); pg.Entities.Add(e); }

        private static void Wire(Page pg, PointF a, PointF b)
        {
            if (Geo.Dist(a, b) < 0.1f) return;
            WireEntity w = new WireEntity();
            w.Points.Add(a);
            if (Math.Abs(a.X - b.X) > 0.05f && Math.Abs(a.Y - b.Y) > 0.05f) { float y = (a.Y + b.Y) / 2; w.Points.Add(new PointF(a.X, y)); w.Points.Add(new PointF(b.X, y)); }
            w.Points.Add(b);
            Put(pg, w);
        }

        /// <summary>The next free tag like this one: SN43 -> SN44, the first number after it that is not used.</summary>
        public static string FreeTag(Project p, string like)
        {
            Match m = Regex.Match(like ?? "", @"^(.*?)(\d+)([^\d]*)$");
            if (!m.Success) return (like ?? "") + "1";
            HashSet<string> used = new HashSet<string>(p.Pages.SelectMany(g => g.Entities.OfType<SymbolEntity>()).Select(s => s.Tag ?? ""), StringComparer.OrdinalIgnoreCase);
            int n = int.Parse(m.Groups[2].Value);
            while (used.Contains(m.Groups[1].Value + n)) n++;
            return m.Groups[1].Value + n;
        }

        /// <summary>Takes the device off a terminal: the device, its strip terminals and the wires that only it uses.</summary>
        public static void Clear(IoLine l)
        {
            Page pg = l.Page;
            List<PointF> ends = new List<PointF>();
            if (l.DevicePage != null) return;                // it belongs to another page: taken away there
            if (l.Device != null) ends.AddRange(l.Device.PinPositions());
            foreach (SymbolEntity s in l.Through) { ends.AddRange(s.PinPositions()); pg.Entities.Remove(s); }
            if (l.Device != null) pg.Entities.Remove(l.Device);
            foreach (WireEntity w in l.Wires) pg.Entities.Remove(w);
            List<WireEntity> all = pg.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            foreach (WireEntity w in all)
            {
                PointF a = w.Points[0], b = w.Points[w.Points.Count - 1];
                if (!ends.Any(q => Near(q, a) || Near(q, b))) continue;
                bool shared = all.Any(o => o != w && pg.Entities.Contains(o) && new[] { o.Points[0], o.Points[o.Points.Count - 1] }.Any(q => w.Hit(q, 0.1f) && !Near(q, a) && !Near(q, b)));
                if (!shared) pg.Entities.Remove(w);
            }
            if (l.IsCard) { TextEntity t = l.Card.FieldText(l.Terminal); if (t != null) { t.Text = ""; t.Key = ""; } }
            else if (l.Loose != null) { l.Loose.Text = ""; l.Loose.Key = ""; }
            l.Device = null; l.Through.Clear(); l.Wires.Clear(); l.Wire = "";
        }

        /// <summary>Two used terminals exchange what they do: the function text, the device's tag, part and option.</summary>
        public static void Swap(IoLine a, IoLine b)
        {
            TextEntity ta = a.TextOf, tb = b.TextOf;
            string text = ta == null ? "" : ta.Text, key = ta == null ? "" : ta.Key;
            Give(a, tb == null ? "" : tb.Text, tb == null ? "" : tb.Key);
            Give(b, text, key);
            if (a.Device == null || b.Device == null) return;
            string tag = a.Device.Tag, part = a.Device.Component, desc = a.Device.Description, sym = a.Device.Symbol;
            a.Device.Tag = b.Device.Tag; a.Device.Component = b.Device.Component; a.Device.Description = b.Device.Description;
            b.Device.Tag = tag; b.Device.Component = part; b.Device.Description = desc;
            if (a.Device.Def != null && b.Device.Def != null && a.Device.Def.Pins.Count == b.Device.Def.Pins.Count && a.Device.Def.Pins.Zip(b.Device.Def.Pins, (x, y) => x.X == y.X && x.Y == y.Y).All(x => x))
            { a.Device.Symbol = b.Device.Symbol; b.Device.Symbol = sym; }
        }

        public static void Give(IoLine l, string text, string key)
        {
            if (l.IsCard) { l.Card.SetField(l.Terminal, text, key); return; }
            if (l.Loose == null) return;
            l.Loose.Text = text; l.Loose.Key = key;
        }
    }

    // ====================================================================== what changed in the PLC, the HMI or the plan

    /// <summary>A difference between the drawing and the machine's other parts, with what would be drawn for it.</summary>
    public class IoChange
    {
        public IoLine Line;                  // null: no card of the drawing has this address
        public MachineSignal Signal;
        public string Message = "", Action = "";
        public string From = "";             // a move: where it stood before (plc|address)
        public bool Exchanges;               // ... and what stood here goes there
        public Action<Project, List<IoLine>> Apply;   // null: only to look at
        public string Key = "";
    }

    /// <summary>
    /// What the PLC, the HMI and the plan had when the drawing was last compared with them (io_state.json in the drawing's
    /// folder). Only what changed since then is a change to draw; what was different before is not asked again and again.
    /// </summary>
    public class IoState
    {
        public class Entry { public string Label = "", Device = "", Text = ""; }
        public readonly Dictionary<string, Entry> Known = new Dictionary<string, Entry>();
        public bool Exists, Modified;

        public static string FileOf(Project p) { return Path.Combine(p.Folder, "io_state.json"); }

        public static IoState Load(Project p)
        {
            IoState st = new IoState();
            try
            {
                if (!File.Exists(FileOf(p))) return st;
                JsonObject o = Json.ParseObject(File.ReadAllText(FileOf(p), Encoding.UTF8));
                foreach (string k in o.Keys)
                {
                    JsonObject e = o.Obj(k);
                    if (e != null) st.Known[k] = new Entry { Label = e.Str("label"), Device = e.Str("device"), Text = e.Str("text") };
                }
                st.Exists = true;
            }
            catch (Exception) { }
            return st;
        }

        public void Save(Project p)
        {
            JsonObject o = new JsonObject();
            foreach (KeyValuePair<string, Entry> kv in Known.OrderBy(x => Sort(x.Key), StringComparer.Ordinal))
            {
                JsonObject e = new JsonObject();
                e.SetIf("label", kv.Value.Label); e.SetIf("device", kv.Value.Device); e.SetIf("text", kv.Value.Text);
                o[kv.Key] = e;
            }
            App.WriteText(FileOf(p), Json.Write(o));
            Exists = true; Modified = false;
        }

        public static string Sort(string key)
        {
            int at = key.IndexOf('|');
            return at < 0 || key.Length < at + 3 ? key : key.Substring(0, at + 2) + key.Substring(at + 2).PadLeft(6, '0');
        }

        public static Entry Of(MachineSignal s) { return new Entry { Label = s.Label, Device = s.Device, Text = string.Join("|", s.PlanTexts.OrderBy(x => x.Key).Select(x => x.Value)) + "|" + s.HmiText }; }

        /// <summary>The first comparison: everything as it is now is known.</summary>
        public void TakeAll(MachineLink m)
        {
            Known.Clear();
            foreach (MachineSignal s in m.Signals) Known[s.Key] = Of(s);
            Modified = true;
        }

        /// <summary>A change is drawn (or the drawing is right as it is): it is known from now on.</summary>
        public void Take(IoChange c, bool drawn = false)
        {
            if (drawn && c.From != "")
            {
                // the labels change places with the devices, so a ring of exchanged places comes out right one after the other;
                // the HMI's names stay at their address until the HMI is updated from the drawing
                Entry here, there;
                if (!Known.TryGetValue(c.Key, out here)) Known[c.Key] = here = new Entry();
                if (!Known.TryGetValue(c.From, out there)) Known[c.From] = there = new Entry();
                string label = there.Label;
                there.Label = c.Exchanges ? here.Label : "";
                here.Label = label;
                Modified = true;
                return;
            }
            if (c.Signal.Label == "" && c.Signal.Device == "" && c.Signal.HmiText == "" && c.Signal.PlanTexts.Count == 0) Known.Remove(c.Signal.Key);
            else Known[c.Signal.Key] = Of(c.Signal);
            Modified = true;
        }

        public List<IoChange> Compare(Project p, List<IoLine> lines, MachineLink m)
        {
            List<IoChange> list = new List<IoChange>();
            if (m == null) return list;
            Dictionary<string, IoLine> at = new Dictionary<string, IoLine>();
            foreach (IoLine l in lines) if (!at.ContainsKey(l.Key)) at[l.Key] = l;
            HashSet<int> plcs = new HashSet<int>(lines.Select(l => l.Plc));
            Dictionary<string, MachineSignal> now = new Dictionary<string, MachineSignal>();
            foreach (MachineSignal s in m.Signals) now[s.Key] = s;
            Dictionary<string, string> was = new Dictionary<string, string>();            // plc|label -> the address it had
            foreach (KeyValuePair<string, Entry> kv in Known) if (kv.Value.Label != "") was[kv.Key.Split('|')[0] + "|" + kv.Value.Label] = kv.Key;
            HashSet<string> moved = new HashSet<string>();
            string plain = IoMap.TextLang(p);
            foreach (MachineSignal sig in m.Signals)
            {
                MachineSignal s = sig;
                IoLine l;
                at.TryGetValue(s.Key, out l);
                Entry e;
                Known.TryGetValue(s.Key, out e);
                if (l == null)
                {
                    if (plcs.Contains(s.Plc) && s.Label != "" && (e == null || e.Label != s.Label))
                        list.Add(new IoChange { Signal = s, Key = s.Key, Message = string.Format(L.T("{0} ({1}) is new; no card of the drawing has this address."), s.Address, s.Label) });
                    continue;
                }
                string from;
                IoLine source;
                if (s.Label != "" && (e == null || e.Label != s.Label) && was.TryGetValue(s.Plc + "|" + s.Label, out from) && from != s.Key && at.TryGetValue(from, out source))
                {
                    // the label stood on another address: what is wired there goes to this terminal
                    IoLine src = source;
                    if (moved.Contains(from + ">" + s.Key) || moved.Contains(s.Key + ">" + from)) { list.Add(new IoChange { Line = l, Signal = s, Key = s.Key, Message = string.Format(L.T("{0} exchanged its place with {1}."), s.Label, src.Address) }); continue; }
                    moved.Add(from + ">" + s.Key);
                    IoLine to = l;
                    list.Add(new IoChange
                    {
                        Line = l, Signal = s, Key = s.Key, From = from, Exchanges = !to.Free || src.Device == null,
                        Message = string.Format(L.T("{0} moved from {1} to {2} in the PLC program."), s.Label, src.Address, s.Address),
                        Action = to.Free ? string.Format(L.T("Draw {0} at {1} and free {2}"), src.Device == null ? "" : src.Device.Tag, s.Address, src.Address) : string.Format(L.T("Exchange {0} and {1}"), src.Address, s.Address),
                        Apply = delegate(Project q, List<IoLine> all)
                        {
                            if (!to.Free || src.Device == null) { IoMap.Swap(src, to); return; }
                            TextEntity t = src.TextOf;
                            string text = t == null ? "" : t.Text, key = t == null ? "" : t.Key, tag = src.Device.Tag, part = src.Device.Component, sym = src.Device.Symbol;
                            if (!IoMap.Add(q, to, all, tag, sym)) { IoMap.Swap(src, to); return; }
                            SymbolEntity drawn = to.Page.Entities.OfType<SymbolEntity>().LastOrDefault(x => x.Tag == tag && x != src.Device);
                            if (drawn != null) drawn.Component = part;
                            IoMap.Give(to, text, key);
                            IoMap.Clear(src);
                        }
                    });
                    continue;
                }
                bool used = s.Label != "" || s.Device != "";
                if (used && l.Free && (e == null || e.Label != s.Label || e.Device != s.Device))
                {
                    IoLine to = l;
                    list.Add(new IoChange
                    {
                        Line = l, Signal = s, Key = s.Key,
                        Message = string.Format(L.T("{0} is used now: {1}. The terminal is free on the drawing."), s.Address, s.Label != "" ? s.Label : s.Device),
                        Action = string.Format(L.T("Draw {0} like the one beside it"), s.Device != "" ? s.Device : L.T("a device")),
                        Apply = delegate(Project q, List<IoLine> all)
                        {
                            if (!IoMap.Add(q, to, all, s.Device)) throw new InvalidOperationException(string.Format(L.T("{0}: this card has no device to copy the drawing from."), to.Address));
                            foreach (string g in q.Languages)
                            {
                                string v = s.Text(g);
                                if (v == "" && g == plain) v = s.LabelText;
                                if (v != "") IoMap.SetText(q, to, g, v);
                            }
                        }
                    });
                    continue;
                }
                if (e == null) continue;
                if (s.Device != e.Device && s.Device != "" && l.Device != null && !Same(s.Device, l.Device.Tag))
                {
                    IoLine to = l;
                    list.Add(new IoChange
                    {
                        Line = l, Signal = s, Key = s.Key, Message = string.Format(L.T("The device is {0} now, the drawing has {1}."), s.Device, l.Device.Tag),
                        Action = string.Format(L.T("Rename {0} to {1}"), l.Device.Tag, s.Device),
                        Apply = delegate(Project q, List<IoLine> all) { DeviceTools.Rename(q, to.Device.Tag, s.Device); }
                    });
                }
                else if (Of(s).Text != e.Text && p.Languages.Any(g => s.Text(g) != "" && !SameText(s.Text(g), l.Text(p, g))))
                {
                    IoLine to = l;
                    string shown = p.Languages.Select(g => s.Text(g)).First(x => x != "");
                    list.Add(new IoChange
                    {
                        Line = l, Signal = s, Key = s.Key, Message = string.Format(L.T("The function text is \"{0}\" now."), shown),
                        Action = L.T("Write the text on the drawing"),
                        Apply = delegate(Project q, List<IoLine> all) { foreach (string g in q.Languages) if (s.Text(g) != "" && !SameText(s.Text(g), to.Text(q, g))) IoMap.SetText(q, to, g, s.Text(g)); }
                    });
                }
                else if (s.Label != e.Label && s.Label != "" && e.Label != "")
                    list.Add(new IoChange { Line = l, Signal = s, Key = s.Key, Message = string.Format(L.T("The PLC label {0} is {1} now. Is what is wired here still right?"), e.Label, s.Label) });
            }
            // labels the PLC program does not have any more
            foreach (KeyValuePair<string, Entry> kv in Known)
            {
                MachineSignal s;
                now.TryGetValue(kv.Key, out s);
                if (kv.Value.Label == "" || s != null && s.Label != "" || moved.Any(x => x.StartsWith(kv.Key + ">"))) continue;
                IoLine l;
                if (!at.TryGetValue(kv.Key, out l) || l.Free) continue;
                IoLine to = l;
                string[] part = kv.Key.Split('|');
                list.Add(new IoChange
                {
                    Line = l, Key = kv.Key, Signal = s ?? new MachineSignal { Plc = int.Parse(part[0]), Address = part[1] },
                    Message = string.Format(L.T("{0} is no longer in the PLC program."), kv.Value.Label),
                    Action = string.Format(L.T("Take {0} off the drawing"), l.Device != null ? l.Device.Tag : l.Address),
                    Apply = delegate(Project q, List<IoLine> all) { IoMap.Clear(to); }
                });
            }
            return list.OrderBy(c => Sort(c.Key), StringComparer.Ordinal).ToList();
        }

        private static bool Same(string a, string b)
        {
            return a.Split(new[] { '/', '+', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Any(x => string.Equals(x.TrimStart('-'), b.TrimStart('-'), StringComparison.OrdinalIgnoreCase));
        }

        private static bool SameText(string a, string b) { return Regex.Replace(a, @"\s+", "").Equals(Regex.Replace(b, @"\s+", ""), StringComparison.CurrentCultureIgnoreCase); }
    }
}
