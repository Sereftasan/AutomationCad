using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutomationCad.Core
{
    /// <summary>
    /// Texts that stand loose beside a component but speak of it - the colours of an encoder's cores, a breaker's rating, what a valve
    /// does - become the component's own: they move with it, and its window shows them. And what a converted drawing left behind:
    /// lines that lie on a wire.
    /// </summary>
    public static class LooseTexts
    {
        public class Match
        {
            public Page Page;
            public TextEntity Text;
            public SymbolEntity Symbol;
            public int Pin = -1;                 // a colour: the connection point
            public string Field = "";            // otherwise the text it becomes; "" = a new one of its own
            public float Far;
        }

        private static readonly Regex Rating = new Regex(@"^\d+([.,]\d+)?(\s*-\s*\d+([.,]\d+)?)?\s*(A|mA|kA)$", RegexOptions.CultureInvariant);
        private static readonly Regex Number = new Regex(@"^[\s\d.,:/+\-]*$|^[A-Z]{1,3}\d{0,4}$", RegexOptions.CultureInvariant);

        private static WireColor ColorOf(TextEntity t) { return t.Size > 4.6f ? null : WireColor.Find(t.Text) ?? WireColor.Find(t.DisplayText); }

        private static bool IsDevice(SymbolEntity s)
        {
            SymbolDef d = s.Def;
            return d != null && !Xref.IsReference(s) && d.Category.IndexOf("Connection", StringComparison.OrdinalIgnoreCase) < 0 && d.Category.IndexOf("Contacts", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool HasPlace(SymbolEntity s, string field) { return s.Def != null && s.Def.Graphics.OfType<TextEntity>().Any(g => g.Field == field); }
        private static bool Free(SymbolEntity s, string field) { TextEntity f = s.FieldText(field); return HasPlace(s, field) && (f == null || f.DisplayText == ""); }

        private static float Gap(RectangleF a, RectangleF b)
        {
            float dx = Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right)), dy = Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static PointF Mid(RectangleF r) { return new PointF((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2); }

        /// <summary>The loose texts of a page that clearly belong to one component. Nothing is changed.</summary>
        public static List<Match> Find(Page page)
        {
            List<Match> all = new List<Match>();
            if (page.LoadError != null || page.Generated != "") return all;
            List<TextEntity> texts = page.Entities.OfType<TextEntity>().Where(t => t.DisplayText.Trim() != "").ToList();
            if (texts.Count == 0) return all;
            List<SymbolEntity> syms = page.Entities.OfType<SymbolEntity>().Where(s => s.Def != null).ToList();
            List<SymbolEntity> devices = syms.Where(IsDevice).ToList();
            List<List<WireEntity>> nets = null;
            List<Match> tries = new List<Match>();
            foreach (TextEntity t in texts)
            {
                RectangleF box = Drawing.Labels.TextBox(t);
                string shown = t.DisplayText.Trim();
                bool upright = Math.Abs(t.Rot % 180) > 45;
                if (ColorOf(t) != null)
                {
                    if (nets == null) nets = WireTools.Nets(page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList());
                    // the wire it stands along
                    WireEntity along = null;
                    float near = 5;
                    foreach (WireEntity w in nets.SelectMany(n => n).Where(w => w.Opt == t.Opt || w.Opt == ""))
                        for (int i = 0; i + 1 < w.Points.Count; i++)
                        {
                            PointF a = w.Points[i], b = w.Points[i + 1];
                            if (Math.Abs(a.X - b.X) < 0.01f != upright) continue;
                            float lap = upright ? Math.Min(box.Bottom, Math.Max(a.Y, b.Y)) - Math.Max(box.Top, Math.Min(a.Y, b.Y)) : Math.Min(box.Right, Math.Max(a.X, b.X)) - Math.Max(box.Left, Math.Min(a.X, b.X));
                            if (lap < 1) continue;
                            float d = upright ? Math.Max(0, Math.Max(box.Left - a.X, a.X - box.Right)) : Math.Max(0, Math.Max(box.Top - a.Y, a.Y - box.Bottom));
                            if (d < near) { near = d; along = w; }
                        }
                    if (along == null) continue;
                    // its two ends, and on through a strip terminal: the nearest device
                    HashSet<List<WireEntity>> seen = new HashSet<List<WireEntity>>();
                    List<KeyValuePair<List<WireEntity>, float>> look = new List<KeyValuePair<List<WireEntity>, float>> { new KeyValuePair<List<WireEntity>, float>(nets.First(n => n.Contains(along)), 0) };
                    Match best = null;
                    for (int i = 0; i < look.Count && i < 12; i++)
                    {
                        if (!seen.Add(look[i].Key)) continue;
                        foreach (SymbolEntity s in syms.Where(x => x.Opt == t.Opt))
                        {
                            List<PointF> pins = s.PinPositions();
                            List<int> at = Enumerable.Range(0, pins.Count).Where(k => look[i].Key.Any(w => w.Hit(pins[k], 0.06f))).ToList();
                            if (at.Count == 0) continue;
                            if (devices.Contains(s))
                                foreach (int k in at)
                                {
                                    float far = Gap(box, new RectangleF(pins[k], SizeF.Empty)) + look[i].Value;
                                    if (far < 26 && s.ColorAt(k) == "" && (best == null || far < best.Far)) best = new Match { Page = page, Text = t, Symbol = s, Pin = k, Far = far };
                                }
                            else if (Drawing.Labels.IsTerminal(s) && look[i].Value < 1 && Gap(box, s.Bounds()) < 14)
                                foreach (PointF q in pins) foreach (List<WireEntity> n in nets.Where(n => n.Any(w => w.Hit(q, 0.06f)))) look.Add(new KeyValuePair<List<WireEntity>, float>(n, 4));
                        }
                    }
                    if (best != null) tries.Add(best);
                    continue;
                }
                if (Rating.IsMatch(shown))
                {
                    foreach (SymbolEntity s in devices.Where(x => x.Opt == t.Opt && Free(x, "rating")))
                    {
                        float far = Gap(box, s.Bounds());
                        if (far < 12) tries.Add(new Match { Page = page, Text = t, Symbol = s, Field = "rating", Far = far });
                    }
                    continue;
                }
                foreach (SymbolEntity s in devices.Where(x => x.Opt == t.Opt))
                {
                    RectangleF b = s.Bounds();
                    PointF m = Mid(box), c = Mid(b);
                    // written into its drawing, or the type of its cable beside it
                    if (Free(s, "model") && !upright && RectangleF.Inflate(b, 0.5f, 0.5f).Contains(m) && t.Size < 4.6f) { tries.Add(new Match { Page = page, Text = t, Symbol = s, Field = "model", Far = 0 }); continue; }
                    if (Free(s, "cable") && shown.IndexOf("CBL", StringComparison.OrdinalIgnoreCase) > 0) { float g = Gap(box, b); if (g < 16) tries.Add(new Match { Page = page, Text = t, Symbol = s, Field = "cable", Far = g }); continue; }
                    TextEntity place = s.Def.Graphics.OfType<TextEntity>().FirstOrDefault(x => x.Field == "function");
                    if (place == null || !Free(s, "function") || t.Size < 2.9f || shown.Length < 4 || Number.IsMatch(shown) || Math.Abs(place.Rot % 180) > 45 != upright || s.Rot != 0) continue;
                    if (upright)
                    {
                        // in its column, or close at its side
                        float off = Math.Abs(m.X - s.X);
                        if (off < 8.5f && box.Top > b.Bottom && s.Def.Category.IndexOf("Sensors", StringComparison.OrdinalIgnoreCase) < 0) tries.Add(new Match { Page = page, Text = t, Symbol = s, Field = "function", Far = 3 * off + 0.1f * (box.Top - b.Bottom) });
                        else if (Gap(box, b) < 14 && box.Bottom > b.Top - 6 && box.Top < b.Bottom + 6) tries.Add(new Match { Page = page, Text = t, Symbol = s, Field = "function", Far = 6 + Gap(box, b) });
                    }
                    else if (Math.Abs(m.X - c.X) < 6 && box.Top > b.Bottom - 1 && box.Top - b.Bottom < 12) tries.Add(new Match { Page = page, Text = t, Symbol = s, Field = "function", Far = box.Top - b.Bottom });
                }
            }
            // the nearest first; each text and each place once
            HashSet<TextEntity> gone = new HashSet<TextEntity>();
            HashSet<string> taken = new HashSet<string>();
            foreach (Match m in tries.OrderBy(x => x.Far))
            {
                if (gone.Contains(m.Text) || !taken.Add(m.Symbol.Id + "|" + (m.Pin >= 0 ? "#" + m.Pin : m.Field))) continue;
                gone.Add(m.Text);
                all.Add(m);
            }
            return all;
        }

        /// <summary>Makes the text the component's own. It stays where it stands (a colour goes beside its connection point).</summary>
        public static void Attach(Match m)
        {
            SymbolEntity s = m.Symbol;
            TextEntity t = m.Text;
            if (m.Pin >= 0) s.SetColor(m.Pin, ColorOf(t).Code);
            else
            {
                TextEntity place = m.Field == "" ? null : s.Def.Graphics.OfType<TextEntity>().FirstOrDefault(x => x.Field == m.Field);
                if (place == null)
                {
                    int n = 1;
                    while (s.FieldText("text " + n) != null) n++;
                    PointF p = s.FromPage(new PointF(t.X, t.Y));
                    s.Fields.Add(new TextEntity { Field = "text " + n, OwnPlace = true, Text = t.Text, Key = t.Key, X = p.X, Y = p.Y, Size = t.Size, Align = t.Align, VAlign = t.VAlign, Rot = t.Rot, Bold = t.Bold });
                }
                else
                {
                    s.SetField(m.Field, t.Text, t.Key);
                    TextEntity f = s.FieldText(m.Field);
                    f.X = f.Y = 0;
                    f.Size = Math.Abs(t.Size - place.Size) < 0.05f ? 0 : t.Size;
                    // so far from the symbol's place for it that it covers what it covered
                    PointF was = Mid(Drawing.Labels.TextBox(t)), now = Mid(Drawing.Labels.TextBox(s.PageTexts().First(x => x.Field == m.Field))), a = s.FromPage(was), b = s.FromPage(now);
                    f.X = (float)Math.Round(a.X - b.X, 2);
                    f.Y = (float)Math.Round(a.Y - b.Y, 2);
                    if (Math.Abs(f.X) < 1.1f) f.X = 0;
                    if (Math.Abs(f.Y) < 0.6f) f.Y = 0;
                }
            }
            m.Page.Entities.Remove(t);
        }

        /// <summary>The component one text can be given to by hand: what Find says, else the nearest component.</summary>
        public static Match For(Page page, TextEntity t)
        {
            Match m = Find(page).FirstOrDefault(x => x.Text == t);
            if (m != null) return m;
            RectangleF box = Drawing.Labels.TextBox(t);
            SymbolEntity s = page.Entities.OfType<SymbolEntity>().Where(x => IsDevice(x) && x.Opt == t.Opt && Gap(box, x.Bounds()) < 40).OrderBy(x => Gap(box, x.Bounds())).FirstOrDefault();
            return s == null ? null : new Match { Page = page, Text = t, Symbol = s };
        }

        // ------------------------------------------------------------ what was left behind
        /// <summary>Plain lines that lie on wires with their whole length, and lines and texts that stand twice at the same place.</summary>
        public static List<Entity> Leftovers(Page page)
        {
            List<Entity> list = new List<Entity>();
            if (page.LoadError != null || page.Generated != "") return list;
            List<WireEntity> wires = page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList();
            List<LineEntity> lines = page.Entities.OfType<LineEntity>().Where(l => !l.Closed && !l.Fill && l.Points.Count >= 2).ToList();
            foreach (LineEntity l in lines)
            {
                bool covered = true;
                for (int i = 0; i + 1 < l.Points.Count && covered; i++)
                {
                    PointF a = l.Points[i], b = l.Points[i + 1];
                    int n = Math.Max(2, (int)(Geo.Dist(a, b) / 0.5f));
                    for (int k = 0; k <= n && covered; k++)
                    {
                        PointF q = new PointF(a.X + (b.X - a.X) * k / n, a.Y + (b.Y - a.Y) * k / n);
                        covered = wires.Any(w => (w.Opt == l.Opt || w.Opt == "") && w.Hit(q, 0.05f));
                    }
                }
                if (covered) list.Add(l);
            }
            HashSet<string> seen = new HashSet<string>();
            foreach (Entity e in page.Entities)
            {
                if (!(e is LineEntity || e is TextEntity || e is CircleEntity || e is RectEntity) || list.Contains(e)) continue;
                TextEntity t = e as TextEntity;
                if (t != null && t.DisplayText.Trim() == "") { list.Add(e); continue; }
                JsonObject o = e.ToJson();
                o.Remove("id");
                if (!seen.Add(Json.WriteCompact(o))) list.Add(e);
            }
            return list;
        }
    }
}
