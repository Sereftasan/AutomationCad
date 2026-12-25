using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AutomationCad.Core
{
    // =====================================================================
    //  Find and replace in the whole project
    // =====================================================================
    public enum FindField { Text, Translation, Tag, Description, Component, WireNumber }

    public class FindOptions
    {
        public string Query = "";
        public bool MatchCase, WholeWord;
        public bool Texts = true, Tags = true, Descriptions = true, Components = true, WireNumbers = true;
        public Page OnlyPage;                 // null = all pages
    }

    public class FindHit
    {
        public TextEntity Text;          // the text found: the part itself, or a field of a symbol
        public Page Page;
        public Entity Entity;
        public FindField Field;
        public string Value = "";
        public string Key = "";               // translation key of a text (Field = Translation)
    }

    public static class Finder
    {
        /// <summary>The search pattern. Without "match case", i / I / ı / İ match each other (Turkish).</summary>
        public static Regex Pattern(FindOptions o)
        {
            if (string.IsNullOrEmpty(o.Query)) return null;
            StringBuilder sb = new StringBuilder();
            foreach (char c in o.Query)
            {
                if (!o.MatchCase && "iIıİ".IndexOf(c) >= 0) sb.Append("[iIıİ]");
                else sb.Append(Regex.Escape(c.ToString()));
            }
            string p = sb.ToString();
            if (o.WholeWord) p = @"(?<![\w])" + p + @"(?![\w])";
            RegexOptions ro = RegexOptions.CultureInvariant;
            if (!o.MatchCase) ro |= RegexOptions.IgnoreCase;
            return new Regex(p, ro);
        }

        public static List<FindHit> Find(Project p, FindOptions o)
        {
            List<FindHit> hits = new List<FindHit>();
            Regex rx = Pattern(o);
            if (rx == null || p == null) return hits;
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "") continue;      // generated lists are rewritten from the drawings
                if (o.OnlyPage != null && pg != o.OnlyPage) continue;
                foreach (Entity e in pg.Entities)
                {
                    SymbolEntity s = e as SymbolEntity;
                    WireEntity w = e as WireEntity;
                    foreach (TextEntity t in !o.Texts ? new List<TextEntity>() : e.OwnTexts)
                    {
                        string shown = t.DisplayText;
                        if (t.Key != "" && shown != t.Text && rx.IsMatch(shown))
                            hits.Add(new FindHit { Page = pg, Entity = e, Text = t, Field = FindField.Translation, Value = shown, Key = t.Key });
                        else if (rx.IsMatch(t.Text ?? ""))
                            hits.Add(new FindHit { Page = pg, Entity = e, Text = t, Field = FindField.Text, Value = t.Text });
                    }
                    if (s != null)
                    {
                        if (o.Tags && rx.IsMatch(s.Tag ?? "")) hits.Add(new FindHit { Page = pg, Entity = e, Field = FindField.Tag, Value = s.Tag });
                        if (o.Descriptions && rx.IsMatch(s.Description ?? "")) hits.Add(new FindHit { Page = pg, Entity = e, Field = FindField.Description, Value = s.Description });
                        if (o.Components && rx.IsMatch(s.Component ?? "")) hits.Add(new FindHit { Page = pg, Entity = e, Field = FindField.Component, Value = s.Component });
                    }
                    if (w != null && o.WireNumbers && rx.IsMatch(w.Label ?? ""))
                        hits.Add(new FindHit { Page = pg, Entity = e, Field = FindField.WireNumber, Value = w.Label });
                }
            }
            return hits;
        }

        /// <summary>
        /// Replaces the found text in the given hits. A translated text is changed in the project's own translations
        /// (current language); a shared library text is not changed and is reported in notes. Returns the number of changes.
        /// Call project.BeginChanges() before and EndChanges() after, so the change can be undone.
        /// </summary>
        public static int Replace(Project p, IEnumerable<FindHit> hits, FindOptions o, string replacement, List<string> notes)
        {
            Regex rx = Pattern(o);
            if (rx == null) return 0;
            string rep = (replacement ?? "").Replace("$", "$$");
            int n = 0;
            HashSet<string> keysDone = new HashSet<string>();
            foreach (FindHit h in hits)
            {
                switch (h.Field)
                {
                    case FindField.Text:
                        {
                            TextEntity t = h.Text;
                            string v = rx.Replace(t.Text, rep);
                            if (v != t.Text) { t.Text = v; n++; }
                            break;
                        }
                    case FindField.Translation:
                        {
                            TextEntity t = h.Text;
                            if (!keysDone.Add(h.Key)) break;
                            LocText lt;
                            if (p.Translations.TryGetValue(h.Key, out lt))
                            {
                                string old = lt.Get(App.Lang), v = rx.Replace(old, rep);
                                if (v != old) { lt.Set(App.Lang, v); p.TranslationsModified = true; n++; }
                            }
                            else if (notes != null) notes.Add(string.Format(L.T("{0} is a shared library text; change it in Library > Translations."), h.Key));
                            break;
                        }
                    case FindField.Tag:
                        {
                            SymbolEntity s = (SymbolEntity)h.Entity;
                            string v = rx.Replace(s.Tag, rep);
                            if (v != s.Tag) { s.Tag = v; n++; }
                            break;
                        }
                    case FindField.Description:
                        {
                            SymbolEntity s = (SymbolEntity)h.Entity;
                            string v = rx.Replace(s.Description, rep);
                            if (v != s.Description) { s.Description = v; n++; }
                            break;
                        }
                    case FindField.Component:
                        {
                            SymbolEntity s = (SymbolEntity)h.Entity;
                            string v = rx.Replace(s.Component, rep);
                            if (v != s.Component) { s.Component = v; n++; }
                            break;
                        }
                    case FindField.WireNumber:
                        {
                            WireEntity w = (WireEntity)h.Entity;
                            string v = rx.Replace(w.Label, rep);
                            if (v != w.Label) { w.Label = v; n++; }
                            break;
                        }
                }
            }
            return n;
        }

        public static string FieldName(FindField f)
        {
            switch (f)
            {
                case FindField.Text: return L.T("Text");
                case FindField.Translation: return L.T("Translated text");
                case FindField.Tag: return L.T("Tag");
                case FindField.Description: return L.T("Description");
                case FindField.Component: return L.T("Part number");
                default: return L.T("Wire number");
            }
        }
    }

    // =====================================================================
    //  Devices: every tag of the project with its parts
    // =====================================================================
    public class Device
    {
        public string Tag = "";
        public readonly List<Xref.Place> Parts = new List<Xref.Place>();
        public SymbolEntity Main;             // the part with the part number (or the first part)
        public string Prefix = "";
        public string Component { get { return Main != null ? Main.Component ?? "" : ""; } }
        public string Description
        {
            get
            {
                Xref.Place d = Parts.FirstOrDefault(x => !string.IsNullOrEmpty(x.Symbol.Description));
                return d != null ? d.Symbol.Description : Function != null ? Function.FieldText("function").DisplayText : "";
            }
        }
        /// <summary>The part whose text on the drawing says what the device does (a valve, a sensor).</summary>
        public SymbolEntity Function { get { return Parts.Select(x => x.Symbol).FirstOrDefault(s => s.FieldText("function") != null && s.FieldText("function").DisplayText != ""); } }
        public string Places { get { return string.Join("  ", Parts.Select(x => x.Label)); } }
        public bool IsTerminal { get { return Tag.IndexOf(':') >= 0 || Parts.Any(x => x.Symbol.Def != null && x.Symbol.Def.Unique); } }
        public bool IsReference { get { return Parts.Any(x => Xref.IsReference(x.Symbol)); } }
    }

    public static class DeviceTools
    {
        private static readonly Regex numbered = new Regex(@"^(.*?)(\d+)$");

        /// <summary>All tagged symbols of the drawn pages (all options), grouped by tag, in page order.</summary>
        public static List<Device> Build(Project p)
        {
            Dictionary<string, Device> map = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
            List<Device> list = new List<Device>();
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "") continue;
                foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>())
                {
                    if (string.IsNullOrEmpty(s.Tag)) continue;
                    Device d;
                    if (!map.TryGetValue(s.Tag, out d))
                    {
                        d = new Device { Tag = s.Tag };
                        map[s.Tag] = d;
                        list.Add(d);
                    }
                    d.Parts.Add(new Xref.Place { Page = pg, Symbol = s, Column = Xref.ColumnOf(p, s.X) });
                }
            }
            foreach (Device d in list)
            {
                d.Main = d.Parts.Select(x => x.Symbol).FirstOrDefault(s => !string.IsNullOrEmpty(s.Component)) ?? d.Parts[0].Symbol;
                d.Prefix = PrefixOf(d);
            }
            return list;
        }

        /// <summary>Letter part of a tag: the tag prefix of its symbol, otherwise the tag without its number (-K12 -> -K).</summary>
        public static string PrefixOf(Device d)
        {
            foreach (Xref.Place x in d.Parts)
            {
                SymbolDef def = x.Symbol.Def;
                if (def != null && def.TagPrefix != "" && d.Tag.StartsWith(def.TagPrefix, StringComparison.OrdinalIgnoreCase)) return def.TagPrefix;
            }
            Match m = numbered.Match(d.Tag);
            return m.Success ? m.Groups[1].Value : d.Tag;
        }

        /// <summary>Gives every part of a device the new tag. Returns the number of changed symbols.</summary>
        public static int Rename(Project p, string oldTag, string newTag)
        {
            return Apply(p, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { oldTag, newTag } });
        }

        /// <summary>Renames several tags at once (A->B and B->A work too). Returns the number of changed symbols.</summary>
        public static int Apply(Project p, Dictionary<string, string> map)
        {
            int n = 0;
            foreach (Page pg in p.Pages)
            {
                if (pg.LoadError != null || pg.Generated != "") continue;
                foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>())
                {
                    string to;
                    if (string.IsNullOrEmpty(s.Tag) || !map.TryGetValue(s.Tag, out to) || to == s.Tag) continue;
                    s.Tag = to;
                    n++;
                }
            }
            return n;
        }

        /// <summary>
        /// New tags for the devices with the given prefixes, in drawing order (page, then column, then from top to bottom).
        /// pageBased = page number + counter on the page (-K3.1, -K3.2), otherwise one counter per prefix (-K1, -K2).
        /// Terminals, reference arrows and tags that are not "prefix + number" keep their tags.
        /// </summary>
        public static Dictionary<string, string> PlanRenumber(Project p, ICollection<string> prefixes, bool pageBased, int start)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<Device> all = Build(p);
            HashSet<string> taken = new HashSet<string>(all.Select(d => d.Tag), StringComparer.OrdinalIgnoreCase);
            List<Device> todo = all.Where(d => prefixes.Contains(d.Prefix) && !d.IsTerminal && !d.IsReference && Renumberable(d)).ToList();
            foreach (Device d in todo) taken.Remove(d.Tag);
            Func<Device, Xref.Place> first = d => d.Parts[0];
            todo = todo.OrderBy(d => p.Pages.IndexOf(first(d).Page)).ThenBy(d => first(d).Column).ThenBy(d => first(d).Symbol.Y).ThenBy(d => first(d).Symbol.X).ToList();
            Dictionary<string, int> counter = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Device d in todo)
            {
                string key = pageBased ? d.Prefix + "|" + first(d).Page.Id : d.Prefix;
                int c;
                if (!counter.TryGetValue(key, out c)) c = pageBased ? 0 : start - 1;
                string tag;
                do
                {
                    c++;
                    tag = pageBased ? d.Prefix + PageNumber(first(d).Page) + "." + c : d.Prefix + c;
                } while (taken.Contains(tag));
                counter[key] = c;
                taken.Add(tag);
                if (!string.Equals(tag, d.Tag, StringComparison.Ordinal)) map[d.Tag] = tag;
            }
            return map;
        }

        private static bool Renumberable(Device d)
        {
            if (!d.Tag.StartsWith(d.Prefix, StringComparison.OrdinalIgnoreCase)) return false;
            string rest = d.Tag.Substring(d.Prefix.Length);
            return Regex.IsMatch(rest, @"^\d+(\.\d+)?$");
        }

        /// <summary>Page number without leading zeros (003 -> 3, 012A -> 12A).</summary>
        public static string PageNumber(Page pg)
        {
            string s = pg.Id.TrimStart('0');
            return s == "" || !char.IsDigit(s[0]) ? (s == "" ? "0" : pg.Id) : s;
        }
    }

    // =====================================================================
    //  New tags for copied / inserted parts
    // =====================================================================
    public static class Retagger
    {
        /// <summary>
        /// Gives pasted or inserted symbols new tags. The items must already be on the page. Parts that had the same tag
        /// (coil and contacts of one device) get the same new tag; terminals get the next free number of their strip.
        /// Symbols without a tag prefix (reference arrows, PLC points) keep their tags.
        /// </summary>
        public static void Apply(Project p, IList<Entity> items)
        {
            List<SymbolEntity> syms = items.OfType<SymbolEntity>().Where(s => s.Def != null && s.Def.TagPrefix != "").ToList();
            Dictionary<SymbolEntity, string> old = syms.ToDictionary(s => s, s => s.Tag ?? "");
            foreach (SymbolEntity s in syms) s.Tag = "";
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (SymbolEntity s in syms)
            {
                string o = old[s];
                string to;
                if (o != "" && map.TryGetValue(o, out to)) { s.Tag = to; continue; }
                int colon = o.IndexOf(':');
                if (colon > 0) to = o.Substring(0, colon + 1) + NextTerminal(p, o.Substring(0, colon + 1));
                else to = p.NextTag(s.Def.TagPrefix);
                s.Tag = to;
                if (o != "") map[o] = to;
            }
        }

        /// <summary>Next free terminal number of a strip ("-X1:" -> 7 when -X1:6 is the highest).</summary>
        public static int NextTerminal(Project p, string strip)
        {
            int max = 0;
            foreach (Page pg in p.Pages)
                foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>())
                {
                    if (s.Tag == null || !s.Tag.StartsWith(strip, StringComparison.OrdinalIgnoreCase)) continue;
                    int n;
                    if (int.TryParse(s.Tag.Substring(strip.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) max = Math.Max(max, n);
                }
            return max + 1;
        }
    }

    // =====================================================================
    //  Circuit macros: saved groups of parts that are inserted again with new tags
    // =====================================================================
    public class MacroDef
    {
        public string Id = "";
        public LocText Name = new LocText();
        public string Category = "";
        public LocText Description = new LocText();
        public List<Entity> Entities = new List<Entity>();
        public string FilePath = "";

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["id"] = Id;
            o["name"] = Name.ToJson();
            o["category"] = Category;
            if (!Description.IsEmpty) o["description"] = Description.ToJson();
            o["entities"] = Entities.Select(e => (object)e.ToJson()).ToList();
            return o;
        }

        public static MacroDef FromJson(JsonObject o)
        {
            MacroDef m = new MacroDef { Id = o.Str("id"), Category = o.Str("category") };
            m.Name = LocText.FromJson(o["name"]);
            m.Description = LocText.FromJson(o["description"]);
            List<object> arr = o.Arr("entities");
            if (arr != null) foreach (JsonObject eo in arr.OfType<JsonObject>()) m.Entities.Add(Entity.FromJson(eo));
            return m;
        }

        public RectangleF Bounds
        {
            get
            {
                RectangleF b = RectangleF.Empty;
                bool valid = false;
                foreach (Entity e in Entities) { b = Geo.Union(b, e.Bounds(), valid); valid = true; }
                return b;
            }
        }
    }

    public static class MacroTools
    {
        /// <summary>File-name friendly id from a name ("Motor starter 3~" -> motor_starter_3).</summary>
        public static string SafeId(string name)
        {
            string s = (name ?? "").Trim().ToLowerInvariant().Replace('ı', 'i').Replace('ş', 's').Replace('ğ', 'g').Replace('ü', 'u').Replace('ö', 'o').Replace('ç', 'c');
            s = Regex.Replace(s.Normalize(NormalizationForm.FormD), @"\p{Mn}", "");
            s = Regex.Replace(s, @"[^a-z0-9]+", "_").Trim('_');
            return s == "" ? "macro" : s;
        }

        /// <summary>A macro from drawn parts. The parts are copied and moved so the top-left corner lies at 0,0 on the 5 mm grid.</summary>
        public static MacroDef Create(string id, string name, string lang, string category, IEnumerable<Entity> parts)
        {
            MacroDef m = new MacroDef { Id = id, Category = category ?? "" };
            m.Name.Set(lang, name);
            foreach (Entity e in parts) m.Entities.Add(e.Clone());
            RectangleF b = m.Bounds;
            float dx = -(float)Math.Floor(b.Left / 5) * 5, dy = -(float)Math.Floor(b.Top / 5) * 5;
            foreach (Entity e in m.Entities)
            {
                e.Move(dx, dy);
                if (e is WireEntity) ((WireEntity)e).Label = "";       // a new circuit gets new wire numbers
            }
            int i = 1;
            foreach (Entity e in m.Entities) e.Id = "e" + i++;
            return m;
        }

        public static void Save(Library lib, MacroDef m)
        {
            Directory.CreateDirectory(lib.MacrosFolder);
            if (m.FilePath == "") m.FilePath = Path.Combine(lib.MacrosFolder, m.Id + ".json");
            App.WriteText(m.FilePath, Json.Write(m.ToJson()));
            lib.Macros[m.Id] = m;
        }

        public static void Delete(Library lib, MacroDef m)
        {
            if (m.FilePath != "" && File.Exists(m.FilePath)) File.Delete(m.FilePath);
            lib.Macros.Remove(m.Id);
        }

        /// <summary>Copies of the macro parts (new ids are given when they are added to a page).</summary>
        public static List<Entity> Instantiate(MacroDef m)
        {
            return m.Entities.Select(e => e.Clone()).ToList();
        }
    }

    // =====================================================================
    //  PLC inputs / outputs: pages drawn from an I/O list
    // =====================================================================
    public class IoRow
    {
        public string Address = "", Description = "", Tag = "", Symbol = "", Type = "";
        public bool IsOutput;
    }

    public class IoSettings
    {
        public string PlcTag = "-A1";
        public string PartNo = "";
        public int PerPage = 8;
        public bool Octal = true;                     // Mitsubishi: X0..X7, X10..X17
        public string InputSymbol = "contact_no_s";
        public string OutputSymbol = "relay_coil_24vdc";
        public string TerminalStrip = "-X2";          // empty = no terminals
        public string Plus = "24V", Minus = "0V";
        public bool AddressAsWireNumber = true;
        public string Lang = "tr";
        public bool Cards = true;                     // a whole card per page (FX5-16EX, FX5-16EYT) when the addresses are X / Y in octal
    }

    public static class PlcIo
    {
        private static readonly string[] AddrHeads = { "address", "adres", "i/o", "io", "operand", "addr" };
        private static readonly string[] DescHeads = { "description", "açıklama", "aciklama", "comment", "yorum", "name", "isim", "function", "fonksiyon" };
        private static readonly string[] TagHeads = { "tag", "etiket", "device", "cihaz", "bmk" };
        private static readonly string[] SymHeads = { "symbol", "sembol" };
        private static readonly string[] TypeHeads = { "type", "tip", "tür", "tur", "kind" };

        /// <summary>
        /// Reads an I/O list pasted from Excel (tab separated) or a CSV file (; or ,). The first line may name the columns
        /// (address, description, tag, symbol, type); without names the order is address, description, tag.
        /// </summary>
        public static List<IoRow> Parse(string text)
        {
            List<IoRow> rows = new List<IoRow>();
            if (string.IsNullOrWhiteSpace(text)) return rows;
            string first = text.TrimStart().Split('\n')[0];
            char sep = first.IndexOf('\t') >= 0 ? '\t' : first.IndexOf(';') >= 0 ? ';' : ',';
            // from Excel (tabs) a cell may have several lines; a CSV file is read line by line
            List<List<string>> lines = (sep == '\t' ? Forms.TableClip.Read(text).Select(x => x.Select(c => c.Replace("\n", " ")).ToList())
                : text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => Cells(l, sep))).Where(x => x.Any(c => c.Trim() != "")).ToList();
            if (lines.Count == 0) return rows;
            List<string> head = lines[0].Select(c => c.Trim().ToLowerInvariant()).ToList();
            int ia = Col(head, AddrHeads), id = Col(head, DescHeads), it = Col(head, TagHeads), isy = Col(head, SymHeads), ity = Col(head, TypeHeads);
            int from = 1;
            if (ia < 0 && id < 0 && it < 0) { ia = 0; id = 1; it = 2; from = 0; }
            for (int i = from; i < lines.Count; i++)
            {
                List<string> c = lines[i];
                Func<int, string> get = k => k >= 0 && k < c.Count ? c[k].Trim() : "";
                IoRow r = new IoRow { Address = get(ia), Description = get(id), Tag = get(it), Symbol = get(isy), Type = get(ity) };
                if (r.Address == "" && r.Description == "" && r.Tag == "") continue;
                rows.Add(r);
            }
            return rows;
        }

        private static int Col(List<string> head, string[] names)
        {
            for (int i = 0; i < head.Count; i++)
                if (names.Any(n => head[i] == n || head[i].StartsWith(n + " ") || head[i].StartsWith(n + "("))) return i;
            return -1;
        }

        private static List<string> Cells(string line, char sep)
        {
            List<string> cells = new List<string>();
            StringBuilder cur = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (quoted)
                {
                    if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else if (ch == '"') quoted = false;
                    else cur.Append(ch);
                }
                else if (ch == '"' && cur.Length == 0) quoted = true;
                else if (ch == sep) { cells.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(ch);
            }
            cells.Add(cur.ToString());
            return cells;
        }

        /// <summary>Is the address an output? Y (Mitsubishi), Q / %Q (IEC), DO, or a type column that says so.</summary>
        public static bool IsOutput(IoRow r)
        {
            string t = (r.Type ?? "").Trim().ToLowerInvariant();
            if (t.StartsWith("o") || t.StartsWith("ç") || t.StartsWith("c") || t == "do" || t == "q") return true;
            if (t.StartsWith("i") || t.StartsWith("g") || t == "di") return false;
            string a = (r.Address ?? "").Trim().ToUpperInvariant().TrimStart('%');
            return a.StartsWith("Y") || a.StartsWith("Q") || a.StartsWith("DO") || a.StartsWith("A") && !a.StartsWith("AI");
        }

        /// <summary>The address after this one: X7 -> X10 (octal), I0.7 -> I1.0, DI9 -> DI10. Leading zeros are kept.</summary>
        public static string NextAddress(string a, bool octal)
        {
            if (string.IsNullOrEmpty(a)) return "";
            Match m = Regex.Match(a, @"^(.*?)(\d+)\.(\d+)$");
            if (m.Success)
            {
                int by = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), bit = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) + 1;
                if (bit > 7) { bit = 0; by++; }
                return m.Groups[1].Value + by + "." + bit;
            }
            m = Regex.Match(a, @"^(.*?)(\d+)$");
            if (!m.Success) return a;
            string pre = m.Groups[1].Value, digits = m.Groups[2].Value;
            bool oct = octal && Regex.IsMatch(pre, @"^[XxYy]$") && digits.All(c => c <= '7');
            long n = oct ? Convert.ToInt64(digits, 8) + 1 : long.Parse(digits, CultureInfo.InvariantCulture) + 1;
            string s = oct ? Convert.ToString(n, 8) : n.ToString(CultureInfo.InvariantCulture);
            if (digits.Length > 1 && digits[0] == '0') s = s.PadLeft(digits.Length, '0');
            return pre + s;
        }

        /// <summary>Rows without an address get the address after the previous row of the same kind.</summary>
        public static void FillAddresses(List<IoRow> rows, bool octal, string firstInput = "X0", string firstOutput = "Y0")
        {
            string lastIn = null, lastOut = null;
            bool previous = false;
            foreach (IoRow r in rows)
            {
                if (r.Address != "") { r.IsOutput = IsOutput(r); }
                else
                {
                    // no address: the type column decides, otherwise the line continues the kind of the line above
                    string t = (r.Type ?? "").Trim().ToLowerInvariant();
                    r.IsOutput = t != "" ? IsOutput(r) : previous;
                    string last = r.IsOutput ? lastOut : lastIn;
                    r.Address = last == null ? (r.IsOutput ? firstOutput : firstInput) : NextAddress(last, octal);
                }
                if (r.IsOutput) lastOut = r.Address; else lastIn = r.Address;
                previous = r.IsOutput;
            }
        }

        /// <summary>Symbol for an input / output: the symbol column, then the tag letter (-B sensor, -S button, -Y valve, -H lamp), then the default.</summary>
        public static string SymbolFor(Library lib, IoRow r, IoSettings s)
        {
            if (r.Symbol != "" && lib.FindSymbol(r.Symbol) != null) return r.Symbol;
            string letter = Regex.Match((r.Tag ?? "").TrimStart('-', '+', '='), @"^[A-Za-z]").Value.ToUpperInvariant();
            string id = null;
            if (!r.IsOutput)
            {
                if (letter == "B") id = "sensor_proximity_pnp";
                else if (letter == "S") id = "pushbutton_no";
                else if (letter == "K") id = "contact_no_s";
            }
            else
            {
                if (letter == "Y") id = "solenoid_valve_5_2";
                else if (letter == "H" || letter == "P") id = "lamp_s";
                else if (letter == "K" || letter == "Q") id = "relay_coil_24vdc";
            }
            if (id != null && lib.FindSymbol(id) != null) return id;
            string def = r.IsOutput ? s.OutputSymbol : s.InputSymbol;
            return lib.FindSymbol(def) != null ? def : (r.IsOutput ? "relay_coil_24vdc" : "contact_no_s");
        }

        // layout (mm)
        private const float RailTop = 40, InSym = 95, InTerm = 145, InPlc = 195, InZero = 225, TextY = 232;
        private const float OutPlc = 55, OutTerm = 110, OutLoad = 160, OutZero = 215;

        /// <summary>
        /// Draws the I/O pages: one column per address, the PLC point at the bottom (inputs) or at the top (outputs), the sensor
        /// or load with its tag, a terminal of the field strip and the function text under each column. The pages get
        /// numbers when they are inserted into the project.
        /// </summary>
        public static List<Page> Generate(Project p, Library lib, List<IoRow> rows, IoSettings s)
        {
            FillAddresses(rows, s.Octal);
            if (s.Cards && CanUseCards(lib, rows)) return GenerateCards(p, lib, rows, s);
            List<Page> pages = new List<Page>();
            Dictionary<string, int> tagMax = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int terminal = s.TerminalStrip != "" ? Retagger.NextTerminal(p, s.TerminalStrip + ":") : 0;
            bool first = !p.Pages.Any(pg => pg.Entities.OfType<SymbolEntity>().Any(x => string.Equals(x.Tag, s.PlcTag, StringComparison.OrdinalIgnoreCase) && x.Component != ""));
            int per = s.PerPage >= 16 ? 16 : 8;
            foreach (bool output in new[] { false, true })
            {
                List<IoRow> group = rows.Where(r => r.IsOutput == output).ToList();
                for (int k = 0; k < group.Count; k += per)
                {
                    List<IoRow> chunk = group.Skip(k).Take(per).ToList();
                    Page pg = new Page { Type = "electrical", Modified = true };
                    string range = chunk[0].Address + (chunk.Count > 1 ? " - " + chunk[chunk.Count - 1].Address : "");
                    pg.Title.Set("tr", (output ? "PLC çıkışları " : "PLC girişleri ") + range);
                    pg.Title.Set("en", (output ? "PLC outputs " : "PLC inputs ") + range);
                    float pitch = per == 16 ? 23.75f : 45f, x0 = per == 16 ? 30f : 40f;
                    Add(pg, new TextEntity { X = 20, Y = 25, Text = pg.Title.Get(s.Lang), Size = 4, Bold = true });
                    if (lib.FindSymbol("plc_module") != null && s.PlcTag != "")
                    {
                        // the PLC itself (tag and part number) once per page; the part number only on the first one
                        SymbolEntity module = new SymbolEntity { Symbol = "plc_module", X = 345, Y = 22, Tag = s.PlcTag };
                        module.Description = (output ? Lang(s, "Çıkışlar", "Outputs") : Lang(s, "Girişler", "Inputs")) + " " + range;
                        if (first && s.PartNo != "") { module.Component = s.PartNo; first = false; }
                        Add(pg, module);
                    }
                    float right = x0 + (chunk.Count - 1) * pitch + (per == 16 ? 15 : 25);
                    bool three = false;
                    if (!output) Rail(pg, RailTop, Math.Max(right, 120), s.Plus);
                    for (int i = 0; i < chunk.Count; i++)
                    {
                        IoRow r = chunk[i];
                        float x = x0 + i * pitch;
                        string symId = SymbolFor(lib, r, s);
                        SymbolDef def = lib.FindSymbol(symId);
                        string tag = r.Tag != "" ? r.Tag : NextTag(p, def != null ? def.TagPrefix : "", tagMax);
                        string wireNo = s.AddressAsWireNumber ? r.Address : "";
                        SymbolEntity dev = new SymbolEntity { Symbol = symId, Tag = tag };
                        string term = s.TerminalStrip != "" ? s.TerminalStrip + ":" + terminal++ : "";
                        if (!output)
                        {
                            bool wires3 = def != null && def.Pins.Count == 3;                    // a sensor: +, - and its signal
                            PinDef sig = wires3 ? def.Pins[2] : null;
                            dev.X = sig != null ? x - sig.X : x; dev.Y = def == null ? InSym : InSym - (def.Pins[0].Y + def.Pins[def.Pins.Count - 1].Y) / 2;
                            Add(pg, dev);
                            PointF top = dev.ToPage(0, -10), bottom = dev.ToPage(0, 10);
                            if (def != null && def.Pins.Count > 0) top = dev.ToPage(def.Pins[0].X, def.Pins[0].Y);
                            if (def != null && def.Pins.Count > 1) bottom = dev.ToPage(def.Pins[1].X, def.Pins[1].Y);
                            Add(pg, Wire(Pts(top.X, RailTop, top.X, top.Y), ""));
                            PointF outPin = sig != null ? dev.ToPage(sig.X, sig.Y) : bottom;
                            if (sig != null)
                            {
                                // the - goes round the sensor down to its rail
                                three = true;
                                float side = dev.Bounds().Right + 2.5f;
                                Add(pg, Wire(new List<PointF> { bottom, new PointF(bottom.X, bottom.Y - 5), new PointF(side, bottom.Y - 5), new PointF(side, InZero) }, ""));
                            }
                            float plcPin = InPlc - 10;
                            if (term != "")
                            {
                                Add(pg, new SymbolEntity { Symbol = "terminal_v", X = x, Y = InTerm - 2.5f, Tag = term });
                                Add(pg, Wire(Route(outPin, new PointF(x, InTerm - 2.5f)), wireNo));
                                Add(pg, Wire(Pts(x, InTerm + 2.5f, x, plcPin), wireNo));
                            }
                            else Add(pg, Wire(Route(outPin, new PointF(x, plcPin)), wireNo));
                            Add(pg, new SymbolEntity { Symbol = "plc_input", X = x, Y = InPlc, Description = r.Address });
                        }
                        else
                        {
                            Add(pg, new SymbolEntity { Symbol = "plc_output", X = x, Y = OutPlc, Description = r.Address });
                            dev.X = def != null && def.Pins.Count > 0 ? x - def.Pins[0].X : x; dev.Y = def == null || def.Pins.Count < 2 ? OutLoad : OutLoad - (def.Pins[0].Y + def.Pins[1].Y) / 2;
                            Add(pg, dev);
                            PointF top = dev.ToPage(0, -10), bottom = dev.ToPage(0, 10);
                            if (def != null && def.Pins.Count > 0) top = dev.ToPage(def.Pins[0].X, def.Pins[0].Y);
                            if (def != null && def.Pins.Count > 1) bottom = dev.ToPage(def.Pins[1].X, def.Pins[1].Y);
                            float plcPin = OutPlc + 10;
                            if (term != "")
                            {
                                Add(pg, Wire(Pts(x, plcPin, x, OutTerm - 2.5f), wireNo));
                                Add(pg, new SymbolEntity { Symbol = "terminal_v", X = x, Y = OutTerm - 2.5f, Tag = term });
                                Add(pg, Wire(Route(new PointF(x, OutTerm + 2.5f), top), wireNo));
                            }
                            else Add(pg, Wire(Route(new PointF(x, plcPin), top), wireNo));
                            Add(pg, Wire(Pts(bottom.X, bottom.Y, bottom.X, OutZero), ""));
                        }
                        if (r.Description != "")
                            Add(pg, new TextEntity { X = x, Y = TextY, Text = Wrap(r.Description, per == 16 ? 11 : 18, 3), Size = 2.5f, Align = HAlign.Center, VAlign = VAlign.Top });
                    }
                    if (three) Rail(pg, InZero, Math.Max(right, 120), s.Minus);
                    if (output) Rail(pg, OutZero, Math.Max(right, 120), s.Minus);
                    pages.Add(pg);
                }
            }
            return pages;
        }

        // ------------------------------------------------------------ whole cards, as on Kaban's sheets
        private const string InCard = "plc_fx5_16ex_es", OutCard = "plc_fx5_16eyt_ess";

        /// <summary>Whether the points can be drawn on the library's FX5 cards: X / Y addresses counted in octal.</summary>
        public static bool CanUseCards(Library lib, List<IoRow> rows)
        {
            return lib.FindSymbol(InCard) != null && lib.FindSymbol(OutCard) != null && rows.Count > 0 && rows.All(r => Regex.IsMatch(r.Address, "^[XxYy][0-7]{1,4}$"));
        }

        /// <summary>A page for each card of 16 points: the card as one component with the function of each terminal, the sensors or
        /// relays on it, the supply lines with their references.</summary>
        private static List<Page> GenerateCards(Project p, Library lib, List<IoRow> rows, IoSettings s)
        {
            List<Page> pages = new List<Page>();
            Dictionary<string, int> tagMax = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> tags = new HashSet<string>(p.Pages.SelectMany(g => g.Entities.OfType<SymbolEntity>()).Select(x => x.Tag ?? ""), StringComparer.OrdinalIgnoreCase);
            string cardTag = s.PlcTag;
            foreach (var card in rows.GroupBy(r => new { r.IsOutput, No = Convert.ToInt32(r.Address.Substring(1), 8) / 16 }).OrderBy(g => g.Key.IsOutput).ThenBy(g => g.Key.No))
            {
                bool output = card.Key.IsOutput;
                Page pg = new Page { Type = "electrical", Modified = true };
                Func<int, string> address = i => (output ? "Y" : "X") + Convert.ToString(card.Key.No * 16 + i, 8);
                pg.Title.Set("tr", (output ? "PLC çıkışları " : "PLC girişleri ") + cardTag.TrimStart('-') + " " + address(0) + " - " + address(15));
                pg.Title.Set("en", (output ? "PLC outputs " : "PLC inputs ") + cardTag.TrimStart('-') + " " + address(0) + " - " + address(15));
                SymbolEntity c = new SymbolEntity { Symbol = output ? OutCard : InCard, X = 45, Y = output ? 95.5f : 190, Tag = cardTag, Component = s.PartNo != "" ? s.PartNo : output ? "FX5-16EYT/ESS" : "FX5-16EX/ES" };
                SymbolDef def = c.Def ?? lib.FindSymbol(c.Symbol);
                Add(pg, c);
                Func<string, PointF> pin = n => { PinDef d = def.Pins.First(x => x.Name == n); return c.ToPage(d.X, d.Y); };
                // the supply lines: at the top for inputs, at the bottom for outputs
                float yPlus = output ? 230 : 20, yMinus = output ? 225 : 25;
                foreach (var line in new[] { new { Y = yMinus, Name = s.Minus }, new { Y = yPlus, Name = s.Plus } })
                {
                    Add(pg, Wire(Pts(25, line.Y, 395.5f, line.Y), line.Name));
                    Add(pg, new SymbolEntity { Symbol = "ref_continue", X = 25, Y = line.Y, Tag = line.Name });
                    Add(pg, new SymbolEntity { Symbol = "ref_continue", X = 395.5f, Y = line.Y, Tag = line.Name });
                }
                if (output) foreach (string v in new[] { "+V0", "+V1" }) { PointF q = pin(v); Add(pg, Wire(Pts(q.X, q.Y, q.X, yPlus), "")); }
                else { PointF q = pin("S/S"); Add(pg, Wire(Pts(q.X, q.Y, q.X, yMinus), "")); }
                foreach (IoRow r in card.OrderBy(x => Convert.ToInt32(x.Address.Substring(1), 8)))
                {
                    int i = Convert.ToInt32(r.Address.Substring(1), 8) % 16;
                    string terminal = output ? "Y" + Convert.ToString(i, 8) : "X" + Convert.ToString(i, 8).PadLeft(2, '0');
                    if (r.Description != "") c.SetField(terminal, Wrap(r.Description, 22, 3), "");
                    PointF at = pin(terminal);
                    string id = SymbolFor(lib, r, s);
                    if (r.Symbol == "")
                    {
                        // Kaban's own symbols for the usual parts
                        string own = !output && Regex.IsMatch(r.Tag, "^-?SN\\d", RegexOptions.IgnoreCase) ? "sensor_magnetic_pnp" : id;
                        if (lib.FindSymbol(own) != null) id = own;
                    }
                    SymbolDef dd = lib.FindSymbol(id);
                    if (dd == null || dd.Pins.Count < 2) continue;
                    string wireNo = s.AddressAsWireNumber ? r.Address : "";
                    PinDef first = dd.Pins[0], last = dd.Pins.Count == 3 ? dd.Pins[2] : dd.Pins[1];
                    SymbolEntity dev = new SymbolEntity { Symbol = id, Tag = r.Tag != "" ? r.Tag : NextTag(p, dd.TagPrefix, tagMax) };
                    PinDef towards = output ? first : last;
                    dev.X = at.X - towards.X;
                    dev.Y = output ? 160 - first.Y : 76.25f - first.Y;
                    Add(pg, dev);
                    PointF a = dev.ToPage(first.X, first.Y), b = dev.ToPage(last.X, last.Y);
                    if (output)
                    {
                        Add(pg, Wire(Pts(at.X, at.Y, a.X, a.Y), wireNo));
                        Add(pg, Wire(Pts(b.X, b.Y, b.X, yMinus), ""));
                    }
                    else
                    {
                        Add(pg, Wire(Pts(a.X, yPlus, a.X, a.Y), ""));
                        if (dd.Pins.Count == 3) { PointF m = dev.ToPage(dd.Pins[1].X, dd.Pins[1].Y); Add(pg, Wire(Pts(m.X, yMinus, m.X, m.Y), "")); }
                        Add(pg, Wire(Pts(b.X, b.Y, at.X, at.Y), wireNo));
                    }
                }
                pages.Add(pg);
                tags.Add(cardTag);
                string nextTag = WireTools.NextLabel(cardTag, tags.Contains);
                if (nextTag != "") cardTag = nextTag;
            }
            return pages;
        }

        /// <summary>Supply rail across the page; with a name it comes from and goes on to the other pages through reference arrows.</summary>
        private static void Rail(Page pg, float y, float right, string name)
        {
            const float left = 25;
            if (!string.IsNullOrEmpty(name)) Add(pg, new SymbolEntity { Symbol = "ref_continue", X = left, Y = y, Tag = name });
            Add(pg, Wire(Pts(left, y, right, y), name));
            if (!string.IsNullOrEmpty(name)) Add(pg, new SymbolEntity { Symbol = "ref_continue", X = right, Y = y, Tag = name });
        }

        private static WireEntity Wire(List<PointF> pts, string label)
        {
            WireEntity w = new WireEntity { Label = label ?? "" };
            w.Points.AddRange(pts);
            return w;
        }

        private static void Add(Page pg, Entity e)
        {
            e.Id = pg.NewId();
            pg.Entities.Add(e);
        }

        private static List<PointF> Pts(float x1, float y1, float x2, float y2)
        {
            return new List<PointF> { new PointF(x1, y1), new PointF(x2, y2) };
        }

        /// <summary>Wire between two points with horizontal and vertical segments only (across first, then down).</summary>
        private static List<PointF> Route(PointF a, PointF b)
        {
            if (Math.Abs(a.X - b.X) < 0.01f || Math.Abs(a.Y - b.Y) < 0.01f) return new List<PointF> { a, b };
            return new List<PointF> { a, new PointF(b.X, a.Y), b };
        }

        private static string Lang(IoSettings s, string tr, string en) { return s.Lang == "tr" ? tr : en; }

        private static string NextTag(Project p, string prefix, Dictionary<string, int> max)
        {
            if (prefix == "") return "";
            int n;
            if (!max.TryGetValue(prefix, out n))
            {
                string t = p.NextTag(prefix);
                int.TryParse(t.TrimStart('-').Substring(prefix.TrimStart('-').Length), out n);
                n--;
            }
            n++;
            max[prefix] = n;
            return (prefix[0] == '-' && p.NextTag(prefix)[0] != '-' ? prefix.Substring(1) : prefix) + n;
        }

        /// <summary>Breaks a text into lines of at most width characters (at most maxLines lines).</summary>
        public static string Wrap(string text, int width, int maxLines)
        {
            List<string> lines = new List<string>();
            StringBuilder cur = new StringBuilder();
            foreach (string w in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (cur.Length > 0 && cur.Length + 1 + w.Length > width) { lines.Add(cur.ToString()); cur.Clear(); }
                if (cur.Length > 0) cur.Append(' ');
                cur.Append(w);
            }
            if (cur.Length > 0) lines.Add(cur.ToString());
            if (lines.Count > maxLines)
            {
                lines = lines.Take(maxLines).ToList();
                lines[maxLines - 1] = lines[maxLines - 1].TrimEnd('.') + "…";
            }
            return string.Join("\n", lines);
        }
    }

    // =====================================================================
    //  Potential tracing: the wires that are connected to each other directly
    // =====================================================================
    public class PotentialTrace
    {
        public List<WireEntity> Wires = new List<WireEntity>();       // on the page that was clicked
        public string Name = "";                                        // wire number or reference name ("" = unknown)
        public List<KeyValuePair<Page, List<Entity>>> Elsewhere = new List<KeyValuePair<Page, List<Entity>>>();
        public List<string> Ends = new List<string>();                  // device pins at the ends, e.g. -F2:2
    }

    public static class Potential
    {
        public static PotentialTrace Trace(Project p, Page page, WireEntity start, Func<Entity, bool> visible)
        {
            PotentialTrace t = new PotentialTrace();
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => visible(w)).ToList();
            if (!wires.Contains(start)) wires.Add(start);
            List<WireEntity> net = WireTools.Nets(wires).FirstOrDefault(n => n.Contains(start)) ?? new List<WireEntity> { start };
            t.Wires = net;
            t.Ends = WireTools.Ends(page, net, visible);
            WireEntity named = net.FirstOrDefault(w => !string.IsNullOrEmpty(w.Label));
            List<SymbolEntity> refs = RefsOn(page, net, visible);
            if (named != null) t.Name = named.Label;
            else if (refs.Count > 0) t.Name = refs[0].Tag;
            HashSet<string> refTags = new HashSet<string>(refs.Select(r => r.Tag).Where(x => !string.IsNullOrEmpty(x)), StringComparer.OrdinalIgnoreCase);
            string label = named != null ? named.Label : "";
            foreach (Page pg in p.Pages)
            {
                if (pg == page || pg.LoadError != null || pg.Generated != "") continue;
                List<WireEntity> pw = pg.Entities.OfType<WireEntity>().Where(w => visible(w)).ToList();
                List<Entity> found = new List<Entity>();
                foreach (List<WireEntity> n in WireTools.Nets(pw))
                {
                    bool same = label != "" && n.Any(w => string.Equals(w.Label, label, StringComparison.OrdinalIgnoreCase));
                    if (!same && refTags.Count > 0) same = RefsOn(pg, n, visible).Any(r => refTags.Contains(r.Tag ?? ""));
                    if (same) found.AddRange(n);
                }
                if (found.Count > 0) t.Elsewhere.Add(new KeyValuePair<Page, List<Entity>>(pg, found));
            }
            return t;
        }

        /// <summary>Reference arrows whose pin touches the end of one of the wires.</summary>
        private static List<SymbolEntity> RefsOn(Page page, List<WireEntity> net, Func<Entity, bool> visible)
        {
            List<SymbolEntity> list = new List<SymbolEntity>();
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>())
            {
                if (!visible(s) || !Xref.IsReference(s)) continue;
                foreach (PointF pin in s.PinPositions())
                    if (net.Any(w => Geo.Dist(w.Points[0], pin) < 0.05f || Geo.Dist(w.Points[w.Points.Count - 1], pin) < 0.05f || w.Hit(pin, 0.05f)))
                    { list.Add(s); break; }
            }
            return list;
        }
    }

    // =====================================================================
    //  Cables
    // =====================================================================
    public static class CableTools
    {
        /// <summary>
        /// Puts wires into a cable. Cores are given in drawing order (left to right, top to bottom): a number counts up
        /// (1, 2, 3 ...), a list such as BN,BU,BK is used in turn, any other text is given to every wire.
        /// </summary>
        public static void AssignCores(List<WireEntity> wires, string cable, string firstCore)
        {
            List<WireEntity> ordered = wires.OrderBy(w => Math.Min(w.Points[0].X, w.Points[w.Points.Count - 1].X)).ThenBy(w => Math.Min(w.Points[0].Y, w.Points[w.Points.Count - 1].Y)).ToList();
            string[] list = (firstCore ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray();
            int n;
            bool counting = list.Length == 1 && int.TryParse(list[0], out n);
            int.TryParse(list.Length == 1 ? list[0] : "", out n);
            for (int i = 0; i < ordered.Count; i++)
            {
                ordered[i].Cable = cable;
                ordered[i].Core = counting ? (n + i).ToString() : list.Length > 1 ? (i < list.Length ? list[i] : "") : (list.Length == 1 ? list[0] : "");
            }
        }
    }
}
