using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    public enum LineStyle { Solid, Dashed, Dotted, DashDot }
    public enum HAlign { Left, Center, Right }
    public enum VAlign { Bottom, Middle, Top }

    /// <summary>Text in several languages: { "en": "...", "tr": "..." }.</summary>
    public class LocText
    {
        public readonly Dictionary<string, string> Map = new Dictionary<string, string>();

        public LocText() { }
        public LocText(string en) { if (!string.IsNullOrEmpty(en)) Map["en"] = en; }

        public bool IsEmpty { get { return Map.Values.All(string.IsNullOrEmpty); } }

        public string Get(string lang)
        {
            string v;
            if (Map.TryGetValue(lang, out v) && !string.IsNullOrEmpty(v)) return v;
            if (Map.TryGetValue("en", out v) && !string.IsNullOrEmpty(v)) return v;
            foreach (string x in Map.Values) if (!string.IsNullOrEmpty(x)) return x;
            return "";
        }

        public string GetExact(string lang)
        {
            string v;
            return Map.TryGetValue(lang, out v) ? v : "";
        }

        public void Set(string lang, string value)
        {
            if (string.IsNullOrEmpty(value)) Map.Remove(lang); else Map[lang] = value;
        }

        /// <summary>Whether one of its languages says exactly this.</summary>
        public bool Has(string text) { return Map.ContainsValue(text); }

        public LocText Clone()
        {
            LocText t = new LocText();
            foreach (KeyValuePair<string, string> kv in Map) t.Map[kv.Key] = kv.Value;
            return t;
        }

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            foreach (KeyValuePair<string, string> kv in Map) o[kv.Key] = kv.Value;
            return o;
        }

        public static LocText FromJson(object v)
        {
            LocText t = new LocText();
            if (v is string) { t.Set("en", (string)v); return t; }
            JsonObject o = v as JsonObject;
            if (o != null) foreach (string k in o.Keys) t.Set(k, o.Str(k));
            return t;
        }
    }

    public static class Geo
    {
        public static float Dist(PointF a, PointF b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public static float DistToSegment(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float len2 = dx * dx + dy * dy;
            if (len2 < 1e-9f) return Dist(p, a);
            float t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
            t = Math.Max(0, Math.Min(1, t));
            return Dist(p, new PointF(a.X + t * dx, a.Y + t * dy));
        }

        public static RectangleF BoundsOf(IEnumerable<PointF> pts)
        {
            float x1 = float.MaxValue, y1 = float.MaxValue, x2 = float.MinValue, y2 = float.MinValue;
            bool any = false;
            foreach (PointF p in pts)
            {
                any = true;
                x1 = Math.Min(x1, p.X); y1 = Math.Min(y1, p.Y);
                x2 = Math.Max(x2, p.X); y2 = Math.Max(y2, p.Y);
            }
            return any ? RectangleF.FromLTRB(x1, y1, x2, y2) : RectangleF.Empty;
        }

        public static RectangleF Union(RectangleF a, RectangleF b, bool aValid)
        {
            return aValid ? RectangleF.Union(a, b) : b;
        }

        public static PointF Rotate(float x, float y, float degrees)
        {
            double t = degrees * Math.PI / 180.0;
            double c = Math.Cos(t), s = Math.Sin(t);
            return new PointF((float)(x * c - y * s), (float)(x * s + y * c));
        }

        /// <summary>90 degrees clockwise (on screen) around (cx, cy).</summary>
        public static PointF Rot90(PointF p, float cx, float cy)
        {
            return new PointF((float)Math.Round(cx - (p.Y - cy), 3), (float)Math.Round(cy + (p.X - cx), 3));
        }

        public static List<PointF> ReadPoints(List<object> arr)
        {
            List<PointF> pts = new List<PointF>();
            if (arr == null) return pts;
            foreach (object item in arr)
            {
                List<object> pair = item as List<object>;
                if (pair != null && pair.Count >= 2 && pair[0] is double && pair[1] is double)
                    pts.Add(new PointF((float)(double)pair[0], (float)(double)pair[1]));
            }
            return pts;
        }

        public static List<object> WritePoints(IEnumerable<PointF> pts)
        {
            List<object> arr = new List<object>();
            foreach (PointF p in pts) arr.Add(new List<object> { (double)p.X, (double)p.Y });
            return arr;
        }

        public static T ParseEnum<T>(string s, T def) where T : struct
        {
            T v;
            return Enum.TryParse(s, true, out v) ? v : def;
        }
    }

    // =====================================================================
    //  Entities (things on a page, and the graphics of a symbol)
    // =====================================================================
    public abstract class Entity
    {
        protected Entity() { Id = ""; Color = ""; Opt = ""; }

        [Browsable(false)]
        public string Id { get; set; }

        [Category("Appearance"), Description("Color name or #RRGGBB. Empty = black.")]
        public string Color { get; set; }

        [Category("Option"), DisplayName("Option")]
        [Description("Empty = always shown. COOLING = only with option COOLING. !COOLING = only without it. Combine with &, e.g. COOLING&!1PH.")]
        [TypeConverter(typeof(OptionExprConverter))]
        public string Opt { get; set; }

        [Browsable(false)]
        public abstract string TypeName { get; }

        public abstract void Move(float dx, float dy);

        /// <summary>Rotates the entity 90 degrees clockwise around a point.</summary>
        public abstract void RotateAround(float cx, float cy);

        /// <summary>Mirrors the entity left/right at the vertical line x = cx.</summary>
        public abstract void MirrorAround(float cx);

        /// <summary>Flips the entity upside down at the horizontal line y = cy (= mirror, then turn 180 degrees).</summary>
        public virtual void FlipAround(float cx, float cy)
        {
            MirrorAround(cx);
            RotateAround(cx, cy);
            RotateAround(cx, cy);
        }
        public abstract RectangleF Bounds();
        public abstract bool Hit(PointF p, float tol);

        /// <summary>The texts that belong to this part and can be translated, searched and replaced: a text itself, a symbol's fields, a table's title.</summary>
        [Browsable(false)]
        public virtual IEnumerable<TextEntity> OwnTexts { get { return Enumerable.Empty<TextEntity>(); } }
        protected abstract void Write(JsonObject o);
        protected abstract void Read(JsonObject o);

        public JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["type"] = TypeName;
            if (!string.IsNullOrEmpty(Id)) o["id"] = Id;
            Write(o);
            o.SetIf("opt", Opt);
            o.SetIf("color", Color);
            return o;
        }

        public static Entity FromJson(JsonObject o)
        {
            Entity e;
            switch (o.Str("type").ToLowerInvariant())
            {
                case "symbol": e = new SymbolEntity(); break;
                case "wire": e = new WireEntity(); break;
                case "line": e = new LineEntity(); break;
                case "rect": e = new RectEntity(); break;
                case "circle": e = new CircleEntity(); break;
                case "arc": e = new ArcEntity(); break;
                case "text": e = new TextEntity(); break;
                case "params": e = new ParamTableEntity(); break;
                default: e = new RawEntity(); break;
            }
            e.Id = o.Str("id");
            e.Color = o.Str("color");
            e.Opt = o.Str("opt").Trim();
            e.Read(o);
            return e;
        }

        public Entity Clone() { return FromJson(ToJson()); }
    }

    /// <summary>Entity of a type this version does not know. Kept untouched so nothing is lost on save.</summary>
    public class RawEntity : Entity
    {
        private JsonObject raw = new JsonObject();
        public override string TypeName { get { return raw.Str("type", "unknown"); } }
        public override void Move(float dx, float dy) { }
        public override void RotateAround(float cx, float cy) { }
        public override void MirrorAround(float cx) { }
        public override RectangleF Bounds() { return RectangleF.Empty; }
        public override bool Hit(PointF p, float tol) { return false; }
        protected override void Read(JsonObject o) { raw = o; }
        protected override void Write(JsonObject o)
        {
            foreach (string k in raw.Keys)
                if (k != "type" && k != "id" && k != "color" && k != "opt") o[k] = raw[k];
        }
    }

    public abstract class StrokeEntity : Entity
    {
        [Category("Appearance")]
        public LineStyle Style { get; set; }

        [Category("Appearance"), Description("Line width in mm. 0 = default.")]
        public float Width { get; set; }

        protected void WriteStroke(JsonObject o)
        {
            if (Style != LineStyle.Solid) o["style"] = Style.ToString().ToLowerInvariant();
            o.SetIf("width", Width, 0);
        }

        protected void ReadStroke(JsonObject o)
        {
            Style = Geo.ParseEnum(o.Str("style"), LineStyle.Solid);
            Width = o.F("width");
        }
    }

    public abstract class PolyEntity : StrokeEntity
    {
        protected PolyEntity() { Points = new List<PointF>(); }

        [Browsable(false)]
        public List<PointF> Points { get; private set; }

        [Browsable(false)]
        public virtual bool IsClosed { get { return false; } }

        public override void Move(float dx, float dy)
        {
            for (int i = 0; i < Points.Count; i++) Points[i] = new PointF(Points[i].X + dx, Points[i].Y + dy);
        }

        public override void RotateAround(float cx, float cy)
        {
            for (int i = 0; i < Points.Count; i++) Points[i] = Geo.Rot90(Points[i], cx, cy);
        }

        public override void MirrorAround(float cx)
        {
            for (int i = 0; i < Points.Count; i++) Points[i] = new PointF(2 * cx - Points[i].X, Points[i].Y);
        }

        public override RectangleF Bounds() { return Geo.BoundsOf(Points); }

        public override bool Hit(PointF p, float tol)
        {
            if (Points.Count == 1) return Geo.Dist(p, Points[0]) <= tol;
            for (int i = 0; i + 1 < Points.Count; i++)
                if (Geo.DistToSegment(p, Points[i], Points[i + 1]) <= tol) return true;
            if (IsClosed && Points.Count > 2 && Geo.DistToSegment(p, Points[Points.Count - 1], Points[0]) <= tol) return true;
            return false;
        }

        protected override void Write(JsonObject o)
        {
            o["points"] = Geo.WritePoints(Points);
            WriteStroke(o);
        }

        protected override void Read(JsonObject o)
        {
            Points = Geo.ReadPoints(o.Arr("points"));
            ReadStroke(o);
        }
    }

    /// <summary>Electrical wire or pneumatic hose: an orthogonal polyline that connects pins.</summary>
    public class WireEntity : PolyEntity
    {
        public WireEntity() { Label = ""; Note = new TextEntity { Size = 2.5f }; }
        public override string TypeName { get { return "wire"; } }

        [Category("Wire"), Description("Wire number / hose label shown next to the wire.")]
        public string Label { get; set; }

        /// <summary>Where the number stands when it has a place of its own (moved by hand, or taken from a converted drawing): page
        /// position, size, direction. It moves with the wire. Null: at the middle of the longest part.</summary>
        [Browsable(false)]
        public TextEntity LabelAt { get; set; }

        /// <summary>The number as a text on the page, null when the wire has none.</summary>
        public TextEntity LabelText() { return WireText.Number(this); }

        /// <summary>What is written along the wire beside its number (its Text and translation Key), e.g. "2.5 mm\u00b2 blue".</summary>
        [Browsable(false)] public TextEntity Note { get; private set; }

        [Category("Wire"), DisplayName("Description"), Description("A text along the wire, on the other side of its number: shown when something is entered.")]
        public string Description { get { return Note.DisplayText; } set { if ((value ?? "") == Note.DisplayText) return; Note.Text = value ?? ""; Note.Key = ""; } }

        [Browsable(false)]
        public override IEnumerable<TextEntity> OwnTexts { get { if (Note.Text != "" || Note.Key != "") { Note.Id = Id; yield return Note; } } }

        public override void Move(float dx, float dy) { base.Move(dx, dy); if (LabelAt != null) LabelAt.Move(dx, dy); }
        public override void RotateAround(float cx, float cy) { base.RotateAround(cx, cy); LabelAt = null; }
        public override void MirrorAround(float cx) { base.MirrorAround(cx); LabelAt = null; }

        [Category("Wire"), DisplayName("No number needed"), Description("True for short wires that do not get a wire number; the wire numbering tool then leaves them out.")]
        public bool NoNumber { get; set; }

        [Category("Wire"), DisplayName("Number written level"), Description("The number runs along the wire: upright beside a vertical one. True: it is always written level.")]
        public bool LevelNumber { get; set; }

        /// <summary>A supply line across the sheet: the name of its potential (Rails keeps its arrows). "" = an ordinary wire.</summary>
        [Browsable(false)]
        public string Rail { get { return rail ?? ""; } set { rail = value ?? ""; } }
        private string rail = "";

        [Category("Cable"), Description("Tag of the cable this wire runs in, e.g. -W1 (define the cable in Tools > Cables). Empty = single wire.")]
        [TypeConverter(typeof(CableConverter))]
        public string Cable { get { return cable ?? ""; } set { cable = value ?? ""; } }
        private string cable = "";

        [Category("Cable"), Description("Core of the cable: number or colour, e.g. 1, 2, BK, BN, GNYE.")]
        public string Core { get { return core ?? ""; } set { core = value ?? ""; } }
        private string core = "";

        protected override void Write(JsonObject o) { base.Write(o); o.SetIf("label", Label); WriteLabelAt(o); o.SetIf("note", Note.Text); o.SetIf("noteKey", Note.Key); o.SetIf("nonum", NoNumber); o.SetIf("level", LevelNumber); o.SetIf("cable", Cable); o.SetIf("core", Core); o.SetIf("rail", Rail); }
        protected override void Read(JsonObject o) { base.Read(o); Label = o.Str("label"); NoNumber = o.Bool("nonum"); LevelNumber = o.Bool("level"); Cable = o.Str("cable"); Core = o.Str("core"); Rail = o.Str("rail"); Note.Text = o.Str("note"); Note.Key = o.Str("noteKey"); ReadLabelAt(o); }

        private void WriteLabelAt(JsonObject o)
        {
            if (LabelAt == null || string.IsNullOrEmpty(Label)) return;
            JsonObject a = new JsonObject();
            a["x"] = Math.Round((double)LabelAt.X, 2); a["y"] = Math.Round((double)LabelAt.Y, 2);
            a["size"] = (double)LabelAt.Size;
            a.SetIf("rot", LabelAt.Rot, 0);
            if (LabelAt.Align != HAlign.Left) a["align"] = LabelAt.Align.ToString().ToLowerInvariant();
            if (LabelAt.VAlign != VAlign.Bottom) a["valign"] = LabelAt.VAlign.ToString().ToLowerInvariant();
            o["labelAt"] = a;
        }

        private void ReadLabelAt(JsonObject o)
        {
            JsonObject a = o.Obj("labelAt");
            LabelAt = a == null ? null : new TextEntity
            {
                X = a.F("x"), Y = a.F("y"), Size = a.F("size", 2.5f), Rot = (int)a.F("rot"),
                Align = Geo.ParseEnum(a.Str("align"), HAlign.Left), VAlign = Geo.ParseEnum(a.Str("valign"), VAlign.Bottom)
            };
        }
    }

    /// <summary>Plain graphic polyline / polygon (no electrical meaning).</summary>
    public class LineEntity : PolyEntity
    {
        public override string TypeName { get { return "line"; } }

        [Category("Appearance")]
        public bool Closed { get; set; }

        [Category("Appearance")]
        public bool Fill { get; set; }

        public override bool IsClosed { get { return Closed; } }

        protected override void Write(JsonObject o) { base.Write(o); o.SetIf("closed", Closed); o.SetIf("fill", Fill); }
        protected override void Read(JsonObject o) { base.Read(o); Closed = o.Bool("closed"); Fill = o.Bool("fill"); }
    }

    public class RectEntity : StrokeEntity
    {
        public override string TypeName { get { return "rect"; } }

        [Category("Geometry")] public float X { get; set; }
        [Category("Geometry")] public float Y { get; set; }
        [Category("Geometry")] public float W { get; set; }
        [Category("Geometry")] public float H { get; set; }
        [Category("Appearance")] public bool Fill { get; set; }

        public override void Move(float dx, float dy) { X += dx; Y += dy; }

        public override void RotateAround(float cx, float cy)
        {
            RectangleF b = Geo.BoundsOf(new[] { Geo.Rot90(new PointF(X, Y), cx, cy), Geo.Rot90(new PointF(X + W, Y + H), cx, cy) });
            X = b.X; Y = b.Y; W = b.Width; H = b.Height;
        }

        public override void MirrorAround(float cx) { X = 2 * cx - X - W; }
        public override RectangleF Bounds() { return new RectangleF(X, Y, W, H); }

        public override bool Hit(PointF p, float tol)
        {
            RectangleF outer = RectangleF.Inflate(Bounds(), tol, tol);
            if (!outer.Contains(p)) return false;
            if (Fill) return true;
            RectangleF inner = RectangleF.Inflate(Bounds(), -tol, -tol);
            return inner.Width <= 0 || inner.Height <= 0 || !inner.Contains(p);
        }

        protected override void Write(JsonObject o)
        {
            o["x"] = (double)X; o["y"] = (double)Y; o["w"] = (double)W; o["h"] = (double)H;
            o.SetIf("fill", Fill);
            WriteStroke(o);
        }

        protected override void Read(JsonObject o)
        {
            X = o.F("x"); Y = o.F("y"); W = o.F("w"); H = o.F("h");
            if (W < 0) { X += W; W = -W; }
            if (H < 0) { Y += H; H = -H; }
            Fill = o.Bool("fill");
            ReadStroke(o);
        }
    }

    public class CircleEntity : StrokeEntity
    {
        public override string TypeName { get { return "circle"; } }

        [Category("Geometry"), Description("Center X")] public float X { get; set; }
        [Category("Geometry"), Description("Center Y")] public float Y { get; set; }
        [Category("Geometry"), Description("Radius")] public float R { get; set; }
        [Category("Appearance")] public bool Fill { get; set; }

        public override void Move(float dx, float dy) { X += dx; Y += dy; }
        public override void RotateAround(float cx, float cy) { PointF p = Geo.Rot90(new PointF(X, Y), cx, cy); X = p.X; Y = p.Y; }
        public override void MirrorAround(float cx) { X = 2 * cx - X; }
        public override RectangleF Bounds() { return new RectangleF(X - R, Y - R, 2 * R, 2 * R); }

        public override bool Hit(PointF p, float tol)
        {
            float d = Geo.Dist(p, new PointF(X, Y));
            return Fill ? d <= R + tol : Math.Abs(d - R) <= tol;
        }

        protected override void Write(JsonObject o)
        {
            o["x"] = (double)X; o["y"] = (double)Y; o["r"] = (double)R;
            o.SetIf("fill", Fill);
            WriteStroke(o);
        }

        protected override void Read(JsonObject o)
        {
            X = o.F("x"); Y = o.F("y"); R = Math.Abs(o.F("r"));
            Fill = o.Bool("fill");
            ReadStroke(o);
        }
    }

    /// <summary>Circular arc. Angles in degrees, 0 = to the right (+X), positive = clockwise on screen.</summary>
    public class ArcEntity : StrokeEntity
    {
        public override string TypeName { get { return "arc"; } }

        [Category("Geometry")] public float X { get; set; }
        [Category("Geometry")] public float Y { get; set; }
        [Category("Geometry")] public float R { get; set; }
        [Category("Geometry"), Description("Start angle in degrees (0 = right, clockwise).")] public float Start { get; set; }
        [Category("Geometry"), Description("Sweep angle in degrees (clockwise).")] public float Sweep { get; set; }

        public override void Move(float dx, float dy) { X += dx; Y += dy; }

        public override void RotateAround(float cx, float cy)
        {
            PointF p = Geo.Rot90(new PointF(X, Y), cx, cy);
            X = p.X; Y = p.Y;
            Start = (Start + 90) % 360;
        }

        public override void MirrorAround(float cx)
        {
            X = 2 * cx - X;
            Start = ((180 - Start - Sweep) % 360 + 360) % 360;
        }

        public override RectangleF Bounds() { return new RectangleF(X - R, Y - R, 2 * R, 2 * R); }
        public override bool Hit(PointF p, float tol) { return Math.Abs(Geo.Dist(p, new PointF(X, Y)) - R) <= tol; }

        protected override void Write(JsonObject o)
        {
            o["x"] = (double)X; o["y"] = (double)Y; o["r"] = (double)R;
            o["start"] = (double)Start; o["sweep"] = (double)Sweep;
            WriteStroke(o);
        }

        protected override void Read(JsonObject o)
        {
            X = o.F("x"); Y = o.F("y"); R = Math.Abs(o.F("r"));
            Start = o.F("start"); Sweep = o.F("sweep", 360);
            ReadStroke(o);
        }
    }

    public class TextEntity : Entity
    {
        public const float DefaultSize = 3.5f;

        public TextEntity() { Text = ""; Key = ""; Size = DefaultSize; Field = ""; }

        public override string TypeName { get { return "text"; } }
        [Browsable(false)]
        public override IEnumerable<TextEntity> OwnTexts { get { yield return this; } }

        [Category("Text"), Description("Text to show. Use \\n in the file for a new line.")]
        public string Text { get; set; }

        [Category("Text"), Description("Optional key in library translations.json. When set, the translated text is shown instead of Text.")]
        [TypeConverter(typeof(TranslationKeyConverter))]
        public string Key { get; set; }

        [Category("Text"), Description("Text height in mm.")]
        public float Size { get; set; }

        [Category("Text")] public HAlign Align { get; set; }
        [Category("Text")] public VAlign VAlign { get; set; }
        [Category("Text")] public bool Bold { get; set; }

        /// <summary>In a symbol of the library: the name of a text each placed symbol fills in for itself (a terminal's
        /// function, a model). In SymbolEntity.Fields: which one it is, X and Y then move it from its place.</summary>
        [Browsable(false)]
        public string Field { get; set; }

        /// <summary>In SymbolEntity.Fields: a text the symbol has no place for. X, Y are then its place from the symbol's origin.</summary>
        [Browsable(false)]
        public bool OwnPlace { get; set; }

        [Category("Geometry")] public float X { get; set; }
        [Category("Geometry")] public float Y { get; set; }

        [Category("Geometry"), Description("Rotation in degrees, counter-clockwise (90 = reads bottom to top).")]
        public float Rot { get; set; }

        [Browsable(false)]
        public string DisplayText
        {
            get
            {
                if (!string.IsNullOrEmpty(Key))
                {
                    LocText t = App.FindTranslation(Key);
                    if (t != null)
                    {
                        string s = t.Get(App.Lang);
                        if (s != "") return s;
                    }
                }
                return Text ?? "";
            }
        }

        public override void Move(float dx, float dy) { X += dx; Y += dy; }

        // Texts keep their reading direction; only the anchor point moves with the group.
        public override void RotateAround(float cx, float cy) { PointF p = Geo.Rot90(new PointF(X, Y), cx, cy); X = p.X; Y = p.Y; }

        public override void MirrorAround(float cx)
        {
            X = 2 * cx - X;
            if (Align == HAlign.Left) Align = HAlign.Right; else if (Align == HAlign.Right) Align = HAlign.Left;
        }

        // Texts stay readable: only the anchor moves.
        public override void FlipAround(float cx, float cy) { Y = 2 * cy - Y; }

        /// <summary>Unrotated text box relative to the anchor point (approximate, no Graphics needed).</summary>
        public RectangleF LocalBox()
        {
            string[] lines = DisplayText.Split('\n');
            int maxLen = 1;
            foreach (string l in lines) maxLen = Math.Max(maxLen, l.Length);
            float w = maxLen * Size * 0.62f;
            float h = lines.Length * Size * 1.25f;
            float x = Align == HAlign.Left ? 0 : Align == HAlign.Center ? -w / 2 : -w;
            float y = VAlign == VAlign.Top ? 0 : VAlign == VAlign.Middle ? -h / 2 : -h;
            return new RectangleF(x, y, w, h);
        }

        public override RectangleF Bounds()
        {
            RectangleF b = LocalBox();
            PointF[] c =
            {
                Geo.Rotate(b.Left, b.Top, -Rot), Geo.Rotate(b.Right, b.Top, -Rot),
                Geo.Rotate(b.Right, b.Bottom, -Rot), Geo.Rotate(b.Left, b.Bottom, -Rot)
            };
            RectangleF r = Geo.BoundsOf(c);
            r.Offset(X, Y);
            return r;
        }

        public override bool Hit(PointF p, float tol) { return RectangleF.Inflate(Bounds(), tol, tol).Contains(p); }

        protected override void Write(JsonObject o)
        {
            o["x"] = (double)X; o["y"] = (double)Y;
            o["text"] = Text ?? "";
            o.SetIf("key", Key);
            o.SetIf("size", Size, DefaultSize);
            if (Align != HAlign.Left) o["align"] = Align.ToString().ToLowerInvariant();
            if (VAlign != VAlign.Bottom) o["valign"] = VAlign.ToString().ToLowerInvariant();
            o.SetIf("rot", Rot, 0);
            o.SetIf("bold", Bold);
            o.SetIf("field", Field);
        }

        protected override void Read(JsonObject o)
        {
            X = o.F("x"); Y = o.F("y");
            Text = o.Str("text"); Key = o.Str("key"); Field = o.Str("field");
            Size = o.F("size", DefaultSize);
            if (Size <= 0) Size = DefaultSize;
            Align = Geo.ParseEnum(o.Str("align"), HAlign.Left);
            VAlign = Geo.ParseEnum(o.Str("valign"), VAlign.Bottom);
            Rot = o.F("rot");
            Bold = o.Bool("bold");
        }
    }

    /// <summary>A symbol from the library placed on a page.</summary>
    public partial class SymbolEntity : Entity
    {
        public SymbolEntity() { Symbol = ""; Tag = ""; Component = ""; Description = ""; Terminals = ""; LeftOpen = ""; Fields = new List<TextEntity>(); Colors = new List<string>(); }

        /// <summary>The texts filled in for this symbol (the function of each terminal of a PLC card, a drive's model): for a
        /// field of the symbol its Text or translation Key; X, Y = how far it is moved from its place in the symbol, Size = 0: the symbol's.</summary>
        [Browsable(false)]
        public List<TextEntity> Fields { get; private set; }

        [Browsable(false)]
        public override IEnumerable<TextEntity> OwnTexts { get { return Fields; } }

        /// <summary>Where the tag stands when it was moved by hand: from the symbol's origin, in page directions. Null: beside the drawing, where there is room.</summary>
        [Browsable(false)]
        public PointF? TagAt { get; set; }

        /// <summary>The colour of the core at each connection point, in their order ("" where none is given): codes as in WireColor.</summary>
        [Browsable(false)]
        public List<string> Colors { get; private set; }

        public string ColorAt(int pin) { return pin >= 0 && pin < Colors.Count ? Colors[pin] ?? "" : ""; }

        public void SetColor(int pin, string kept)
        {
            while (Colors.Count <= pin) Colors.Add("");
            Colors[pin] = kept ?? "";
            while (Colors.Count > 0 && string.IsNullOrEmpty(Colors[Colors.Count - 1])) Colors.RemoveAt(Colors.Count - 1);
        }

        public TextEntity FieldText(string field) { return Fields.FirstOrDefault(f => f.Field == field); }

        public void SetField(string field, string text, string key)
        {
            TextEntity f = FieldText(field);
            if (f == null) Fields.Add(f = new TextEntity { Field = field, Size = 0 });
            f.Text = text ?? "";
            f.Key = key ?? "";
        }

        /// <summary>The field of the value that stands under the tag (a breaker's 10A, a motor's 1.5kW).</summary>
        public const string ValueField = "rating";

        /// <summary>Whether the value stands under the tag: for components whose drawing has no place of its own for it.</summary>
        public bool HasValue { get { SymbolDef d = Def; return d != null && d.ValueName != null; } }

        [Category("Component"), DisplayName("Value"), Description("What this one is set or made for, e.g. 10A, 1.5kW, 24VDC 10A. It is shown under the tag and can be another one at each place.")]
        public string Value
        {
            get { TextEntity f = FieldText(ValueField); return f == null ? "" : f.DisplayText; }
            set
            {
                string v = (value ?? "").Replace("\r", "").Trim();
                if (v == Value) return;
                if (v == "" && HasValue) Fields.RemoveAll(f => f.Field == ValueField); else SetField(ValueField, v, "");
            }
        }

        /// <summary>The symbol's texts as they stand on the page: its fixed ones and its fields filled in.</summary>
        public List<TextEntity> PageTexts()
        {
            List<TextEntity> list = new List<TextEntity>();
            SymbolDef d = Def;
            if (d == null) return list;
            bool flip = Mirror ^ (Rot == 180), sideways = Rot == 90 || Rot == 270;
            foreach (TextEntity t in d.Graphics.OfType<TextEntity>())
            {
                TextEntity f = t.Field == "" ? null : FieldText(t.Field);
                PointF p = ToPage(t.X + (f == null ? 0 : f.X), t.Y + (f == null ? 0 : f.Y));
                list.Add(new TextEntity
                {
                    Id = Id, Field = t.Field, X = p.X, Y = p.Y, Text = f == null ? t.Text : f.Text, Key = f == null ? t.Key : f.Key, Size = f != null && f.Size > 0 ? f.Size : t.Size, Bold = t.Bold, VAlign = t.VAlign,
                    Align = !flip ? t.Align : t.Align == HAlign.Left ? HAlign.Right : t.Align == HAlign.Right ? HAlign.Left : t.Align,
                    Rot = sideways ? 0 : t.Rot, Color = t.Color
                });
            }
            // texts of its own that the symbol has no place for: they stand where they were put and turn with nothing
            foreach (TextEntity f in Fields)
            {
                if (!f.OwnPlace || d.Graphics.OfType<TextEntity>().Any(t => t.Field == f.Field)) continue;
                PointF p = ToPage(f.X, f.Y);
                list.Add(new TextEntity { Id = Id, Field = f.Field, X = p.X, Y = p.Y, Text = f.Text, Key = f.Key, Size = f.Size > 0 ? f.Size : 2.5f, Align = f.Align, VAlign = f.VAlign, Rot = f.Rot, Bold = f.Bold });
            }
            return list;
        }

        /// <summary>Where a page position is in the symbol's own directions (the reverse of ToPage).</summary>
        public PointF FromPage(PointF p)
        {
            PointF q = Geo.Rotate(p.X - X, p.Y - Y, -Rot);
            return new PointF((float)Math.Round(Mirror ? -q.X : q.X, 2), (float)Math.Round(q.Y, 2));
        }

        public override string TypeName { get { return "symbol"; } }

        [Category("Component"), DisplayName("Component"), Description("Id of the component in the library.")]
        [TypeConverter(typeof(SymbolIdConverter))]
        public string Symbol { get; set; }

        [Category("Component"), Description("Device tag, e.g. -K1, -Q2, -Y3.")]
        public string Tag { get; set; }

        [Category("Component"), DisplayName("Part number"), Description("Part number from the component database (used for the bill of materials).")]
        [TypeConverter(typeof(ComponentConverter))]
        public string Component { get; set; }

        [Category("Component"), Description("Short function text shown under the tag.")]
        public string Description { get; set; }

        [Category("Component"), DisplayName("Hide other places"), Description("True: the blue list of the other places with the same tag is not written beside this one. It is still found with a right click.")]
        public bool HidePlaces { get; set; }

        /// <summary>The connection points that stay without a wire on purpose, counted from 1: "3 5". They are not marked red.</summary>
        [Browsable(false)]
        public string LeftOpen { get; set; }

        public bool IsLeftOpen(int pin) { return !string.IsNullOrEmpty(LeftOpen) && LeftOpen.Split(' ').Contains((pin + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)); }

        public void SetLeftOpen(int pin, bool open)
        {
            string n = (pin + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            List<string> now = (LeftOpen ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(x => x != n).ToList();
            if (open) now.Add(n);
            LeftOpen = string.Join(" ", now);
        }

        [Category("Component"), DisplayName("Terminal numbers"), Description("This device's own terminal numbers in the order of the connection points, with a blank between them, e.g. 23 24. Empty: those of the component.")]
        public string Terminals { get; set; }

        /// <summary>Its tag, or its name in the library when it has none.</summary>
        [Browsable(false)]
        public string Called
        {
            get
            {
                if (!string.IsNullOrEmpty(Tag)) return Tag;
                string n = Def == null ? "" : Def.Name.Get(L.Lang);
                return n != "" ? n : Symbol;
            }
        }

        /// <summary>The number or name of a connection point: this device's own one, otherwise the component's.</summary>
        public string PinName(int i)
        {
            string name = OwnPinName(i);
            SymbolDef d = Def;
            if (name != "" || d == null || d.ReplacedBy == null) return name;
            // an earlier component's lead has a point of its own at its far end: it is the terminal the lead belongs to
            for (int k = 0; k < d.Pins.Count && name == ""; k++) if (d.SameTerminal(i, k)) name = OwnPinName(k);
            return name;
        }

        private string OwnPinName(int i)
        {
            if (!string.IsNullOrEmpty(Terminals))
            {
                string[] own = Terminals.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (i < own.Length && own[i] != "-") return own[i];
            }
            SymbolDef d = Def;
            return d != null && i >= 0 && i < d.Pins.Count ? d.Pins[i].Name : "";
        }

        [Category("Geometry")] public float X { get; set; }
        [Category("Geometry")] public float Y { get; set; }

        [Category("Geometry"), DisplayName("Turned on the page (°)"), Description("How the symbol is turned on the page, clockwise: 0, 90, 180 or 270. (A drive's rotary switch is in \"Component values\".)")]
        public int Rot { get; set; }

        [Category("Geometry"), DisplayName("Mirrored on the page"), Description("Mirror left/right (applied before rotation).")]
        public bool Mirror { get; set; }

        [Browsable(false)]
        public SymbolDef Def { get { return App.Lib.FindSymbol(Symbol); } }

        public PointF ToPage(float lx, float ly)
        {
            if (Mirror) lx = -lx;
            PointF p = Geo.Rotate(lx, ly, Rot);
            return new PointF((float)Math.Round(p.X + X, 3), (float)Math.Round(p.Y + Y, 3));
        }

        public List<PointF> PinPositions()
        {
            List<PointF> list = new List<PointF>();
            SymbolDef d = Def;
            if (d != null) foreach (PinDef pin in d.Pins) list.Add(ToPage(pin.X, pin.Y));
            return list;
        }

        public override void Move(float dx, float dy) { X += dx; Y += dy; }

        public override void RotateAround(float cx, float cy)
        {
            PointF p = Geo.Rot90(new PointF(X, Y), cx, cy);
            X = p.X; Y = p.Y;
            Rot = (Rot + 90) % 360;
            TagAt = null;
        }

        public override void MirrorAround(float cx)
        {
            X = 2 * cx - X;
            Mirror = !Mirror;
            Rot = (360 - Rot) % 360;
            TagAt = null;
        }

        public override RectangleF Bounds()
        {
            SymbolDef d = Def;
            if (d == null) return new RectangleF(X - 5, Y - 5, 10, 10);
            RectangleF b = d.LocalBounds;
            PointF[] c = { ToPage(b.Left, b.Top), ToPage(b.Right, b.Top), ToPage(b.Right, b.Bottom), ToPage(b.Left, b.Bottom) };
            return Geo.BoundsOf(c);
        }

        public override bool Hit(PointF p, float tol)
        {
            return RectangleF.Inflate(Bounds(), tol, tol).Contains(p) ||
                   PageTexts().Any(t => t.Field != "" && t.DisplayText != "" && t.Hit(p, 0));       // the texts beside it are its own
        }

        protected override void Write(JsonObject o)
        {
            o["symbol"] = Symbol;
            o["x"] = (double)X; o["y"] = (double)Y;
            o.SetIf("rot", Rot, 0);
            o.SetIf("mirror", Mirror);
            o.SetIf("tag", Tag);
            if (TagAt != null) o["tagAt"] = new List<object> { (double)TagAt.Value.X, (double)TagAt.Value.Y };
            o.SetIf("component", Component);
            o.SetIf("description", Description);
            o.SetIf("terminals", Terminals);
            o.SetIf("hidePlaces", HidePlaces);
            o.SetIf("leftOpen", LeftOpen);
            if (Colors.Count > 0) o["colors"] = Colors.Select(c => (object)(c ?? "")).ToList();
            if (Fields.Count == 0) return;
            JsonObject fs = new JsonObject();
            foreach (TextEntity f in Fields)
            {
                if (!f.OwnPlace && f.Key == "" && f.X == 0 && f.Y == 0 && f.Size <= 0) { fs[f.Field] = f.Text; continue; }
                JsonObject x = new JsonObject();
                x["text"] = f.Text;
                x.SetIf("key", f.Key);
                x.SetIf("dx", f.X, 0);
                x.SetIf("dy", f.Y, 0);
                if (f.Size > 0) x["size"] = (double)f.Size;
                if (f.OwnPlace)
                {
                    x["own"] = true;
                    if (f.Align != HAlign.Left) x["align"] = f.Align.ToString().ToLowerInvariant();
                    if (f.VAlign != VAlign.Bottom) x["valign"] = f.VAlign.ToString().ToLowerInvariant();
                    x.SetIf("rot", f.Rot, 0);
                    x.SetIf("bold", f.Bold);
                }
                fs[f.Field] = x;
            }
            o["fields"] = fs;
        }

        protected override void Read(JsonObject o)
        {
            Symbol = o.Str("symbol");
            X = o.F("x"); Y = o.F("y");
            Rot = ((int)Math.Round(o.Num("rot")) % 360 + 360) % 360;
            Mirror = o.Bool("mirror");
            Tag = o.Str("tag");
            Terminals = o.Str("terminals");
            HidePlaces = o.Bool("hidePlaces");
            LeftOpen = o.Str("leftOpen");
            List<object> at = o.Arr("tagAt");
            TagAt = at != null && at.Count >= 2 && at[0] is double && at[1] is double ? new PointF((float)(double)at[0], (float)(double)at[1]) : (PointF?)null;
            Component = o.Str("component");
            Description = o.Str("description");
            Colors.Clear();
            foreach (object c in o.Arr("colors") ?? new List<object>()) Colors.Add(c as string ?? "");
            Fields.Clear();
            JsonObject fs = o.Obj("fields");
            if (fs == null) return;
            foreach (string k in fs.Keys)
            {
                JsonObject x = fs[k] as JsonObject;
                Fields.Add(x == null ? new TextEntity { Field = k, Text = fs[k] as string ?? "", Size = 0 }
                    : new TextEntity { Field = k, Text = x.Str("text"), Key = x.Str("key"), X = x.F("dx"), Y = x.F("dy"), Size = x.F("size", 0), OwnPlace = x.Bool("own"),
                        Align = Geo.ParseEnum(x.Str("align"), HAlign.Left), VAlign = Geo.ParseEnum(x.Str("valign"), VAlign.Bottom), Rot = x.F("rot"), Bold = x.Bool("bold") });
            }
        }
    }

    /// <summary>One parameter of a table: its name, its value and, when given, a word about it.</summary>
    public class ParamItem
    {
        public string Name = "", Value = "", Note = "";
    }

    /// <summary>
    /// A table of parameters (an inverter's, a drive's): a title and the parameters one under the other, in as many columns as
    /// wanted. The columns are as wide as what is in them, so a table with three parameters and one with thirty look alike.
    /// </summary>
    public class ParamTableEntity : Entity
    {
        public ParamTableEntity() { Title = new TextEntity { Size = 3.5f }; Items = new List<ParamItem>(); Columns = 1; Size = 3f; Device = ""; }

        public override string TypeName { get { return "params"; } }

        /// <summary>The title (its Text and translation Key; its place is the table's).</summary>
        [Browsable(false)] public TextEntity Title { get; private set; }
        [Browsable(false)] public List<ParamItem> Items { get; private set; }
        [Browsable(false)] public override IEnumerable<TextEntity> OwnTexts
        {
            get
            {
                Title.Id = Id;
                yield return Title;
                // the words that are translated: so nobody takes their translations for unused
                foreach (string w in Items.SelectMany(i => new[] { i.Name, i.Value, i.Note }))
                {
                    string key = KeyOf(w);
                    if (key != "") yield return new TextEntity { Id = Id, Text = w, Key = key };
                }
            }
        }

        [Category("Table"), Description("The device the parameters belong to, e.g. E7 (shown before the title).")]
        public string Device { get; set; }

        [Category("Table"), Description("How many columns of parameters stand beside each other.")]
        public int Columns { get; set; }

        [Category("Table"), Description("Text height in mm.")]
        public float Size { get; set; }

        [Category("Geometry")] public float X { get; set; }
        [Category("Geometry")] public float Y { get; set; }

        public int Cols { get { return Math.Max(1, Math.Min(Math.Max(1, Items.Count), Columns)); } }
        public int Rows { get { return Math.Max(1, (Items.Count + Cols - 1) / Cols); } }
        public float RowHeight { get { return (float)Math.Round(Size * 2f, 2); } }

        private IEnumerable<ParamItem> InColumn(int c)
        {
            return Items.Skip(c * Rows).Take(Rows).Select(i => new ParamItem { Name = Shown(i.Name), Value = WireColor.Shown(i.Value, App.Lang) ?? Shown(i.Value), Note = WireColor.Shown(i.Note, App.Lang) ?? Shown(i.Note) });
        }

        /// <summary>A word of the table in the language of the drawing, when the project's translations have it.</summary>
        private static string Shown(string word)
        {
            string key = KeyOf(word);
            return key == "" ? word : App.FindTranslation(key).Get(App.Lang);
        }

        private static string KeyOf(string word)
        {
            if (App.Project == null || word.IndexOf('%') < 0 && (word.Length < 4 || !word.Any(char.IsLetter))) return "";
            return App.Project.Translations.Where(kv => kv.Value.Has(word)).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "";
        }

        private float WidthOf(IEnumerable<string> texts, float least)
        {
            float w = texts.Select(x => TextSize.Width(x, Size, false)).DefaultIfEmpty(0).Max();
            return (float)Math.Ceiling(Math.Max(least, w + Size * 1.2f));
        }

        private string Caption
        {
            get { string t = Title.DisplayText.Replace("\r", "").Trim(); return Device == "" ? t : t == "" ? Device : Device + "  \u2013  " + t; }
        }

        private float TitleHeight { get { return Caption == "" ? 0 : Title.Size * (0.75f + 1.25f * Caption.Split('\n').Length); } }

        /// <summary>The lines and texts the table is drawn with, in page coordinates.</summary>
        public List<Entity> Parts()
        {
            List<Entity> r = new List<Entity>();
            float x = X, y = Y + TitleHeight, h = RowHeight;
            bool notes = Items.Any(i => i.Note != "");
            for (int c = 0; c < Cols; c++)
            {
                List<ParamItem> col = InColumn(c).ToList();
                float wn = WidthOf(col.Select(i => i.Name), Size * 3.2f), wv = WidthOf(col.Select(i => i.Value), Size * 3.2f);
                float wt = notes ? WidthOf(col.Select(i => i.Note), Size * 3.2f) : 0;
                float w = wn + wv + wt, bottom = y + Rows * h;
                r.Add(new RectEntity { X = x, Y = y, W = w, H = Rows * h, Width = 0.35f });
                r.Add(Line(x + wn, y, x + wn, bottom));
                if (notes) r.Add(Line(x + wn + wv, y, x + wn + wv, bottom));
                for (int i = 1; i < Rows; i++) r.Add(Line(x, y + i * h, x + w, y + i * h));
                for (int i = 0; i < col.Count; i++)
                {
                    float m = y + (i + 0.5f) * h;
                    r.Add(Cell(col[i].Name, x + Size * 0.6f, m, HAlign.Left));
                    r.Add(Cell(col[i].Value, x + wn + wv - Size * 0.6f, m, HAlign.Right));
                    if (notes) r.Add(Cell(col[i].Note, x + wn + wv + Size * 0.6f, m, HAlign.Left));
                }
                x += w;
            }
            if (Caption != "") r.Add(new TextEntity { X = X, Y = Y + TitleHeight - Title.Size * 0.45f, Text = Caption, Size = Title.Size, Bold = true });
            return r;
        }

        private static LineEntity Line(float x1, float y1, float x2, float y2)
        {
            LineEntity l = new LineEntity { Width = 0.18f };
            l.Points.Add(new PointF(x1, y1));
            l.Points.Add(new PointF(x2, y2));
            return l;
        }

        private TextEntity Cell(string text, float x, float y, HAlign align) { return new TextEntity { X = x, Y = y, Text = text, Size = Size, Align = align, VAlign = VAlign.Middle }; }

        public override void Move(float dx, float dy) { X += dx; Y += dy; }

        // a table stays upright: it turns and mirrors with its middle
        public override void RotateAround(float cx, float cy)
        {
            RectangleF b = Bounds();
            PointF m = Geo.Rot90(new PointF(b.X + b.Width / 2, b.Y + b.Height / 2), cx, cy);
            X = (float)Math.Round(m.X - b.Width / 2, 2); Y = (float)Math.Round(m.Y - b.Height / 2, 2);
        }
        public override void MirrorAround(float cx) { X = (float)Math.Round(2 * cx - X - Bounds().Width, 2); }

        public override RectangleF Bounds()
        {
            List<RectEntity> frames = Parts().OfType<RectEntity>().ToList();
            float right = frames.Max(f => f.X + f.W), bottom = frames.Max(f => f.Y + f.H);
            return RectangleF.FromLTRB(X, Y, Math.Max(right, X + TextSize.Width(Caption, Title.Size, true)), bottom);
        }

        public override bool Hit(PointF p, float tol) { return RectangleF.Inflate(Bounds(), tol, tol).Contains(p); }

        protected override void Write(JsonObject o)
        {
            o["x"] = (double)X; o["y"] = (double)Y;
            o.SetIf("device", Device);
            o.SetIf("title", Title.Text);
            o.SetIf("key", Title.Key);
            o.SetIf("columns", Columns, 1);
            o.SetIf("size", Size, 3);
            o["items"] = Items.Select(i => (object)(i.Note == "" ? new List<object> { i.Name, i.Value } : new List<object> { i.Name, i.Value, i.Note })).ToList();
        }

        protected override void Read(JsonObject o)
        {
            X = o.F("x"); Y = o.F("y");
            Device = o.Str("device");
            Title.Text = o.Str("title");
            Title.Key = o.Str("key");
            Columns = Math.Max(1, (int)o.Num("columns", 1));
            Size = Math.Max(1f, o.F("size", 3));
            Items.Clear();
            foreach (object row in o.Arr("items") ?? new List<object>())
            {
                List<object> cells = row as List<object>;
                if (cells == null || cells.Count == 0) continue;
                Func<int, string> at = i => i < cells.Count && cells[i] != null ? Convert.ToString(cells[i], System.Globalization.CultureInfo.InvariantCulture) : "";
                Items.Add(new ParamItem { Name = at(0), Value = at(1), Note = at(2) });
            }
        }
    }

    /// <summary>How wide a text is (Arial), without a Graphics: the letters' own widths.</summary>
    public static class TextSize
    {
        public static float Width(string text, float size, bool bold)
        {
            float best = 0;
            foreach (string line in (text ?? "").Split('\n'))
            {
                float w = 0;
                foreach (char c in line)
                {
                    if (char.IsDigit(c)) w += 0.556f;
                    else if (c == ' ' || c == '.' || c == ',' || c == ':' || c == ';' || c == '\'' || c == '|' || c == '/' || c == 'I') w += 0.28f;
                    else if ("ijltf\u0131()-[]r".IndexOf(c) >= 0) w += 0.3f;
                    else if ("mwMW@%".IndexOf(c) >= 0) w += 0.86f;
                    else if (c == '=' || c == '+' || c == '<' || c == '>') w += 0.584f;
                    else if (char.IsUpper(c)) w += 0.7f;
                    else if (c > 0x2000) w += 1f;
                    else w += 0.55f;
                }
                best = Math.Max(best, w);
            }
            return best * size * (bold ? 1.06f : 1f);
        }
    }

    // ---------------------------------------------------------------------
    //  Drop-down lists for the property grid
    // ---------------------------------------------------------------------
    public abstract class ListConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext context) { return true; }
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) { return false; }
        protected abstract List<string> Values(ITypeDescriptorContext context);
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
        {
            return new StandardValuesCollection(Values(context));
        }
    }

    public class SymbolIdConverter : ListConverter
    {
        protected override List<string> Values(ITypeDescriptorContext context)
        {
            return App.Lib.Listed.Select(d => d.Id).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    public class TranslationKeyConverter : ListConverter
    {
        protected override List<string> Values(ITypeDescriptorContext context)
        {
            List<string> list = App.Lib.Translations.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            list.Insert(0, "");
            return list;
        }
    }

    public class OptionExprConverter : ListConverter
    {
        protected override List<string> Values(ITypeDescriptorContext context)
        {
            List<string> list = new List<string> { "" };
            if (App.Project != null)
                foreach (OptionDef o in App.Project.Options) { list.Add(o.Id); list.Add("!" + o.Id); }
            return list;
        }
    }

    public class CableConverter : ListConverter
    {
        protected override List<string> Values(ITypeDescriptorContext context)
        {
            return App.Project != null ? App.Project.Cables.Select(c => c.Tag).ToList() : new List<string>();
        }
    }

    public class ComponentConverter : ListConverter
    {
        protected override List<string> Values(ITypeDescriptorContext context)
        {
            SymbolEntity s = context != null ? context.Instance as SymbolEntity : null;
            List<string> matching = new List<string>();
            if (s != null)
                matching = App.Lib.Components.Where(c => string.Equals(c.Symbol, s.Symbol, StringComparison.OrdinalIgnoreCase))
                    .Select(c => c.PartNo).ToList();
            if (matching.Count == 0) matching = App.Lib.Components.Select(c => c.PartNo).ToList();
            matching.Sort(StringComparer.OrdinalIgnoreCase);
            matching.Insert(0, "");
            return matching;
        }
    }
}
