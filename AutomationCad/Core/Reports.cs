using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// Cross-references: symbols with the same device tag are parts of one device (a contactor coil and its contacts,
    /// a reference arrow and its partner on another page). Each shows where the other parts are, as page.column.
    /// </summary>
    public static class Xref
    {
        public class Place
        {
            public Page Page;
            public SymbolEntity Symbol;
            public int Column;
            /// <summary>The part when it is no symbol (a wire).</summary>
            public string EntityId = "";
            /// <summary>Page and column as printed on the sheets: page 010, column 3 is "10.3".</summary>
            public string Label { get { return Short(Page.Id) + "." + Column; } }
        }

        public static string Short(string pageId) { string s = (pageId ?? "").TrimStart('0'); return s == "" ? "0" : s; }

        /// <summary>Column number (0..9) printed along the top of the frame for an x position.</summary>
        public static int ColumnOf(Project p, float x)
        {
            float w = Math.Max(1f, (p.SheetWidth - 20f) / 10f);
            return Math.Max(0, Math.Min(9, (int)Math.Floor((x - 10f) / w)));
        }

        /// <summary>All places of every tag in the shown option combination (generated list pages are left out).</summary>
        public static Dictionary<string, List<Place>> Build(Project p)
        {
            Dictionary<string, List<Place>> index = new Dictionary<string, List<Place>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<SymbolEntity, string> names = new Dictionary<SymbolEntity, string>();
            SheetMiddle = p.SheetWidth / 2f;
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "" || !p.ShowAllOptions && !p.PageActive(pg)) continue;
                foreach (Entity e in pg.Entities)
                {
                    SymbolEntity s = e as SymbolEntity;
                    if (s == null || !p.Visible(s.Opt)) continue;
                    string name = s.Tag;
                    if (string.IsNullOrEmpty(name))
                    {
                        // an arrow without a tag of its own stands for the number of the wire it is on
                        if (!IsReference(s) || (name = WireNumberAt(pg, s, p)) == "") continue;
                        names[s] = name;
                    }
                    List<Place> list;
                    if (!index.TryGetValue(name, out list)) index[name] = list = new List<Place>();
                    list.Add(new Place { Page = pg, Symbol = s, Column = ColumnOf(p, s.X) });
                }
            }
            byWire = names;
            return index;
        }

        private static Dictionary<SymbolEntity, string> byWire = new Dictionary<SymbolEntity, string>();

        /// <summary>The name a symbol is looked up by: its tag, for an arrow without one the number of its wire (set by Build).</summary>
        public static string NameOf(SymbolEntity s)
        {
            string n;
            return s == null ? "" : !string.IsNullOrEmpty(s.Tag) ? s.Tag : byWire.TryGetValue(s, out n) ? n : "";
        }

        private static string WireNumberAt(Page pg, SymbolEntity s, Project p)
        {
            List<PointF> pins = s.PinPositions();
            WireEntity first = null;
            foreach (WireEntity w in pg.Entities.OfType<WireEntity>())
            {
                if (w.Points.Count < 2 || !p.Visible(w.Opt) || !pins.Any(q => w.Hit(q, 0.05f))) continue;
                if (w.Label != "") return w.Label;
                if (first == null) first = w;
            }
            // the number may stand on the next piece of the same line
            if (first != null)
                foreach (WireEntity w in pg.Entities.OfType<WireEntity>())
                    if (w.Label != "" && w.Points.Count >= 2 && p.Visible(w.Opt) && (w.Hit(first.Points[0], 0.05f) || w.Hit(first.Points[first.Points.Count - 1], 0.05f)
                        || first.Hit(w.Points[0], 0.05f) || first.Hit(w.Points[w.Points.Count - 1], 0.05f))) return w.Label;
            return "";
        }

        private static readonly System.Text.RegularExpressions.Regex Typed = new System.Text.RegularExpressions.Regex(@"^\s*(\d+)\.(\d+)\s*$");

        /// <summary>Whether an arrow's description is only a page.column typed by hand: the program works that out itself.</summary>
        public static bool IsTypedPlace(SymbolEntity s) { return s != null && IsReference(s) && Typed.IsMatch(s.Description ?? ""); }

        /// <summary>The place typed at an arrow by hand, for an arrow whose other end the program does not find.</summary>
        public static Place TypedPlace(Project p, SymbolEntity s)
        {
            if (p == null || !IsTypedPlace(s)) return null;
            System.Text.RegularExpressions.Match m = Typed.Match(s.Description);
            Page pg = p.Pages.FirstOrDefault(x => x.LoadError == null && Short(x.Id) == Short(m.Groups[1].Value));
            int column = Math.Min(9, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
            SymbolEntity there = pg == null ? null : pg.Entities.OfType<SymbolEntity>().Where(x => x != s && p.Visible(x.Opt)).OrderBy(x => Math.Abs(ColumnOf(p, x.X) - column) + (IsReference(x) ? 0 : 0.5)).FirstOrDefault();
            return there == null ? null : new Place { Page = pg, Symbol = there, Column = column };
        }

        /// <summary>The other parts of the device of this symbol, in page order.</summary>
        public static List<Place> Others(Dictionary<string, List<Place>> index, SymbolEntity s)
        {
            List<Place> list;
            if (NameOf(s) == "" || !index.TryGetValue(NameOf(s), out list) || list.Count < 2) return new List<Place>();
            return list.Where(x => x.Symbol != s).ToList();
        }

        /// <summary>Reference arrows (ref_out / ref_in, or a symbol in a "Reference" category) mark a potential that continues on another page.</summary>
        public static bool IsReference(SymbolEntity s)
        {
            SymbolDef d = s == null ? null : s.Def;
            if (d == null) return false;
            return d.Id == "ref_out" || d.Id == "ref_in" || d.Category.IndexOf("Reference", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Where the potential of a reference arrow continues: the next place for an outgoing arrow (ref_out, or an
        /// arrow in the right half of the sheet), the previous place for an incoming one.</summary>
        public static Place Continuation(Dictionary<string, List<Place>> index, SymbolEntity s, Page own)
        {
            List<Place> list;
            if (NameOf(s) == "" || !index.TryGetValue(NameOf(s), out list)) return null;
            int me = list.FindIndex(x => x.Symbol == s);
            if (me < 0) return null;
            SymbolDef d = s.Def;
            bool forward = d != null && d.Id == "ref_out" ? true : d != null && d.Id == "ref_in" ? false
                : s.X > SheetMiddle;
            Place next = list.Skip(me + 1).FirstOrDefault(x => x.Page != own);
            Place prev = list.Take(me).LastOrDefault(x => x.Page != own);
            // on that page: where the line comes in (goes out), not a terminal with the same name in between
            if (next != null) next = list.Where(x => x.Page == next.Page).OrderBy(x => IsReference(x.Symbol) ? 0 : 1).ThenBy(x => x.Symbol.X).First();
            if (prev != null) prev = list.Where(x => x.Page == prev.Page).OrderBy(x => IsReference(x.Symbol) ? 0 : 1).ThenByDescending(x => x.Symbol.X).First();
            Place r = forward ? (next ?? prev) : (prev ?? next);
            return r ?? list.FirstOrDefault(x => x.Symbol != s);
        }

        /// <summary>An arrow named after a device and its socket ("E5 CN1A", an optical cable): where that device is.</summary>
        public static Place DevicePlace(Dictionary<string, List<Place>> index, SymbolEntity s)
        {
            string n = NameOf(s);
            int cut = n.IndexOf(' ');
            List<Place> list;
            if (cut <= 0) return null;
            string device = n.Substring(0, cut), socket = n.Substring(cut + 1).Trim();
            if (!index.TryGetValue(device, out list) && !index.TryGetValue("-" + device, out list)) return null;
            List<Place> there = list.Where(x => x.Symbol != s && !IsReference(x.Symbol)).ToList();
            // the device must have that socket: an inverter called E12 is not where the optical cable to "E12 CN1A" goes
            return there.FirstOrDefault(x => x.Symbol.Def != null && (x.Symbol.Def.Graphics.OfType<TextEntity>().Any(t => string.Equals(t.Text, socket, StringComparison.OrdinalIgnoreCase)) || x.Symbol.Def.Pins.Any(p => string.Equals(p.Name, socket, StringComparison.OrdinalIgnoreCase))))
                ?? (socket.StartsWith("CN", StringComparison.OrdinalIgnoreCase) ? null : there.FirstOrDefault());
        }

        /// <summary>Half the sheet width of the project whose references are built (set by Build).</summary>
        private static float SheetMiddle = 210f;

        /// <summary>The places a symbol refers to, in page order, each page.column once: where a reference arrow continues, the
        /// other parts of a device (a coil's contacts), the same terminal elsewhere.</summary>
        public static List<Place> Shown(Dictionary<string, List<Place>> index, SymbolEntity s, Page own)
        {
            List<Place> others = Others(index, s);
            if (others.Count == 0 && !IsReference(s)) return others;
            if (IsReference(s))
            {
                // a potential that continues on another page: only the page where it continues
                Place to = Continuation(index, s, own) ?? DevicePlace(index, s);
                return to == null ? new List<Place>() : new List<Place> { to };
            }
            // a contact shows one place: its coil (the switch it belongs to)
            if (Contacts.IsContact(s))
            {
                Place body = others.Where(o => !Contacts.IsContact(o.Symbol) && !IsReference(o.Symbol)).OrderBy(o => o.Page.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (body != null) return new List<Place> { body };
            }
            // the parts of one device are different symbols (coil and contacts); the same symbol with the same tag is
            // normally a copied tag (or a second identical contact), which would only fill the drawing with numbers
            // (a terminal is the same terminal however it is drawn: every other place counts)
            return others.Where(o => s.Tag.IndexOf(':') > 0 || !string.Equals(o.Symbol.Symbol, s.Symbol, StringComparison.OrdinalIgnoreCase))
                         .GroupBy(o => o.Label).Select(g => g.First()).OrderBy(o => o.Page.Id, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Column).ToList();
        }
    }

    /// <summary>
    /// Generated list pages: contents, parts list, device list, terminal list and wire list. They are ordinary pages made of
    /// lines and texts (so they are shown, printed and saved like every other page), marked with "generated" so that
    /// "Update lists" can replace them. Never edit them by hand: the next update overwrites them.
    /// </summary>
    public static class Reports
    {
        public static readonly string[] Kinds = { "contents", "parts", "devices", "terminals", "wires", "cables" };

        public static string TitleOf(string kind, string lang)
        {
            bool tr = lang == "tr";
            switch (kind)
            {
                case "contents": return tr ? "İçindekiler" : "Contents";
                case "parts": return tr ? "Malzeme Listesi" : "Parts List";
                case "devices": return tr ? "Cihaz Listesi" : "Device List";
                case "terminals": return tr ? "Klemens Listesi" : "Terminal List";
                case "wires": return tr ? "Tel Listesi" : "Wire List";
                case "cables": return tr ? "Kablo Listesi" : "Cable List";
            }
            return kind;
        }

        private class Table
        {
            public string[] Heads;
            public float[] Widths;                       // mm
            public List<string[]> Rows = new List<string[]>();
        }

        private static string H(string lang, string en, string tr) { return lang == "tr" ? tr : en; }

        // ------------------------------------------------------------ data
        private static IEnumerable<KeyValuePair<Page, SymbolEntity>> Symbols(Project p)
        {
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "" || !p.PageActive(pg)) continue;
                foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>())
                    if (p.Visible(s.Opt)) yield return new KeyValuePair<Page, SymbolEntity>(pg, s);
            }
        }

        private static readonly System.Text.RegularExpressions.Regex Parts = new System.Text.RegularExpressions.Regex(@"\d+|\D+");

        /// <summary>Sort key that puts K2 before K10.</summary>
        public static string Natural(string s)
        {
            return Parts.Replace(s ?? "", m => char.IsDigit(m.Value[0]) ? m.Value.PadLeft(8, '0') : m.Value.ToUpperInvariant());
        }

        private static Table Contents(Project p, string lang)
        {
            Table t = new Table { Heads = new[] { H(lang, "Page", "Sayfa"), H(lang, "Title", "Başlık"), H(lang, "Type", "Tür"), H(lang, "Option", "Opsiyon") }, Widths = new[] { 25f, 215f, 50f, 70f } };
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || !p.PageActive(pg)) continue;
                string type = pg.Generated != "" ? H(lang, "list", "liste") : pg.Type == "pneumatic" ? H(lang, "pneumatic", "pnömatik") : pg.Type == "electrical" ? H(lang, "electrical", "elektrik") : H(lang, "other", "diğer");
                t.Rows.Add(new[] { pg.Id, pg.Title.Get(lang), type, pg.Opt });
            }
            return t;
        }

        private static Table PartsList(Project p, Library lib, string lang)
        {
            Table t = new Table
            {
                Heads = new[] { H(lang, "Pos", "Sıra"), H(lang, "Qty", "Adet"), H(lang, "Tags", "Etiketler"), H(lang, "Description", "Açıklama"), H(lang, "Part number", "Parça no"), H(lang, "Manufacturer", "Üretici"), H(lang, "Remarks", "Not") },
                Widths = new[] { 12f, 12f, 78f, 128f, 60f, 40f, 30f }
            };
            Dictionary<string, List<string>> tags = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<Page, SymbolEntity> kv in Symbols(p))
            {
                SymbolEntity s = kv.Value;
                if (string.IsNullOrEmpty(s.Component)) continue;
                List<string> list;
                if (!tags.TryGetValue(s.Component, out list)) tags[s.Component] = list = new List<string>();
                if (string.IsNullOrEmpty(s.Tag) || !list.Contains(s.Tag)) list.Add(s.Tag ?? "");       // a device drawn as several symbols counts once
            }
            // further halves of a device that carry no tag of their own (the CPU's input pages) are not counted once more
            foreach (List<string> l in tags.Values) if (l.Any(x => x != "")) l.RemoveAll(x => x == "");
            int pos = 1;
            foreach (KeyValuePair<string, List<string>> kv in tags.OrderBy(k => Natural(k.Value.OrderBy(Natural).FirstOrDefault() ?? "")).ThenBy(k => k.Key))
            {
                Component c = lib.FindComponent(kv.Key);
                StockItem stock = Stock.Find(kv.Key);
                t.Rows.Add(new[]
                {
                    (pos++).ToString(), kv.Value.Count.ToString(), string.Join(", ", kv.Value.Where(x => x != "").OrderBy(Natural)),
                    c != null ? c.Description.Get(lang) : stock != null ? stock.Text : H(lang, "(not in the component database)", "(malzeme veritabanında yok)"),
                    kv.Key, c != null && c.Manufacturer != "" ? c.Manufacturer : stock != null ? stock.Maker : "", (stock != null ? H(lang, "Stock ", "Stok ") + stock.Code : "") + (stock == null && c != null ? c.Specs : "")
                });
            }
            return t;
        }

        private static Table Devices(Project p, Library lib, string lang)
        {
            Table t = new Table
            {
                Heads = new[] { H(lang, "Tag", "Etiket"), H(lang, "Description", "Açıklama"), H(lang, "Part number", "Parça no"), H(lang, "Places (page.column)", "Yerler (sayfa.sütun)") },
                Widths = new[] { 40f, 150f, 70f, 100f }
            };
            Dictionary<string, List<Xref.Place>> index = Xref.Build(p);
            foreach (KeyValuePair<string, List<Xref.Place>> kv in index.OrderBy(k => Natural(k.Key)))
            {
                if (kv.Value.All(x => x.Symbol.Def != null && x.Symbol.Def.Unique)) continue;                // terminals have their own list
                SymbolEntity main = kv.Value.Select(x => x.Symbol).FirstOrDefault(x => !string.IsNullOrEmpty(x.Component)) ?? kv.Value[0].Symbol;
                Component c = lib.FindComponent(main.Component);
                string desc = c != null ? c.Description.Get(lang) : main.Def != null ? main.Def.Name.Get(lang) : "";
                TextEntity does = kv.Value.Select(x => x.Symbol.FieldText("function")).FirstOrDefault(f => f != null && f.DisplayText != "");
                if (does != null && !string.Equals(does.DisplayText, desc, StringComparison.OrdinalIgnoreCase)) desc = does.DisplayText.Replace("\n", " ") + "  \u00b7  " + desc;
                t.Rows.Add(new[] { kv.Key, desc, main.Component ?? "", string.Join("  ", kv.Value.Select(x => x.Label).Distinct()) });
            }
            return t;
        }

        /// <summary>The colour of the device's own cable at a connection point, for whoever wires it: " (GREEN)".</summary>
        private static string Core(SymbolEntity s, int pin, string lang) { string c = WireColor.Text(s.ColorAt(pin), lang); return c == "" ? "" : " (" + c + ")"; }

        /// <summary>What a pin is connected to through wires: the wire numbers and the other device pins on the same potential.</summary>
        private class PinNet
        {
            public HashSet<string> Labels = new HashSet<string>();
            public List<string> Targets = new List<string>();
        }

        private static Dictionary<Page, List<List<WireEntity>>> netCache;

        private static PinNet NetAt(Project p, Page pg, SymbolEntity self, PointF pin, string lang)
        {
            PinNet r = new PinNet();
            List<List<WireEntity>> nets;
            if (!netCache.TryGetValue(pg, out nets))
                netCache[pg] = nets = WireTools.Nets(pg.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && p.Visible(w.Opt)).ToList());
            foreach (List<WireEntity> net in nets)
            {
                if (!net.Any(w => Geo.Dist(w.Points[0], pin) < 0.05f || Geo.Dist(w.Points[w.Points.Count - 1], pin) < 0.05f)) continue;
                foreach (WireEntity w in net) if (!string.IsNullOrEmpty(w.Label)) r.Labels.Add(w.Label);
                foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>())
                {
                    if (s == self || s.Def == null || !p.Visible(s.Opt)) continue;
                    List<PointF> pins = s.PinPositions();
                    for (int i = 0; i < pins.Count; i++)
                    {
                        PointF q = pins[i];
                        if (!net.Any(w => Geo.Dist(w.Points[0], q) < 0.05f || Geo.Dist(w.Points[w.Points.Count - 1], q) < 0.05f)) continue;
                        string name = s.PinName(i);
                        string target = (string.IsNullOrEmpty(s.Tag) ? s.Def.Name.Get("en") : s.Tag) + (name != "" ? ":" + name : "") + Core(s, i, lang);
                        if (!r.Targets.Contains(target)) r.Targets.Add(target);
                    }
                }
            }
            return r;
        }

        private static Table Terminals(Project p, string lang)
        {
            Table t = new Table
            {
                Heads = new[] { H(lang, "Strip", "Klemens grubu"), H(lang, "No.", "No"), H(lang, "Page", "Sayfa"), H(lang, "Side 1: wire / connected to", "Taraf 1: tel / bağlantı"), H(lang, "Side 2: wire / connected to", "Taraf 2: tel / bağlantı") },
                Widths = new[] { 35f, 25f, 25f, 137f, 138f }
            };
            List<KeyValuePair<Page, SymbolEntity>> terms = Symbols(p).Where(kv => kv.Value.Def != null && kv.Value.Def.Unique && !string.IsNullOrEmpty(kv.Value.Tag)).ToList();
            Func<string, string> strip = tag => { int i = tag.LastIndexOf(':'); return i > 0 ? tag.Substring(0, i).TrimStart('-') : ""; };
            Func<string, string> number = tag => { int i = tag.LastIndexOf(':'); return i >= 0 ? tag.Substring(i + 1) : tag.TrimStart('-'); };
            foreach (KeyValuePair<Page, SymbolEntity> kv in terms.OrderBy(k => Natural(strip(k.Value.Tag))).ThenBy(k => Natural(number(k.Value.Tag))))
            {
                SymbolEntity s = kv.Value;
                List<PointF> pins = s.PinPositions();
                string[] sides = { "", "" };
                for (int i = 0; i < pins.Count && i < 2; i++)
                {
                    PinNet n = NetAt(p, kv.Key, s, pins[i], lang);
                    sides[i] = string.Join(", ", n.Labels.OrderBy(Natural)) + (n.Labels.Count > 0 && n.Targets.Count > 0 ? "  /  " : "") + string.Join(", ", n.Targets.Take(6));
                }
                t.Rows.Add(new[] { strip(s.Tag), number(s.Tag), Xref.Short(kv.Key.Id) + "." + Xref.ColumnOf(p, s.X), sides[0], sides[1] });
            }
            return t;
        }

        private static Table Wires(Project p, string lang)
        {
            Table t = new Table
            {
                Heads = new[] { H(lang, "Wire no.", "Tel no"), H(lang, "Page", "Sayfa"), H(lang, "Connects", "Bağladığı uçlar") },
                Widths = new[] { 40f, 25f, 295f }
            };
            List<string[]> rows = new List<string[]>();
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "" || !p.PageActive(pg)) continue;
                List<WireEntity> wires = pg.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && p.Visible(w.Opt)).ToList();
                List<SymbolEntity> symbols = pg.Entities.OfType<SymbolEntity>().Where(s => s.Def != null && p.Visible(s.Opt)).ToList();
                foreach (List<WireEntity> net in WireTools.Nets(wires))
                {
                    string label = net.Select(w => w.Label).FirstOrDefault(l => !string.IsNullOrEmpty(l)) ?? "";
                    List<string> ends = new List<string>();
                    foreach (SymbolEntity s in symbols)
                    {
                        List<PointF> pins = s.PinPositions();
                        for (int i = 0; i < pins.Count; i++)
                        {
                            PointF q = pins[i];
                            if (!net.Any(w => Geo.Dist(w.Points[0], q) < 0.05f || Geo.Dist(w.Points[w.Points.Count - 1], q) < 0.05f)) continue;
                            string name = s.PinName(i);
                            ends.Add((string.IsNullOrEmpty(s.Tag) ? s.Def.Name.Get("en") : s.Tag) + (name != "" ? ":" + name : "") + Core(s, i, lang));
                        }
                    }
                    if (ends.Count == 0 && label == "") continue;
                    rows.Add(new[] { label, pg.Id, string.Join("  -  ", ends.Distinct()) });
                }
            }
            t.Rows = rows.OrderBy(r => r[0] == "" ? 1 : 0).ThenBy(r => Natural(r[0])).ThenBy(r => r[1]).ToList();
            return t;
        }

        /// <summary>Device pins at the ends of a group of connected wires, e.g. -B1:BK.</summary>
        private static List<string> EndsOf(List<WireEntity> net, List<SymbolEntity> symbols, string lang)
        {
            List<string> ends = new List<string>();
            foreach (SymbolEntity s in symbols)
            {
                List<PointF> pins = s.PinPositions();
                for (int i = 0; i < pins.Count; i++)
                {
                    PointF q = pins[i];
                    if (!net.Any(w => Geo.Dist(w.Points[0], q) < 0.05f || Geo.Dist(w.Points[w.Points.Count - 1], q) < 0.05f)) continue;
                    string name = s.PinName(i);
                    ends.Add((string.IsNullOrEmpty(s.Tag) ? s.Def.Name.Get("en") : s.Tag) + (name != "" ? ":" + name : "") + Core(s, i, lang));
                }
            }
            return ends.Distinct().ToList();
        }

        /// <summary>One line per cable core: cable, type (used / total cores), core, wire number, page and the device pins it connects.</summary>
        private static Table Cables(Project p, string lang)
        {
            Table t = new Table
            {
                Heads = new[] { H(lang, "Cable", "Kablo"), H(lang, "Type", "Tip"), H(lang, "Core", "Damar"), H(lang, "Wire no.", "Tel no"), H(lang, "Page", "Sayfa"), H(lang, "Connects", "Bağladığı uçlar") },
                Widths = new[] { 28f, 82f, 20f, 25f, 20f, 185f }
            };
            List<string[]> rows = new List<string[]>();
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "" || !p.PageActive(pg)) continue;
                List<WireEntity> wires = pg.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2 && p.Visible(w.Opt)).ToList();
                if (!wires.Any(w => w.Cable != "")) continue;
                List<SymbolEntity> symbols = pg.Entities.OfType<SymbolEntity>().Where(s => s.Def != null && p.Visible(s.Opt)).ToList();
                foreach (List<WireEntity> net in WireTools.Nets(wires))
                    foreach (var grp in net.Where(w => w.Cable != "").GroupBy(w => w.Cable + "\u0001" + w.Core, StringComparer.OrdinalIgnoreCase))
                    {
                        WireEntity w0 = grp.First();
                        string label = net.Select(w => w.Label).FirstOrDefault(l => !string.IsNullOrEmpty(l)) ?? "";
                        rows.Add(new[] { w0.Cable, "", w0.Core, label, pg.Id, string.Join("  -  ", EndsOf(net, symbols, lang)) });
                    }
            }
            List<string> order = p.Cables.Select(c => c.Tag).ToList();
            rows = rows.OrderBy(r => { int i = order.FindIndex(x => string.Equals(x, r[0], StringComparison.OrdinalIgnoreCase)); return i < 0 ? int.MaxValue : i; })
                       .ThenBy(r => Natural(r[0])).ThenBy(r => Natural(r[2])).ThenBy(r => r[4]).ToList();
            string last = null;
            foreach (string[] r in rows)
            {
                if (string.Equals(r[0], last, StringComparison.OrdinalIgnoreCase)) { r[0] = ""; continue; }
                last = r[0];
                CableDef c = p.Cables.FirstOrDefault(x => string.Equals(x.Tag, r[0], StringComparison.OrdinalIgnoreCase));
                int used = CoresUsed(p, last);
                string type = c != null ? (c.Type != "" ? c.Type : c.PartNo) : H(lang, "(not defined)", "(tanımsız)");
                if (c != null && c.Cores > 0) type += "  (" + used + "/" + c.Cores + ")";
                if (c != null && c.Length != "") type += "  " + c.Length;
                r[1] = type;
            }
            t.Rows = rows;
            return t;
        }

        /// <summary>Number of different cores of a cable used on the drawn pages (shown option combination).</summary>
        public static int CoresUsed(Project p, string cable)
        {
            HashSet<string> cores = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "" || !p.PageActive(pg)) continue;
                foreach (WireEntity w in pg.Entities.OfType<WireEntity>())
                    if (p.Visible(w.Opt) && string.Equals(w.Cable, cable, StringComparison.OrdinalIgnoreCase)) cores.Add(w.Core == "" ? "?" + pg.Id + w.Id : w.Core);
            }
            return cores.Count;
        }

        // ------------------------------------------------------------ pages
        private const float Left = 30f, Top = 38f, HeadH = 7f, TextSize = 2.6f, Bottom = 252f;

        private static string Fit(string text, float width)
        {
            // rough width of the drawing font: about 0.55 of the text height per character
            int max = Math.Max(3, (int)(width / (TextSize * 0.55f)) - 1);
            text = (text ?? "").Replace("\r", "").Replace("\n", " ");
            return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
        }

        private static List<Page> Layout(Project p, string kind, Table t, string lang)
        {
            List<Page> pages = new List<Page>();
            float rowH = 6f, total = t.Widths.Sum();
            int perPage = (int)((Bottom - Top - HeadH) / rowH);
            int count = Math.Max(1, (t.Rows.Count + perPage - 1) / perPage);
            for (int n = 0; n < count; n++)
            {
                Page pg = new Page { Type = "other", Generated = kind };
                foreach (string l in p.Languages) pg.Title.Set(l, TitleOf(kind, l) + (count > 1 ? " " + (n + 1) + "/" + count : ""));
                int id = 1;
                Func<string> next = () => "e" + (id++);
                List<string[]> rows = t.Rows.Skip(n * perPage).Take(perPage).ToList();
                pg.Entities.Add(new TextEntity { Id = next(), X = Left, Y = 31, Size = 4.5f, Bold = true, Text = pg.Title.Get(lang) });
                float h = HeadH + rows.Count * rowH;
                pg.Entities.Add(new RectEntity { Id = next(), X = Left, Y = Top, W = total, H = h, Width = 0.35f });
                pg.Entities.Add(new LineEntity { Id = next(), Points = { new PointF(Left, Top + HeadH), new PointF(Left + total, Top + HeadH) }, Width = 0.35f });
                float x = Left;
                for (int c = 0; c < t.Heads.Length; c++)
                {
                    if (c > 0) pg.Entities.Add(new LineEntity { Id = next(), Points = { new PointF(x, Top), new PointF(x, Top + h) }, Width = 0.18f });
                    pg.Entities.Add(new TextEntity { Id = next(), X = x + 1.5f, Y = Top + HeadH - 2f, Size = TextSize, Bold = true, Text = Fit(t.Heads[c], t.Widths[c]) });
                    x += t.Widths[c];
                }
                for (int r = 0; r < rows.Count; r++)
                {
                    float y = Top + HeadH + (r + 1) * rowH;
                    if (r < rows.Count - 1) pg.Entities.Add(new LineEntity { Id = next(), Points = { new PointF(Left, y), new PointF(Left + total, y) }, Width = 0.1f, Color = "#9AA0A8" });
                    x = Left;
                    for (int c = 0; c < t.Heads.Length; c++)
                    {
                        string text = c < rows[r].Length ? rows[r][c] : "";
                        if (!string.IsNullOrEmpty(text)) pg.Entities.Add(new TextEntity { Id = next(), X = x + 1.5f, Y = y - 1.8f, Size = TextSize, Text = Fit(text, t.Widths[c]) });
                        x += t.Widths[c];
                    }
                }
                pg.Modified = true;
                pages.Add(pg);
            }
            return pages;
        }

        /// <summary>Number of rows a list would have now (0 = nothing to list).</summary>
        public static int RowCount(Project p, Library lib, string kind)
        {
            return Build(p, lib, kind, p.Languages.FirstOrDefault() ?? "en").Rows.Count;
        }

        private static Table Build(Project p, Library lib, string kind, string lang)
        {
            netCache = new Dictionary<Page, List<List<WireEntity>>>();
            try
            {
                switch (kind)
                {
                    case "contents": return Contents(p, lang);
                    case "parts": return PartsList(p, lib, lang);
                    case "devices": return Devices(p, lib, lang);
                    case "terminals": return Terminals(p, lang);
                    case "wires": return Wires(p, lang);
                    case "cables": return Cables(p, lang);
                }
                throw new ArgumentException(kind);
            }
            finally { netCache = null; }
        }

        /// <summary>
        /// Makes (or makes again) the list pages of the given kinds in the drawing language 'lang'. Old generated pages of these
        /// kinds are removed first. The contents page goes to the front, the other lists to the end. Returns the new pages.
        /// </summary>
        public static List<Page> Generate(Project p, Library lib, IEnumerable<string> kinds, string lang)
        {
            List<string> want = Kinds.Where(k => kinds.Contains(k)).ToList();
            foreach (Page old in p.Pages.Where(x => want.Contains(x.Generated)).ToList()) p.RemovePage(old);
            List<Page> made = new List<Page>();
            // lists first (the contents page lists them), contents last
            foreach (string kind in want.Where(k => k != "contents"))
            {
                Table t = Build(p, lib, kind, lang);
                if (t.Rows.Count == 0) continue;
                foreach (Page pg in Layout(p, kind, t, lang))
                {
                    pg.Id = p.NextPageId();
                    p.Pages.Add(pg);
                    made.Add(pg);
                }
            }
            if (want.Contains("contents"))
            {
                // the contents page takes "000" (and 000A, 000B ... when it needs more pages) so no other page is renumbered
                Table probe = Build(p, lib, "contents", lang);
                int perPage = (int)((Bottom - Top - HeadH) / 6f);
                int count = Math.Max(1, (probe.Rows.Count + 1 + perPage - 1) / perPage);
                List<string> ids = Enumerable.Range(0, count).Select(i => "000" + (i == 0 ? "" : ((char)('A' + i - 1)).ToString())).ToList();
                Table t = probe;
                for (int i = ids.Count - 1; i >= 0; i--) t.Rows.Insert(0, new[] { ids[i], TitleOf("contents", lang) + (count > 1 ? " " + (i + 1) + "/" + count : ""), H(lang, "list", "liste"), "" });
                List<Page> pages = Layout(p, "contents", t, lang);
                for (int i = 0; i < pages.Count; i++)
                {
                    pages[i].Id = i < ids.Count ? ids[i] : p.NextPageId();
                    p.Pages.Insert(i, pages[i]);
                    made.Insert(i, pages[i]);
                }
            }
            p.Modified = true;
            return made;
        }

        /// <summary>The kinds of generated pages the project has now.</summary>
        public static List<string> Existing(Project p)
        {
            return Kinds.Where(k => p.Pages.Any(x => x.Generated == k)).ToList();
        }
    }
}
