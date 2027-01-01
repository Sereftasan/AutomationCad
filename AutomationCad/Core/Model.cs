using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace AutomationCad.Core
{
    // =====================================================================
    //  Library: symbols, component database, translations
    // =====================================================================
    public class PinDef
    {
        public string Name = "";
        public float X, Y;
        public bool HasLabelPos;
        public float LabelX, LabelY;
        public bool Spare;                     // may stay without a wire: a free input, a second contact, a network socket (the others are marked red while open)
        public string Color = "";              // the colour of its own cable's core here (WireColor); a placed component starts with it
    }

    /// <summary>One direction in which a component stands in the list, ready to be placed: "Terminal, horizontal". The drawing is the same one.</summary>
    public class Placing
    {
        public LocText Name = new LocText();
        public int Rot;
        public bool Mirror;

        /// <summary>How a list or a drag names it: terminal_v, terminal_v|90, terminal_link_down|180m.</summary>
        public static string Key(string id, int rot, bool mirror) { return rot == 0 && !mirror ? id : id + "|" + rot + (mirror ? "m" : ""); }

        public static string Split(string key, out int rot, out bool mirror)
        {
            rot = 0;
            mirror = false;
            int i = (key ?? "").IndexOf('|');
            if (i < 0) return key ?? "";
            string s = key.Substring(i + 1);
            mirror = s.EndsWith("m", StringComparison.Ordinal);
            int.TryParse(s.TrimEnd('m'), out rot);
            return key.Substring(0, i);
        }

        public static string IdOf(string key) { int r; bool m; return Split(key, out r, out m); }
    }

    public class SymbolDef
    {
        public string Id = "";
        public LocText Name = new LocText();
        public string Category = "";
        public string TagPrefix = "";
        public float TagX = 4, TagY = -3;
        public float TagSize = 3f;
        public HAlign TagAlign = HAlign.Left;  // which end of the tag stands at tagPos
        public bool TagBold = true;
        public bool ShowPinNames = true;
        public bool Unique;                    // true: the tag (terminal / connector number) may exist only once per option combination
        public Dictionary<string, LocText> FieldNames = new Dictionary<string, LocText>();   // plain names of its texts for the property list: SW1 = "Rotary switch SW1"
        public List<PinDef> Pins = new List<PinDef>();
        public List<Entity> Graphics = new List<Entity>();
        public string FilePath = "";
        /// <summary>From library\symbols_old: not offered any more, still drawn where a drawing has it.</summary>
        public bool Retired;
        public bool Converted;                 // a converted drawing brought it along; library\converted.json knows the library's own one
        public List<Placing> Placings = new List<Placing>();       // the directions it stands in the list with; none: once, as drawn
        public Replacement ReplacedBy;         // the present component that takes its place, if there is one
        /// <summary>Two connection points of an earlier component that are one terminal (its contact and the far end of its lead).</summary>
        public bool SameTerminal(int a, int b) { return ReplacedBy != null && ReplacedBy.Same(a, b); }
        public int Rev = 1;                    // counts the times its pins were moved; the earlier drawings are id@1, id@2 ...
        public string Card = "";               // the model of a PLC card that stands side by side with others (PlcLine)
        /// <summary>The body of such a card: its first drawn part.</summary>
        public RectangleF CardBox { get { return Graphics.Count > 0 ? Graphics[0].Bounds() : LocalBounds; } }
        public string ProjectFolder = "";      // not empty: a symbol of a project (project folder\symbols), not of the library

        private CircleEntity[] circles;
        /// <summary>The component draws the terminal at this connection point itself, as a circle (FileFormat.md): no second mark beside it on paper.</summary>
        public CircleEntity OwnCircle(int pin)
        {
            CircleEntity[] known = circles;
            if (known == null || known.Length != Pins.Count)
            {
                known = new CircleEntity[Pins.Count];
                // each circle to the connection point nearest to it, the closest pairs first; on a motor the line between them is longer
                var pairs = Graphics.OfType<CircleEntity>().Where(c => !c.Fill && string.IsNullOrEmpty(c.Color) && c.R >= 0.6f && c.R <= 4f)
                    .SelectMany(c => Pins.Select((p, i) => new { c, i, far = Math.Round(Math.Sqrt((c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y)), 2) }))
                    .Where(x => x.far - x.c.R <= (x.c.R <= 1.2f ? 6.2 : 3.6)).OrderBy(x => x.far).ToList();
                Dictionary<CircleEntity, double> taken = new Dictionary<CircleEntity, double>();
                foreach (var x in pairs)
                {
                    double was;
                    bool again = taken.TryGetValue(x.c, out was);
                    if (known[x.i] != null || again && (was != x.far || x.c.R > 1.2f)) continue;          // the circle of a strip terminal is that of both its sides
                    if (x.c.R > 1.2f && pairs.Count(y => y.c == x.c && y.far == x.far) > 1) continue;       // a lamp: its body, not a terminal
                    known[x.i] = x.c;
                    taken[x.c] = x.far;
                }
                circles = known;
            }
            return pin >= 0 && pin < known.Length ? known[pin] : null;
        }

        private RectangleF? bounds;

        public RectangleF LocalBounds
        {
            get
            {
                if (bounds == null)
                {
                    RectangleF r = RectangleF.Empty;
                    bool valid = false;
                    foreach (Entity g in Graphics)
                    {
                        if (g is RawEntity || g is TextEntity && ((TextEntity)g).Field != "") continue;     // what is filled in stands beside it
                        r = Geo.Union(r, g.Bounds(), valid);
                        valid = true;
                    }
                    foreach (PinDef p in Pins)
                    {
                        r = Geo.Union(r, new RectangleF(p.X, p.Y, 0, 0), valid);
                        valid = true;
                    }
                    if (!valid) r = new RectangleF(-5, -5, 10, 10);
                    if (r.Width < 2) r.Inflate(1, 0);
                    if (r.Height < 2) r.Inflate(0, 1);
                    bounds = r;
                }
                return bounds.Value;
            }
        }

        private bool? valueAtTag;
        /// <summary>What the value under the tag is called (Rated current, Power); null: this component has none, or a place of its own for it.</summary>
        public LocText ValueName
        {
            get
            {
                if (valueAtTag == null) valueAtTag = FieldNames.ContainsKey(SymbolEntity.ValueField) && !Graphics.OfType<TextEntity>().Any(t => t.Field == SymbolEntity.ValueField);
                return valueAtTag.Value ? FieldNames[SymbolEntity.ValueField] : null;
            }
        }

        public static SymbolDef FromJson(JsonObject o)
        {
            SymbolDef d = new SymbolDef();
            d.Id = o.Str("id");
            d.Name = LocText.FromJson(o["name"]);
            d.Category = o.Str("category");
            d.TagPrefix = o.Str("tagPrefix");
            d.ShowPinNames = o.Bool("showPinNames", true);
            d.Card = o.Str("card");
            d.Rev = Math.Max(1, (int)o.Num("rev", 1));
            d.ReplacedBy = Replacement.FromJson(o.Obj("replacedBy"));
            foreach (JsonObject x in (o.Arr("placings") ?? new List<object>()).OfType<JsonObject>())
                d.Placings.Add(new Placing { Name = LocText.FromJson(x["name"]), Rot = (int)x.Num("rot"), Mirror = x.Bool("mirror") });
            d.TagSize = o.F("tagSize", 3f);
            d.TagAlign = Geo.ParseEnum(o.Str("tagAlign"), HAlign.Left);
            d.TagBold = o.Bool("tagBold", true);
            // Terminals and connector pins: their number may exist only once (per option combination).
            d.Unique = o.Has("unique") ? o.Bool("unique") : d.Category.IndexOf("Connection", StringComparison.OrdinalIgnoreCase) >= 0;
            JsonObject fn = o.Obj("fieldNames");
            if (fn != null) foreach (string k in fn.Keys) d.FieldNames[k] = LocText.FromJson(fn[k]);
            List<object> tp = o.Arr("tagPos");
            if (tp != null && tp.Count >= 2 && tp[0] is double && tp[1] is double)
            {
                d.TagX = (float)(double)tp[0];
                d.TagY = (float)(double)tp[1];
            }
            List<object> pins = o.Arr("pins");
            if (pins != null)
                foreach (object x in pins)
                {
                    JsonObject po = x as JsonObject;
                    if (po == null) continue;
                    PinDef p = new PinDef { Name = po.Str("name"), X = po.F("x"), Y = po.F("y"), Color = WireColor.Keep(po.Str("color")), Spare = po.Bool("spare") };
                    if (po.Has("lx") && po.Has("ly")) { p.HasLabelPos = true; p.LabelX = po.F("lx"); p.LabelY = po.F("ly"); }
                    d.Pins.Add(p);
                }
            List<object> gr = o.Arr("graphics");
            if (gr != null)
                foreach (object x in gr)
                {
                    JsonObject go = x as JsonObject;
                    if (go != null) d.Graphics.Add(Entity.FromJson(go));
                }
            return d;
        }
    }

    public class Component
    {
        public string PartNo = "";
        public string Manufacturer = "";
        public string Category = "";
        public LocText Description = new LocText();
        public string Specs = "";
        public string Symbol = "";

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["partNo"] = PartNo;
            o["manufacturer"] = Manufacturer;
            o["category"] = Category;
            o["description"] = Description.ToJson();
            o.SetIf("specs", Specs);
            o.SetIf("symbol", Symbol);
            return o;
        }

        public static Component FromJson(JsonObject o)
        {
            return new Component
            {
                PartNo = o.Str("partNo"),
                Manufacturer = o.Str("manufacturer"),
                Category = o.Str("category"),
                Description = LocText.FromJson(o["description"]),
                Specs = o.Str("specs"),
                Symbol = o.Str("symbol")
            };
        }
    }

    public class Library
    {
        public string Folder = "";
        public readonly Dictionary<string, SymbolDef> Symbols = new Dictionary<string, SymbolDef>(StringComparer.OrdinalIgnoreCase);
        public readonly List<Component> Components = new List<Component>();
        public readonly Dictionary<string, LocText> Translations = new Dictionary<string, LocText>(StringComparer.Ordinal);
        public readonly List<string> Warnings = new List<string>();

        public string SymbolsFolder { get { return Path.Combine(Folder, "symbols"); } }
        /// <summary>Components that were replaced: kept for the drawings that have them.</summary>
        public string OldSymbolsFolder { get { return Path.Combine(Folder, "symbols_old"); } }
        /// <summary>converted.json: for a component of a converted drawing (Caddy++) the library's own one, so that not every drawing brings its own.</summary>
        private readonly Dictionary<string, JsonObject> converted = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        public string ConvertedFile { get { return Path.Combine(Folder, "converted.json"); } }

        private void LoadConverted()
        {
            string file = File.Exists(ConvertedFile) ? ConvertedFile : Path.Combine(App.ExeDataDir, "Library", "converted.json");
            if (!File.Exists(file)) return;
            JsonObject o = Json.ParseObject(File.ReadAllText(file, Encoding.UTF8)).Obj("converted");
            if (o != null) foreach (string k in o.Keys) if (o.Obj(k) != null) converted[k] = o.Obj(k);
        }

        /// <summary>The pins of a component have other numbers now.</summary>
        public void RemapConverted(string id, IList<int> map)
        {
            bool any = false;
            foreach (string k in converted.Keys.ToList())
            {
                Replacement r = Replacement.FromJson(converted[k]);
                if (r == null || !string.Equals(r.Symbol, id, StringComparison.OrdinalIgnoreCase)) continue;
                r.Pins = r.Pins.Select(i => i >= 0 && i < map.Count ? map[i] : -1).ToList();
                converted[k] = r.ToJson();
                any = true;
            }
            if (!any) return;
            JsonObject all = new JsonObject();
            foreach (string k in converted.Keys.OrderBy(x => x, StringComparer.Ordinal)) all[k] = converted[k];
            JsonObject o = new JsonObject();
            o["converted"] = all;
            App.WriteText(ConvertedFile, Json.Write(o));
        }

        /// <summary>The components one can place (without the retired ones).</summary>
        public IEnumerable<SymbolDef> Listed { get { return Symbols.Values.Where(d => !d.Retired); } }
        public string MacrosFolder { get { return Path.Combine(Folder, "macros"); } }
        /// <summary>Circuit macros: groups of parts saved from a drawing (library\macros\*.json).</summary>
        public readonly Dictionary<string, MacroDef> Macros = new Dictionary<string, MacroDef>(StringComparer.OrdinalIgnoreCase);
        public string ComponentsFile { get { return Path.Combine(Folder, "components.json"); } }
        public string TranslationsFile { get { return Path.Combine(Folder, "translations.json"); } }

        public SymbolDef FindSymbol(string id)
        {
            SymbolDef d;
            return id != null && Symbols.TryGetValue(id, out d) ? d : null;
        }

        public Component FindComponent(string partNo)
        {
            return Components.FirstOrDefault(c => string.Equals(c.PartNo, partNo, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Symbol folders of the opened projects (project folder\symbols). Their symbols are added to the
        /// library; a library symbol with the same id comes first.</summary>
        private static readonly List<string> projectSymbolFolders = new List<string>();

        /// <summary>Adds the symbols that only this project uses; they stay available when the library is reloaded.</summary>
        public void AddProjectSymbols(string folder, List<string> warnings)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            lock (projectSymbolFolders)
                if (!projectSymbolFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) projectSymbolFolders.Add(folder);
            LoadSymbolFolder(folder, false, warnings ?? Warnings);
        }

        private void LoadSymbolFolder(string folder, bool library, List<string> warnings, bool retired = false)
        {
            foreach (string file in Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).OrderBy(f => f))
            {
                try
                {
                    SymbolDef d = SymbolDef.FromJson(Json.ParseObject(File.ReadAllText(file, Encoding.UTF8)));
                    if (d.Id == "") d.Id = Path.GetFileNameWithoutExtension(file);
                    if (!library && Symbols.ContainsKey(d.Id)) continue;       // (a replaced one stays replaced, also where an older program copied its file back)
                    d.Retired = retired || d.Id.IndexOf('@') > 0;
                    d.FilePath = file;
                    d.ProjectFolder = library ? "" : folder;
                    JsonObject own;
                    if (!library && d.ReplacedBy == null && converted.TryGetValue(d.Id, out own))
                    {
                        d.ReplacedBy = Replacement.FromJson(own);
                        d.Retired = d.Converted = true;
                        foreach (PointF q in d.ReplacedBy.AddPins) d.Pins.Add(new PinDef { X = q.X, Y = q.Y });
                    }
                    Symbols[d.Id] = d;
                }
                catch (Exception ex)
                {
                    warnings.Add(Path.GetFileName(file) + ": " + ex.Message);
                }
            }
        }

        public static Library Load(string folder)
        {
            Library lib = new Library { Folder = folder };
            try { lib.LoadConverted(); }
            catch (Exception ex) { lib.Warnings.Add("converted.json: " + ex.Message); }
            if (Directory.Exists(lib.SymbolsFolder)) lib.LoadSymbolFolder(lib.SymbolsFolder, true, lib.Warnings);
            if (Directory.Exists(lib.OldSymbolsFolder))
                lib.LoadSymbolFolder(lib.OldSymbolsFolder, true, lib.Warnings, true);
            List<string> extra;
            lock (projectSymbolFolders) extra = projectSymbolFolders.ToList();
            foreach (string f in extra)
                if (Directory.Exists(f)) lib.LoadSymbolFolder(f, false, lib.Warnings);
            if (Directory.Exists(lib.MacrosFolder))
                foreach (string file in Directory.GetFiles(lib.MacrosFolder, "*.json", SearchOption.AllDirectories).OrderBy(f => f))
                {
                    try
                    {
                        MacroDef m = MacroDef.FromJson(Json.ParseObject(File.ReadAllText(file, Encoding.UTF8)));
                        if (m.Id == "") m.Id = Path.GetFileNameWithoutExtension(file);
                        m.FilePath = file;
                        lib.Macros[m.Id] = m;
                    }
                    catch (Exception ex) { lib.Warnings.Add(Path.GetFileName(file) + ": " + ex.Message); }
                }
            try
            {
                if (File.Exists(lib.ComponentsFile))
                {
                    List<object> arr = Json.ParseObject(File.ReadAllText(lib.ComponentsFile, Encoding.UTF8)).Arr("components");
                    if (arr != null)
                        foreach (object x in arr)
                        {
                            JsonObject co = x as JsonObject;
                            if (co != null) lib.Components.Add(Component.FromJson(co));
                        }
                }
            }
            catch (Exception ex) { lib.Warnings.Add("components.json: " + ex.Message); }
            try
            {
                if (File.Exists(lib.TranslationsFile))
                {
                    JsonObject o = Json.ParseObject(File.ReadAllText(lib.TranslationsFile, Encoding.UTF8));
                    foreach (string k in o.Keys) lib.Translations[k] = LocText.FromJson(o[k]);
                }
            }
            catch (Exception ex) { lib.Warnings.Add("translations.json: " + ex.Message); }
            return lib;
        }

        public void SaveComponents()
        {
            Directory.CreateDirectory(Folder);
            JsonObject o = new JsonObject();
            List<object> arr = new List<object>();
            foreach (Component c in Components) arr.Add(c.ToJson());
            o["components"] = arr;
            App.WriteText(ComponentsFile, Json.Write(o));
        }

        public void SaveTranslations()
        {
            Directory.CreateDirectory(Folder);
            JsonObject o = new JsonObject();
            foreach (string k in Translations.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) o[k] = Translations[k].ToJson();
            App.WriteText(TranslationsFile, Json.Write(o));
        }
    }

    // =====================================================================
    //  Project and pages
    // =====================================================================
    public class Page
    {
        public string Id = "";
        public string FileId = "";            // id the page file currently has on disk ("" = not saved yet)
        public LocText Title = new LocText();
        public string Type = "electrical";    // electrical | pneumatic | other
        public string Opt = "";               // option expression: the whole page exists only when it is true
        public string Generated = "";         // "" = drawn page; otherwise the kind of list the program generated (parts, terminals ...)
        public List<Entity> Entities = new List<Entity>();
        public bool Modified;

        /// <summary>Every text of the page: the texts drawn on it and those filled in for its symbols (their Id is the symbol's).</summary>
        public IEnumerable<TextEntity> AllTexts()
        {
            foreach (Entity e in Entities)
            {
                foreach (TextEntity t in e.OwnTexts) { t.Id = e.Id; yield return t; }
            }
        }

        public string LoadError;              // set when the file could not be parsed (the file is then left untouched)

        public readonly Stack<string> Undo = new Stack<string>();
        public readonly Stack<string> Redo = new Stack<string>();
        public const int MaxUndo = 200;

        /// <summary>Remembers a state for Undo. Only the last MaxUndo steps are kept, so a long session does not fill the memory.</summary>
        public void PushUndo(string state)
        {
            Undo.Push(state);
            if (Undo.Count <= MaxUndo + 50) return;
            string[] keep = Undo.Take(MaxUndo).Reverse().ToArray();        // newest first -> oldest first
            Undo.Clear();
            foreach (string s in keep) Undo.Push(s);
        }
        public string Snapshot;

        /// <summary>Call before a change made outside the drawing area (corrections, tools): remembers the state for Ctrl+Z.</summary>
        public void BeginChange()
        {
            if (LoadError == null && Snapshot == null) Snapshot = Json.WriteCompact(ToJson());
        }

        /// <summary>Call after such a change: records one undo step when something changed. Returns true when it did.</summary>
        public bool EndChange()
        {
            if (LoadError != null) return false;
            string now = Json.WriteCompact(ToJson());
            if (Snapshot == null) { Snapshot = now; return false; }
            if (now == Snapshot) return false;
            PushUndo(Snapshot);
            Redo.Clear();
            Snapshot = now;
            Modified = true;
            return true;
        }

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["id"] = Id;
            o["title"] = Title.ToJson();
            o["type"] = Type;
            if (Generated != "") o["generated"] = Generated;
            o.SetIf("opt", Opt);
            List<object> arr = new List<object>();
            foreach (Entity e in Entities) arr.Add(e.ToJson());
            o["entities"] = arr;
            return o;
        }

        public void LoadJson(JsonObject o, bool keepId)
        {
            if (!keepId && o.Str("id") != "") Id = o.Str("id");
            Title = LocText.FromJson(o["title"]);
            Type = o.Str("type", "electrical");
            Generated = o.Str("generated", "");
            Opt = o.Str("opt").Trim();
            Entities.Clear();
            List<object> arr = o.Arr("entities");
            if (arr != null)
                foreach (object x in arr)
                {
                    JsonObject eo = x as JsonObject;
                    if (eo != null) Entities.Add(Entity.FromJson(eo));
                }
            HashSet<string> seen = new HashSet<string>();
            foreach (Entity e in Entities)
            {
                if (e.Id == "" || !seen.Add(e.Id))
                {
                    e.Id = NewId(seen);
                    seen.Add(e.Id);
                }
            }
            if (App.Lib != null) SymbolUpdate.KeepEarlier(this);
        }

        private static string NewId(HashSet<string> used)
        {
            // one more than the highest number, so ids of deleted parts are not given out again (keeps version comparison exact)
            int n = 0;
            foreach (string id in used)
            {
                int v;
                if (id.StartsWith("e") && int.TryParse(id.Substring(1), out v)) n = Math.Max(n, v);
            }
            n++;
            while (used.Contains("e" + n)) n++;
            return "e" + n;
        }

        public string NewId()
        {
            return NewId(new HashSet<string>(Entities.Select(e => e.Id)));
        }

        public string DisplayName { get { return Id + "  " + Title.Get(App.Lang); } }
    }

    /// <summary>A cable: its wires carry the cable tag and their core (Wire.Cable / Wire.Core).</summary>
    public class CableDef
    {
        public string Tag = "";
        public string PartNo = "";            // part number in the component database (optional)
        public string Type = "";              // e.g. ÖLFLEX CLASSIC 110 7G1,5
        public int Cores;                     // 0 = not known
        public string Length = "";            // free text, e.g. 5 m

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["tag"] = Tag;
            o.SetIf("partNo", PartNo);
            o.SetIf("type", Type);
            if (Cores > 0) o["cores"] = (double)Cores;
            o.SetIf("length", Length);
            return o;
        }

        public static CableDef FromJson(JsonObject o)
        {
            return new CableDef { Tag = o.Str("tag").Trim(), PartNo = o.Str("partNo"), Type = o.Str("type"), Cores = (int)Math.Round(o.Num("cores")), Length = o.Str("length") };
        }
    }

    public class Project
    {
        public const int FormatVersion = 1;

        [Browsable(false)] public string Folder { get; set; }
        [Category("Project")] public string Name { get; set; }
        [Category("Project")] public string Customer { get; set; }
        [Category("Project"), DisplayName("Project No")] public string ProjectNo { get; set; }
        [Category("Project"), DisplayName("Drawn By")] public string DrawnBy { get; set; }
        [Category("Project"), DisplayName("Checked By")] public string CheckedBy { get; set; }
        [Category("Project"), DisplayName("Machine Code"), Description("The machine in the title block, e.g. ZC 2020-FA 2020-FA 3020. Empty = the project name.")] public string Machine { get; set; }
        [Category("Project"), DisplayName("Drawing No"), Description("Empty = the project number.")] public string DrawingNo { get; set; }
        [Category("Project")] public string Date { get; set; }
        [Category("Project")] public string Revision { get; set; }
        [Category("Project")] public string Description { get; set; }
        [Category("Project"), DisplayName("Title Block Text"), Description("The same description in the title block of every page, e.g. Elektrik Devre Baglanti Semasi; the pages' own names then only stand in the page list. Empty = each page's name.")]
        public string SheetTitleText { get { return SheetTitle.Get(App.Lang); } set { SheetTitle.Set(App.Lang, value ?? ""); } }
        [Browsable(false)] public LocText SheetTitle { get; set; }

        [Category("Project"), DisplayName("Languages"), Description("Comma separated language codes, e.g. en,tr")]
        public string LanguagesText
        {
            get { return string.Join(",", Languages); }
            set
            {
                List<string> l = (value ?? "").Split(',').Select(s => s.Trim().ToLowerInvariant()).Where(s => s != "").Distinct().ToList();
                if (l.Count > 0) Languages = l;
            }
        }

        [Category("Sheet"), DisplayName("Sheet Width (mm)")] public float SheetWidth { get; set; }
        [Category("Sheet"), DisplayName("Sheet Height (mm)")] public float SheetHeight { get; set; }

        [Browsable(false)] public List<string> Languages { get; set; }
        [Browsable(false)] public List<Page> Pages { get; private set; }
        [Browsable(false)] public bool Modified { get; set; }
        [Browsable(false)] public List<string> Warnings { get; private set; }
        [Browsable(false)] public List<OptionDef> Options { get; private set; }
        /// <summary>Cables of the project (tag, type, number of cores); wires name their cable and core.</summary>
        [Browsable(false)] public List<CableDef> Cables { get; private set; }

        /// <summary>Problems that wait for the next revision (the drawing must stay as the machine in production is): the
        /// problem's key and the revision it was put aside in. When the project gets another revision they are shown again.</summary>
        [Browsable(false)] public Dictionary<string, string> Aside { get; private set; }

        /// <summary>What the PLC and the HMI had when the drawing was last compared with them (io_state.json); null until it is needed.</summary>
        [Browsable(false)] public IoState IoState { get; set; }

        // View state (not saved): which options are shown, which one is being edited.
        [Browsable(false)] public HashSet<string> ActiveOptions { get; private set; }
        [Browsable(false)] public string EditOption { get; set; }
        [Browsable(false)] public bool ShowAllOptions { get; set; }

        private readonly List<string> deletedFiles = new List<string>();

        public Project()
        {
            Folder = ""; Name = ""; Customer = ""; ProjectNo = ""; DrawnBy = ""; Date = ""; Revision = ""; Description = ""; CheckedBy = ""; Machine = ""; DrawingNo = "";
            SheetTitle = new LocText();
            SheetWidth = 420; SheetHeight = 297;
            Languages = new List<string> { "en", "tr" };
            Pages = new List<Page>();
            Warnings = new List<string>();
            Options = new List<OptionDef>();
            Cables = new List<CableDef>();
            Aside = new Dictionary<string, string>();
            Translations = new Dictionary<string, LocText>(StringComparer.Ordinal);
            ActiveOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            EditOption = "";
        }

        [Browsable(false)] public string ProjectFile { get { return Path.Combine(Folder, "project.json"); } }
        [Browsable(false)] public string PagesFolder { get { return Path.Combine(Folder, "pages"); } }
        /// <summary>Symbols that only this project uses (same format as the library symbols).</summary>
        [Browsable(false)] public string SymbolsFolder { get { return Path.Combine(Folder, "symbols"); } }
        [Browsable(false)] public bool AnyModified { get { return Modified || TranslationsModified || Pages.Any(p => p.Modified); } }

        /// <summary>Texts used only by this project (translations.json in the project folder). They come before the shared library texts.</summary>
        [Browsable(false)] public Dictionary<string, LocText> Translations { get; private set; }
        [Browsable(false)] public bool TranslationsModified { get; set; }
        [Browsable(false)] public string TranslationsFile { get { return Path.Combine(Folder, "translations.json"); } }

        public void SaveTranslations()
        {
            if (Translations.Count == 0 && !File.Exists(TranslationsFile)) { TranslationsModified = false; return; }
            JsonObject o = new JsonObject();
            foreach (string k in Translations.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) o[k] = Translations[k].ToJson();
            App.WriteText(TranslationsFile, Json.Write(o));
            TranslationsModified = false;
        }

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["formatVersion"] = (double)FormatVersion;
            o["name"] = Name;
            o["customer"] = Customer;
            o["projectNo"] = ProjectNo;
            o.SetIf("machine", Machine);
            o.SetIf("drawingNo", DrawingNo);
            o["drawnBy"] = DrawnBy;
            o.SetIf("checkedBy", CheckedBy);
            o["date"] = Date;
            o["revision"] = Revision;
            o["description"] = Description;
            if (SheetTitle.Get(App.Lang) != "") o["sheetTitle"] = SheetTitle.ToJson();
            o["languages"] = Languages.Cast<object>().ToList();
            JsonObject sheet = new JsonObject();
            sheet["width"] = (double)SheetWidth;
            sheet["height"] = (double)SheetHeight;
            o["sheet"] = sheet;
            if (Options.Count > 0) o["options"] = Options.Select(x => (object)x.ToJson()).ToList();
            if (Cables.Count > 0) o["cables"] = Cables.Select(x => (object)x.ToJson()).ToList();
            o["pages"] = Pages.Select(p => (object)p.Id).ToList();
            if (Aside.Count > 0)
            {
                JsonObject a = new JsonObject();
                foreach (string k in Aside.Keys.OrderBy(x => x, StringComparer.Ordinal)) a[k] = Aside[k];
                o["nextRevision"] = a;
            }
            return o;
        }

        public static Project Create(string folder, string name)
        {
            Project p = new Project { Folder = folder, Name = name, Date = DateTime.Now.ToString("yyyy-MM-dd"), Revision = "0" };
            Page page = new Page { Id = "001", Title = new LocText("Page 1"), Modified = true };
            p.Pages.Add(page);
            p.Modified = true;
            p.Save();
            return p;
        }

        public static Project Load(string folder)
        {
            Project p = new Project { Folder = folder };
            JsonObject o = Json.ParseObject(File.ReadAllText(p.ProjectFile, Encoding.UTF8));
            try
            {
                if (File.Exists(p.TranslationsFile))
                {
                    JsonObject t = Json.ParseObject(File.ReadAllText(p.TranslationsFile, Encoding.UTF8));
                    foreach (string k in t.Keys) p.Translations[k] = LocText.FromJson(t[k]);
                }
            }
            catch (Exception ex) { p.Warnings.Add("translations.json: " + ex.Message); }
            App.Lib.AddProjectSymbols(p.SymbolsFolder, p.Warnings);
            p.Name = o.Str("name");
            p.Customer = o.Str("customer");
            p.ProjectNo = o.Str("projectNo");
            p.DrawnBy = o.Str("drawnBy");
            p.CheckedBy = o.Str("checkedBy");
            p.Machine = o.Str("machine");
            p.DrawingNo = o.Str("drawingNo");
            p.Date = o.Str("date");
            p.Revision = o.Str("revision");
            p.Description = o.Str("description");
            if (o.Has("sheetTitle")) p.SheetTitle = LocText.FromJson(o["sheetTitle"]);
            List<object> langs = o.Arr("languages");
            if (langs != null && langs.Count > 0) p.Languages = langs.OfType<string>().ToList();
            if (p.Languages.Count == 0) p.Languages.Add("en");
            JsonObject sheet = o.Obj("sheet");
            if (sheet != null)
            {
                p.SheetWidth = sheet.F("width", 420);
                p.SheetHeight = sheet.F("height", 297);
            }

            List<object> cables = o.Arr("cables");
            if (cables != null)
                foreach (JsonObject co in cables.OfType<JsonObject>())
                {
                    CableDef c = CableDef.FromJson(co);
                    if (c.Tag != "") p.Cables.Add(c);
                }

            List<object> opts = o.Arr("options");
            if (opts != null)
                foreach (JsonObject oo in opts.OfType<JsonObject>())
                {
                    OptionDef od = OptionDef.FromJson(oo);
                    if (od.Id == "") continue;
                    p.Options.Add(od);
                    if (od.Default) p.ActiveOptions.Add(od.Id);
                }

            JsonObject aside = o.Obj("nextRevision");
            if (aside != null) foreach (string k in aside.Keys) p.Aside[k] = aside.Str(k);

            // Page order comes from project.json; page files that are not listed (e.g. added by AI) are appended.
            List<string> ids = new List<string>();
            List<object> listed = o.Arr("pages");
            if (listed != null) foreach (string s in listed.OfType<string>()) if (!ids.Contains(s)) ids.Add(s);
            bool extra = false;
            if (Directory.Exists(p.PagesFolder))
                foreach (string file in Directory.GetFiles(p.PagesFolder, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    string id = Path.GetFileNameWithoutExtension(file);
                    if (!ids.Any(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase))) { ids.Add(id); extra = true; }
                }

            foreach (string id in ids)
            {
                string file = Path.Combine(p.PagesFolder, id + ".json");
                if (!File.Exists(file))
                {
                    p.Warnings.Add("Page file missing: pages/" + id + ".json");
                    p.Modified = true;
                    continue;
                }
                Page page = new Page { Id = id, FileId = id };
                try
                {
                    page.LoadJson(Json.ParseObject(File.ReadAllText(file, Encoding.UTF8)), true);
                }
                catch (Exception ex)
                {
                    page.LoadError = ex.Message;
                    p.Warnings.Add("pages/" + id + ".json: " + ex.Message);
                }
                p.Pages.Add(page);
            }
            if (extra) p.Modified = true;
            return p;
        }

        public void Save()
        {
            Directory.CreateDirectory(PagesFolder);
            foreach (Page page in Pages)
            {
                if (page.LoadError != null) continue;                 // never overwrite a file we could not read
                bool renamed = page.FileId != page.Id;
                if (!page.Modified && !renamed) continue;
                App.WriteText(Path.Combine(PagesFolder, page.Id + ".json"), Json.Write(page.ToJson()));
                CopyForeignSymbols(page);
                if (renamed && page.FileId != "") deletedFiles.Add(page.FileId);
                page.FileId = page.Id;
                page.Modified = false;
            }
            foreach (string id in deletedFiles)
            {
                if (Pages.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))) continue;
                string file = Path.Combine(PagesFolder, id + ".json");
                if (File.Exists(file)) File.Delete(file);
            }
            deletedFiles.Clear();
            App.WriteText(ProjectFile, Json.Write(ToJson()));
            if (TranslationsModified) SaveTranslations();
            if (IoState != null && IoState.Modified) IoState.Save(this);
            Modified = false;
            ProjectLink.Ensure(this);
        }

        /// <summary>
        /// Saves the project as it is on the screen into a new folder, under a new name. After it this project is the new one and the
        /// folder it came from is as it was saved last; with onlyCopy this project stays what it is, with its unsaved changes.
        /// Versions (_history) and backups stay with the old folder.
        /// </summary>
        public void SaveAs(string folder, string name, bool onlyCopy)
        {
            string oldFolder = Folder, oldName = Name;
            bool made = !Directory.Exists(folder), modified = Modified, translations = TranslationsModified, io = IoState != null && IoState.Modified, done = false;
            List<string> deleted = deletedFiles.ToList();
            var pages = Pages.Select(p => new { Page = p, p.FileId, p.Modified }).ToList();
            try
            {
                Directory.CreateDirectory(folder);
                foreach (string f in Directory.GetFiles(oldFolder))
                    if (!ProjectLink.Is(f) && !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) File.Copy(f, Path.Combine(folder, Path.GetFileName(f)), true);
                foreach (string d in Directory.GetDirectories(oldFolder))
                    if (!Path.GetFileName(d).StartsWith("_", StringComparison.Ordinal) && !Path.GetFileName(d).StartsWith(".", StringComparison.Ordinal)) App.CopyDir(d, Path.Combine(folder, Path.GetFileName(d)));
                foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);     // a read-only original
                Folder = folder;
                Name = name;
                Save();
                done = true;
            }
            finally
            {
                if (!done || onlyCopy)
                {
                    Folder = oldFolder;
                    Name = oldName;
                    Modified = modified;
                    TranslationsModified = translations;
                    if (IoState != null) IoState.Modified = io;
                    deletedFiles.Clear();
                    deletedFiles.AddRange(deleted);
                    foreach (var p in pages) { p.Page.FileId = p.FileId; p.Page.Modified = p.Modified; }
                }
                if (!done && made) try { Directory.Delete(folder, true); } catch (Exception) { }
            }
        }

        /// <summary>A page that uses a symbol of another project (pasted from a converted project, for example) gets a
        /// copy of that symbol in this project's symbols folder, so the project still opens on its own.</summary>
        private void CopyForeignSymbols(Page page)
        {
            string own = Path.GetFullPath(SymbolsFolder).TrimEnd('\\', '/');
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>())
            {
                SymbolDef d = s.Def;
                if (d == null || d.ProjectFolder == "" || d.FilePath == "" || !File.Exists(d.FilePath)) continue;
                if (string.Equals(Path.GetFullPath(d.ProjectFolder).TrimEnd('\\', '/'), own, StringComparison.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(SymbolsFolder, Path.GetFileName(d.FilePath));
                if (File.Exists(target)) continue;
                try
                {
                    Directory.CreateDirectory(SymbolsFolder);
                    File.Copy(d.FilePath, target);
                    App.Lib.AddProjectSymbols(SymbolsFolder, Warnings);
                }
                catch (Exception ex) { Warnings.Add(Path.GetFileName(target) + ": " + ex.Message); }
            }
        }

        public void RemovePage(Page page)
        {
            Pages.Remove(page);
            if (page.FileId != "") deletedFiles.Add(page.FileId);
            Modified = true;
        }

        public string NextPageId()
        {
            int max = 0;
            foreach (Page p in Pages)
            {
                int n;
                if (int.TryParse(p.Id, out n)) max = Math.Max(max, n);
            }
            return (max + 1).ToString("000");
        }

        // ------------------------------------------------------------ options
        public OptionDef FindOption(string id)
        {
            return Options.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>When the newest of the project's files was written (another program may write them: the Automation Suite, an AI).</summary>
        public DateTime NewestFile()
        {
            DateTime t = DateTime.MinValue;
            try
            {
                foreach (string f in new[] { ProjectFile, TranslationsFile }) if (File.Exists(f) && File.GetLastWriteTimeUtc(f) > t) t = File.GetLastWriteTimeUtc(f);
                if (Directory.Exists(PagesFolder)) foreach (FileInfo f in new DirectoryInfo(PagesFolder).GetFiles("*.json")) if (f.LastWriteTimeUtc > t) t = f.LastWriteTimeUtc;
            }
            catch (Exception) { }
            return t;
        }
        [Browsable(false)] public DateTime SeenFile { get; set; }

        /// <summary>Is something with this option expression part of the combination that is shown now?</summary>
        public bool Visible(string expr)
        {
            return string.IsNullOrEmpty(expr) || ShowAllOptions || OptionExpr.Eval(expr, ActiveOptions);
        }

        public bool PageActive(Page page) { return string.IsNullOrEmpty(page.Opt) || ShowAllOptions || OptionExpr.Eval(page.Opt, ActiveOptions); }

        /// <summary>A group in which one option is the default always has exactly one active option.</summary>
        public bool GroupRequired(string group)
        {
            return group != "" && Options.Any(o => o.Group == group && o.Default);
        }

        /// <summary>Can all these terms be true in one allowed option combination?</summary>
        /// <summary>Whether two parts with these option conditions can exist together; each pair is worked out once (for a check over all
        /// the parts of a project: it asks the same few pairs a million times).</summary>
        public Func<string, string, bool> Together()
        {
            Dictionary<string, bool> known = new Dictionary<string, bool>();
            bool none = Consistent(new List<OptTerm>());
            return delegate(string a, string b)
            {
                if (string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b)) return none;
                string key = a + "\n" + b;
                bool ok;
                if (!known.TryGetValue(key, out ok)) known[key] = ok = Consistent(OptionExpr.Parse(OptionExpr.And(a, b)));
                return ok;
            };
        }

        public bool Consistent(List<OptTerm> terms)
        {
            HashSet<string> pos = new HashSet<string>(StringComparer.OrdinalIgnoreCase), neg = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (OptTerm t in terms) (t.Neg ? neg : pos).Add(t.Id);
            if (pos.Overlaps(neg)) return false;
            HashSet<string> groups = new HashSet<string>();
            foreach (string id in pos)
            {
                OptionDef o = FindOption(id);
                if (o != null && o.Group != "" && !groups.Add(o.Group)) return false;       // two options of one group
            }
            foreach (string g in Options.Select(o => o.Group).Where(g => g != "").Distinct())
                if (GroupRequired(g) && Options.Where(o => o.Group == g).All(o => neg.Contains(o.Id))) return false;
            return true;
        }

        public void SetOptionActive(string id, bool active)
        {
            OptionDef opt = FindOption(id);
            if (opt == null) return;
            if (active)
            {
                if (opt.Group != "")
                    foreach (OptionDef other in Options.Where(o => o.Group == opt.Group)) ActiveOptions.Remove(other.Id);
                ActiveOptions.Add(opt.Id);
            }
            else if (!GroupRequired(opt.Group)) ActiveOptions.Remove(opt.Id);
        }

        /// <summary>All allowed option combinations, or null when there are more than max.</summary>
        public List<HashSet<string>> Combinations(int max)
        {
            List<List<string>> choices = new List<List<string>>();      // each entry: alternatives ("" = none)
            foreach (OptionDef o in Options.Where(o => o.Group == "")) choices.Add(new List<string> { "", o.Id });
            foreach (string g in Options.Select(o => o.Group).Where(g => g != "").Distinct())
            {
                List<string> alt = Options.Where(o => o.Group == g).Select(o => o.Id).ToList();
                if (!GroupRequired(g)) alt.Insert(0, "");
                choices.Add(alt);
            }
            long total = 1;
            foreach (List<string> c in choices) { total *= c.Count; if (total > max) return null; }
            List<HashSet<string>> result = new List<HashSet<string>> { new HashSet<string>(StringComparer.OrdinalIgnoreCase) };
            foreach (List<string> c in choices)
            {
                List<HashSet<string>> next = new List<HashSet<string>>();
                foreach (HashSet<string> set in result)
                    foreach (string id in c)
                    {
                        HashSet<string> copy = new HashSet<string>(set, StringComparer.OrdinalIgnoreCase);
                        if (id != "") copy.Add(id);
                        next.Add(copy);
                    }
                result = next;
            }
            return result;
        }

        public void RenameOption(string oldId, string newId)
        {
            foreach (Page pg in Pages)
            {
                bool changed = false;
                if (OptionExpr.Parse(pg.Opt).Any(t => string.Equals(t.Id, oldId, StringComparison.OrdinalIgnoreCase)))
                {
                    pg.Opt = newId == "" ? OptionExpr.With(pg.Opt, oldId, null) : OptionExpr.Rename(pg.Opt, oldId, newId);
                    changed = true;
                }
                foreach (Entity e in pg.Entities)
                    if (OptionExpr.Parse(e.Opt).Any(t => string.Equals(t.Id, oldId, StringComparison.OrdinalIgnoreCase)))
                    {
                        e.Opt = newId == "" ? OptionExpr.With(e.Opt, oldId, null) : OptionExpr.Rename(e.Opt, oldId, newId);
                        changed = true;
                    }
                if (changed) Touch(pg);
            }
            if (ActiveOptions.Remove(oldId) && newId != "") ActiveOptions.Add(newId);
            if (string.Equals(EditOption, oldId, StringComparison.OrdinalIgnoreCase)) EditOption = newId;
            Modified = true;
        }

        /// <summary>Remembers the state of every page, so changes made by a tool can be undone page by page (Ctrl+Z).</summary>
        public void BeginChanges() { foreach (Page pg in Pages) pg.BeginChange(); }

        /// <summary>Records an undo step on every page the tool changed. Returns the changed pages.</summary>
        public List<Page> EndChanges() { return Pages.Where(pg => pg.EndChange()).ToList(); }

        /// <summary>
        /// Orders the pages by their numbers (001, 002, 002A, 002B, 003 ...) without changing any number.
        /// Pages without a number keep their place relative to each other at the end.
        /// </summary>
        public void SortPagesByNumber()
        {
            List<Page> sorted = Pages.Select((pg, i) => new { pg, i }).OrderBy(x =>
            {
                string n, sfx;
                SplitId(x.pg.Id, out n, out sfx);
                return n == "" ? long.MaxValue : long.Parse(n);
            }).ThenBy(x =>
            {
                string n, sfx;
                SplitId(x.pg.Id, out n, out sfx);
                return sfx;
            }, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.i).Select(x => x.pg).ToList();
            if (sorted.SequenceEqual(Pages)) return;
            Pages.Clear();
            Pages.AddRange(sorted);
            Modified = true;
        }

        /// <summary>Marks a page as changed outside the canvas (its undo history no longer fits).</summary>
        public static void Touch(Page pg)
        {
            pg.Modified = true;
            pg.Snapshot = null;
            pg.Undo.Clear();
            pg.Redo.Clear();
        }

        /// <summary>Writes the combination that is shown now as a plain project without options.</summary>
        public void ExportCombination(string folder)
        {
            Directory.CreateDirectory(Path.Combine(folder, "pages"));
            UTF8Encoding utf8 = new UTF8Encoding(false);
            List<object> ids = new List<object>();
            foreach (Page pg in Pages)
            {
                if (pg.LoadError != null || !OptionExpr.Eval(pg.Opt, ActiveOptions)) continue;
                JsonObject o = pg.ToJson();
                o.Remove("opt");
                List<object> kept = new List<object>();
                foreach (Entity e in pg.Entities)
                {
                    if (!OptionExpr.Eval(e.Opt, ActiveOptions)) continue;
                    JsonObject eo = e.ToJson();
                    eo.Remove("opt");
                    kept.Add(eo);
                }
                o["entities"] = kept;
                File.WriteAllText(Path.Combine(folder, "pages", pg.Id + ".json"), Json.Write(o), utf8);
                ids.Add(pg.Id);
            }
            JsonObject p = ToJson();
            p.Remove("options");
            p["pages"] = ids;
            string combo = string.Join(" + ", ActiveOptions.OrderBy(x => x));
            if (combo != "") p["description"] = (Description + " [" + combo + "]").Trim();
            File.WriteAllText(Path.Combine(folder, "project.json"), Json.Write(p), utf8);
        }

        // ------------------------------------------------------------ page numbers
        /// <summary>Gives pages new numbers and updates page references in texts and symbol descriptions.</summary>
        public void ChangePageIds(Dictionary<Page, string> newIds)
        {
            Dictionary<string, string> map = new Dictionary<string, string>();
            foreach (KeyValuePair<Page, string> kv in newIds)
                if (kv.Key.Id != kv.Value) map[kv.Key.Id] = kv.Value;
            if (map.Count == 0) return;
            foreach (KeyValuePair<Page, string> kv in newIds)
                if (kv.Key.Id != kv.Value) { kv.Key.Id = kv.Value; Touch(kv.Key); }

            System.Text.RegularExpressions.Regex rx = new System.Text.RegularExpressions.Regex(
                @"(?<![\w])(" + string.Join("|", map.Keys.OrderByDescending(k => k.Length).Select(System.Text.RegularExpressions.Regex.Escape)) + @")(?![\w])");
            System.Text.RegularExpressions.MatchEvaluator swap = m => map[m.Value];
            foreach (Page pg in Pages)
            {
                bool changed = false;
                foreach (Entity e in pg.Entities)
                {
                    SymbolEntity s = e as SymbolEntity;
                    if (s != null && s.Description != "")
                    {
                        string d = rx.Replace(s.Description, swap);
                        if (d != s.Description) { s.Description = d; changed = true; }
                    }
                    foreach (TextEntity t in e.OwnTexts)
                    {
                        if (string.IsNullOrEmpty(t.Text)) continue;
                        string d = rx.Replace(t.Text, swap);
                        if (d != t.Text) { t.Text = d; changed = true; }
                    }
                }
                if (changed) Touch(pg);
            }
            Modified = true;
        }

        /// <summary>Moves a page one place up or down; the two pages exchange their numbers so the numbering stays in order.</summary>
        public bool MovePage(Page page, int delta)
        {
            int index = Pages.IndexOf(page), target = index + delta;
            if (index < 0 || target < 0 || target >= Pages.Count) return false;
            Page other = Pages[target];
            Pages[index] = other;
            Pages[target] = page;
            ChangePageIds(new Dictionary<Page, string> { { page, other.Id }, { other, page.Id } });
            Modified = true;
            return true;
        }

        /// <summary>
        /// Numbers the pages 001, 002, ... in their current order. A letter suffix is kept, and pages that shared a
        /// number before (option variants such as 005A / 005B) still share one afterwards.
        /// </summary>
        public void RenumberPages()
        {
            Dictionary<Page, string> ids = new Dictionary<Page, string>();
            int n = 0;
            string lastBase = null;
            foreach (Page pg in Pages)
            {
                int cut = 0;
                while (cut < pg.Id.Length && char.IsDigit(pg.Id[cut])) cut++;
                string numeric = pg.Id.Substring(0, cut), suffix = pg.Id.Substring(cut);
                if (cut == 0) { n++; ids[pg] = n.ToString("000"); lastBase = null; continue; }      // not a number: gets one
                if (suffix == "" || numeric != lastBase) n++;
                lastBase = suffix == "" ? null : numeric;
                ids[pg] = n.ToString("000") + suffix;
            }
            ChangePageIds(ids);
        }

        private static void SplitId(string id, out string numeric, out string suffix)
        {
            int cut = 0;
            while (cut < id.Length && char.IsDigit(id[cut])) cut++;
            numeric = id.Substring(0, cut);
            suffix = id.Substring(cut);
        }

        /// <summary>
        /// Inserts a copy of a page right after it. variant = true: the copy is an option variant of the same page and gets
        /// the same number with the next letter (005 -> 005B). variant = false: it is a new page and gets the next number;
        /// following pages move up by one only as far as needed (page references in texts follow).
        /// </summary>
        public void InsertPageAfter(Page src, Page copy, bool variant)
        {
            int index = Pages.IndexOf(src);
            string numeric, suffix;
            SplitId(src.Id, out numeric, out suffix);
            if (variant)
            {
                string baseId = numeric != "" ? numeric : src.Id.TrimEnd("ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray());
                char letter = 'B';
                while (Pages.Any(p => string.Equals(p.Id, baseId + letter, StringComparison.OrdinalIgnoreCase)) && letter < 'Z') letter++;
                copy.Id = baseId + letter;
                // after the last existing variant of this page
                int at = index;
                while (at + 1 < Pages.Count && Pages[at + 1].Id.StartsWith(baseId, StringComparison.OrdinalIgnoreCase) &&
                       Pages[at + 1].Id.Length > baseId.Length && char.IsLetter(Pages[at + 1].Id[baseId.Length])) at++;
                Pages.Insert(at + 1, copy);
                Modified = true;
                return;
            }
            if (numeric == "")
            {
                copy.Id = NextPageId();
                Pages.Insert(index + 1, copy);
                Modified = true;
                return;
            }
            // skip the other variants of the source page (005A, 005B ...): the new page comes after all of them
            int last = index;
            while (last + 1 < Pages.Count)
            {
                string n2, s2;
                SplitId(Pages[last + 1].Id, out n2, out s2);
                if (n2 == numeric && n2 != "") last++; else break;
            }
            int width = Math.Max(3, numeric.Length);
            long current = long.Parse(numeric) + 1;
            Dictionary<Page, string> shifts = new Dictionary<Page, string>();
            int i = last + 1;
            while (i < Pages.Count)
            {
                string n2, s2;
                SplitId(Pages[i].Id, out n2, out s2);
                if (n2 == "" || long.Parse(n2) > current) break;            // there is room: nothing more to move
                long next = current + 1;
                int j = i;
                while (j < Pages.Count)                                      // a group of variants moves together
                {
                    string n3, s3;
                    SplitId(Pages[j].Id, out n3, out s3);
                    if (n3 != n2) break;
                    shifts[Pages[j]] = next.ToString().PadLeft(width, '0') + s3;
                    j++;
                }
                current = next;
                i = j;
            }
            // move the following pages first (references are updated), then insert the copy with the free number
            Dictionary<Page, string> all = new Dictionary<Page, string>(shifts);
            ChangePageIds(all);
            copy.Id = (long.Parse(numeric) + 1).ToString().PadLeft(width, '0');
            while (Pages.Any(p => string.Equals(p.Id, copy.Id, StringComparison.OrdinalIgnoreCase))) copy.Id = NextPageId();
            Pages.Insert(last + 1, copy);
            Modified = true;
        }

        /// <summary>Next free device tag for a prefix, e.g. "-K" gives "-K4" when -K1..-K3 exist.</summary>
        public string NextTag(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return "";
            int max = 0;
            // -K1 or K1: as the project writes its tags
            if (prefix.Length > 1 && prefix[0] == '-')
            {
                List<string> tags = Pages.SelectMany(g => g.Entities.OfType<SymbolEntity>()).Where(s => !string.IsNullOrEmpty(s.Tag) && s.Def != null && s.Def.TagPrefix.StartsWith("-", StringComparison.Ordinal)).Select(s => s.Tag).ToList();
                int dashed = tags.Count(t => t[0] == '-');
                if (tags.Count - dashed > dashed) prefix = prefix.Substring(1);
            }
            foreach (Page p in Pages)
                foreach (SymbolEntity s in p.Entities.OfType<SymbolEntity>())
                {
                    if (s.Tag == null || !s.Tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    int n;
                    if (int.TryParse(s.Tag.Substring(prefix.Length), out n)) max = Math.Max(max, n);
                }
            return prefix + (max + 1);
        }
    }

    // =====================================================================
    //  Application state and settings
    // =====================================================================
    public static class App
    {
        public static Library Lib = new Library();
        public static Project Project;                          // the active project (used by property-grid drop-down lists)

        /// <summary>Text of a translation key: the project's own texts first, then the shared library texts.</summary>
        public static LocText FindTranslation(string key) { return FindTranslationIn(Project, Lib, key); }

        public static LocText FindTranslationIn(Project project, Library lib, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            LocText t;
            if (project != null && project.Translations.TryGetValue(key, out t)) return t;
            return lib != null && lib.Translations.TryGetValue(key, out t) ? t : null;
        }
        public static string Lang = "en";                       // language of the drawing texts
        public static string ProgramRoot = "";                  // the program's folder: the one with AutomationCad.sln (C:\Kaban Files\_Projects\_AutomationCad)
        public static string DataRoot = "";                     // <program folder>\_data: this PC's settings, error log, the sample project (not in GitHub)
        public static string ExeDataDir = "";                   // <exe folder>\Data (defaults shipped with the program)
        public static JsonObject Settings = new JsonObject();

        /// <summary>Where the drawings are kept: AutomationCad never moves them there; dialogs start there.</summary>
        public const string KabanDrawings = @"C:\Kaban Files\Şemalar";

        public static string SettingsFile { get { return Path.Combine(DataRoot, "settings.json"); } }

        /// <summary>The folder the Open / New Project dialogs start in: Settings > Projects Folder, else C:\Kaban Files\Şemalar,
        /// else _data\Projects.</summary>
        public static string ProjectsDir
        {
            get
            {
                string p = Settings.Str("projectsFolder");
                if (p != "" && Directory.Exists(p)) return p;
                return Directory.Exists(KabanDrawings) ? KabanDrawings : Path.Combine(DataRoot, "Projects");
            }
        }

        /// <summary>The sample project (copied from the program's Data on the first start).</summary>
        public static string SampleFolder { get { return Path.Combine(DataRoot, "Projects", "SampleProject"); } }

        /// <summary>Where the program kept its files before 15.12.2026 (moved from there on the first start).</summary>
        public static string OldDocumentsRoot { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AutomationCad"); } }
        public static string FormatDocFile { get { return Path.Combine(ExeDataDir, "Docs", "FileFormat.md"); } }

        /// <summary>The manual in the program language (English when there is no translation).</summary>
        public static string ManualFile
        {
            get
            {
                string local = Path.Combine(ExeDataDir, "Docs", "Manual." + L.Lang + ".md");
                return File.Exists(local) ? local : Path.Combine(ExeDataDir, "Docs", "Manual.md");
            }
        }

        public static string LibraryPath
        {
            get
            {
                string p = Settings.Str("libraryPath");
                return p != "" ? p : Path.Combine(ProgramRoot, "Library");
            }
        }

        public static void Init()
        {
            ExeDataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            ProgramRoot = FindRoot(AppDomain.CurrentDomain.BaseDirectory, "AutomationCad.sln");
            DataRoot = Path.Combine(ProgramRoot, "_data");
            bool first = !File.Exists(SettingsFile);
            Directory.CreateDirectory(DataRoot);
            if (first) MoveSettingsFromDocuments();
            try
            {
                if (File.Exists(SettingsFile)) Settings = Json.ParseObject(File.ReadAllText(SettingsFile, Encoding.UTF8));
            }
            catch { Settings = new JsonObject(); }

            // the library is the program folder's Library (in GitHub, the same on every PC); a new folder gets the starter library
            string defaultLib = Path.Combine(ProgramRoot, "Library");
            if (!Directory.Exists(defaultLib) && Directory.Exists(Path.Combine(ExeDataDir, "Library")))
                CopyDir(Path.Combine(ExeDataDir, "Library"), defaultLib);
            if (first) MoveSymbolsFromDocuments(defaultLib);
            SeedNewSymbols(defaultLib);
            string samples = Path.Combine(DataRoot, "Projects");
            if (!Directory.Exists(samples))
            {
                Directory.CreateDirectory(samples);
                if (Directory.Exists(Path.Combine(ExeDataDir, "Projects")))
                    CopyDir(Path.Combine(ExeDataDir, "Projects"), samples);
            }
            L.Load(Settings.Str("uiLanguage", "en"));
            ReloadLibrary();
        }

        /// <summary>The first folder from start upwards that holds the marker file (the solution), else start itself.</summary>
        public static string FindRoot(string start, string marker)
        {
            string dir = start.TrimEnd('\\', '/');
            for (int up = 0; up < 6 && !string.IsNullOrEmpty(dir); up++)
            {
                if (File.Exists(Path.Combine(dir, marker))) return dir;
                dir = Path.GetDirectoryName(dir);
            }
            return start.TrimEnd('\\', '/');
        }

        /// <summary>
        /// First start in the program folder: this PC's settings come from Documents\AutomationCad (where they were before),
        /// without a library path into Documents and with the sample project's new place. Documents\AutomationCad itself is
        /// left as it is (the drawings there stay where they are; delete the folder by hand once nothing is needed from it).
        /// </summary>
        private static void MoveSettingsFromDocuments()
        {
            try
            {
                string old = OldDocumentsRoot, file = Path.Combine(old, "settings.json");
                if (!File.Exists(file) || SameFolder(old, DataRoot)) return;
                JsonObject o = Json.ParseObject(File.ReadAllText(file, Encoding.UTF8));
                string lib = o.Str("libraryPath");
                if (lib != "" && IsUnder(lib, old)) o.Remove("libraryPath");
                string oldSample = Path.Combine(old, "Projects", "SampleProject");
                foreach (string key in new[] { "recentProjects", "openProjects", "sampleProjects" })
                {
                    List<object> l = o.Arr(key);
                    if (l == null) continue;
                    o[key] = l.OfType<string>().Select(f => SameFolder(f, oldSample) ? SampleFolder : f).Cast<object>().ToList();
                }
                if (SameFolder(o.Str("lastProject"), oldSample)) o["lastProject"] = SampleFolder;
                WriteText(SettingsFile, Json.Write(o));
            }
            catch (Exception) { /* a fresh start without the old settings is fine */ }
        }

        /// <summary>Symbols and macros of the old Documents library the program folder's library does not have (a symbol made
        /// on this PC only). Nothing is overwritten.</summary>
        private static void MoveSymbolsFromDocuments(string lib)
        {
            try
            {
                string old = Path.Combine(OldDocumentsRoot, "Library");
                if (!Directory.Exists(old) || SameFolder(old, lib)) return;
                foreach (string sub in new[] { "symbols", "macros" })
                {
                    string src = Path.Combine(old, sub), dst = Path.Combine(lib, sub);
                    if (!Directory.Exists(src)) continue;
                    Directory.CreateDirectory(dst);
                    foreach (string f in Directory.GetFiles(src, "*.json"))
                    {
                        string target = Path.Combine(dst, Path.GetFileName(f));
                        if (!File.Exists(target)) File.Copy(f, target);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        private static bool IsUnder(string path, string folder)
        {
            try
            {
                string p = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, f = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        public static void ReloadLibrary()
        {
            Lib = Library.Load(LibraryPath);
        }

        public static void SaveSettings()
        {
            try { WriteText(SettingsFile, Json.Write(Settings)); }
            catch (Exception) { /* settings are not critical */ }
        }

        public static List<string> GetList(string key)
        {
            List<object> arr = Settings.Arr(key);
            return arr == null ? new List<string>() : arr.OfType<string>().ToList();
        }

        public static void SetList(string key, IEnumerable<string> values)
        {
            Settings[key] = values.Cast<object>().ToList();
        }

        /// <summary>
        /// A program update can bring new starter symbols: copy those the user's library does not have yet.
        /// Existing files are never touched (the user may have changed them).
        /// </summary>
        private static void SeedNewSymbols(string userLib)
        {
            try
            {
                string src = Path.Combine(ExeDataDir, "Library", "symbols"), dst = Path.Combine(userLib, "symbols");
                if (!Directory.Exists(src) || !Directory.Exists(dst)) return;
                foreach (string file in Directory.GetFiles(src, "*.json"))
                {
                    string target = Path.Combine(dst, Path.GetFileName(file));
                    if (!File.Exists(target) && !File.Exists(Path.Combine(userLib, "symbols_old", Path.GetFileName(file)))) File.Copy(file, target);
                }
                SeedOld(userLib);
                // example macros: only when the user has no macros folder yet (a macro the user deleted stays deleted)
                string msrc = Path.Combine(ExeDataDir, "Library", "macros"), mdst = Path.Combine(userLib, "macros");
                if (Directory.Exists(msrc) && !Directory.Exists(mdst))
                {
                    Directory.CreateDirectory(mdst);
                    foreach (string file in Directory.GetFiles(msrc, "*.json")) File.Copy(file, Path.Combine(mdst, Path.GetFileName(file)));
                }
            }
            catch (IOException) { /* the library is usable without the new symbols */ }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>The replaced components of the starter library, for a library that does not have them (drawings may use them).</summary>
        private static void SeedOld(string userLib)
        {
            string src = Path.Combine(ExeDataDir, "Library", "symbols_old"), dst = Path.Combine(userLib, "symbols_old");
            if (!Directory.Exists(src)) return;
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src, "*.json"))
                if (!File.Exists(Path.Combine(dst, Path.GetFileName(file))) && !File.Exists(Path.Combine(userLib, "symbols", Path.GetFileName(file)))) File.Copy(file, Path.Combine(dst, Path.GetFileName(file)));
        }

        /// <summary>
        /// Writes a text file safely: the text goes to a temporary file first and then replaces the old file, so a crash,
        /// a full disk or a power cut in the middle of saving never leaves a half-written (unreadable) file.
        /// A file that is locked for a moment (virus scanner, cloud sync) is tried again a few times.
        /// </summary>
        public static void WriteText(string file, string text, bool bom = false)
        {
            string tmp = file + ".tmp";
            Exception last = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    File.WriteAllText(tmp, text, new UTF8Encoding(bom));
                    if (File.Exists(file))
                    {
                        try { File.Replace(tmp, file, null); }
                        catch (PlatformNotSupportedException) { File.Copy(tmp, file, true); File.Delete(tmp); }
                        catch (IOException)
                        {
                            // some network and cloud folders cannot replace: copy over instead
                            File.Copy(tmp, file, true);
                            File.Delete(tmp);
                        }
                    }
                    else File.Move(tmp, file);
                    return;
                }
                catch (IOException ex) { last = ex; }
                catch (UnauthorizedAccessException ex) { last = ex; }
                System.Threading.Thread.Sleep(120 * (attempt + 1));
            }
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { }
            throw last ?? new IOException(file);
        }

        public static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }
    }

    /// <summary>User-interface texts. The English text is the key; Data\Lang\&lt;code&gt;.json holds the translations.</summary>
    public static class L
    {
        private static Dictionary<string, string> map = new Dictionary<string, string>();
        public static string Lang = "en";

        public static void Load(string lang)
        {
            Lang = lang;
            map = new Dictionary<string, string>();
            if (lang == "en") return;
            try
            {
                string file = Path.Combine(App.ExeDataDir, "Lang", lang + ".json");
                if (!File.Exists(file)) return;
                JsonObject o = Json.ParseObject(File.ReadAllText(file, Encoding.UTF8));
                foreach (string k in o.Keys) map[k] = o.Str(k);
            }
            catch { /* fall back to English */ }
        }

        /// <summary>A text with values in it ({0} ...), translated.</summary>
        public static string F(string english, params object[] args) { return string.Format(T(english), args); }

        public static string T(string english)
        {
            string v;
            return map.TryGetValue(english, out v) && v != "" ? v : english;
        }
    }
}
