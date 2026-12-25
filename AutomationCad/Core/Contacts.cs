using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// A relay or contactor is its coil: that one has the part number, the description and the list of its contacts. The contacts
    /// (one pole or the three main ones) only carry its tag and show the one place where the coil is.
    /// </summary>
    public static class Contacts
    {
        /// <summary>A contact: a part of a device that stands elsewhere.</summary>
        public static bool IsContact(SymbolEntity s) { return s != null && s.Def != null && s.Def.Category.EndsWith("/Contacts", StringComparison.OrdinalIgnoreCase); }

        /// <summary>A contact of a relay or contactor (not a button's, a door switch's).</summary>
        public static bool OfRelay(SymbolEntity s) { return IsContact(s) && s.Def.TagPrefix.EndsWith("K", StringComparison.OrdinalIgnoreCase); }

        public static bool IsCoil(SymbolEntity s) { return s != null && s.Def != null && s.Def.Category.EndsWith("/Relays", StringComparison.OrdinalIgnoreCase) && s.Def.Pins.Any(p => p.Name == "A1") && s.Def.TagPrefix.EndsWith("K", StringComparison.OrdinalIgnoreCase); }

        /// <summary>The coils of the project, each tag once.</summary>
        public static List<KeyValuePair<Page, SymbolEntity>> Coils(Project p)
        {
            return p.Pages.Where(g => g.LoadError == null && g.Generated == "").SelectMany(g => g.Entities.OfType<SymbolEntity>().Where(s => IsCoil(s) && !string.IsNullOrEmpty(s.Tag)).Select(s => new KeyValuePair<Page, SymbolEntity>(g, s)))
                .GroupBy(x => x.Value.Tag, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderBy(x => Wired(x.Key, x.Value) ? 0 : 1).First()).OrderBy(x => Reports.Natural(x.Value.Tag), StringComparer.Ordinal).ToList();
        }

        private static bool Wired(Page g, SymbolEntity s)
        {
            List<PointF> pins = s.PinPositions();
            return g.Entities.OfType<WireEntity>().Any(w => w.Points.Count >= 2 && pins.Any(q => w.Hit(q, 0.1f))) || g.Entities.OfType<SymbolEntity>().Any(x => x != s && x.PinPositions().Any(q => pins.Any(k => Geo.Dist(k, q) < 0.1f)));
        }

        /// <summary>A coil drawn a second time beside main contacts, only to show whose they are (drawings converted from Caddy++).</summary>
        public class Copy
        {
            public Page Page;
            public SymbolEntity Coil, Contacts, Real;
            public Page RealPage;
            public List<Entity> Links = new List<Entity>();
        }

        public static List<Copy> Copies(Project p)
        {
            List<Copy> list = new List<Copy>();
            List<KeyValuePair<Page, SymbolEntity>> coils = p.Pages.Where(g => g.LoadError == null && g.Generated == "").SelectMany(g => g.Entities.OfType<SymbolEntity>().Where(s => IsCoil(s) && !string.IsNullOrEmpty(s.Tag)).Select(s => new KeyValuePair<Page, SymbolEntity>(g, s))).ToList();
            foreach (var one in coils.GroupBy(c => c.Value.Tag, StringComparer.OrdinalIgnoreCase).Where(c => c.Count() > 1))
            {
                List<KeyValuePair<Page, SymbolEntity>> real = one.Where(c => Wired(c.Key, c.Value)).ToList();
                if (real.Count == 0) continue;
                foreach (var c in one.Where(x => !Wired(x.Key, x.Value)))
                {
                    SymbolEntity s = c.Value;
                    SymbolEntity to = c.Key.Entities.OfType<SymbolEntity>().Where(x => OfRelay(x) && x.Opt == s.Opt && (string.IsNullOrEmpty(x.Tag) || string.Equals(x.Tag, s.Tag, StringComparison.OrdinalIgnoreCase)) && Math.Abs(x.Y - s.Y) < 3 && Math.Abs(x.X - s.X) < 40)
                        .OrderBy(x => Math.Abs(x.X - s.X)).FirstOrDefault();
                    if (to == null) continue;
                    RectangleF between = RectangleF.FromLTRB(Math.Min(s.X, to.X) - 0.1f, s.Y - 0.1f, Math.Max(s.X, to.X) + 15, s.Y + 10.1f);
                    Copy copy = new Copy { Page = c.Key, Coil = s, Contacts = to, Real = real[0].Value, RealPage = real[0].Key };
                    copy.Links.AddRange(c.Key.Entities.OfType<LineEntity>().Where(l => l.Points.Count == 2 && !l.Closed && Math.Abs(l.Points[0].Y - l.Points[1].Y) < 0.05f && Math.Abs(l.Points[0].X - l.Points[1].X) > 5 && l.Points.All(between.Contains)));
                    list.Add(copy);
                }
            }
            return list;
        }

        /// <summary>Takes such copies out: the contacts get the tag, what was written at the copy goes to the coil. Returns the pages that change.</summary>
        public static List<Page> Merge(Copy c)
        {
            c.Contacts.Tag = c.Coil.Tag;
            c.Contacts.TagAt = null;
            ToCoil(c.Coil, c.Real);
            c.Page.Entities.Remove(c.Coil);
            foreach (Entity e in c.Links) c.Page.Entities.Remove(e);
            return new[] { c.Page, c.RealPage }.Distinct().ToList();
        }

        private static void ToCoil(SymbolEntity from, SymbolEntity coil)
        {
            if (string.IsNullOrEmpty(coil.Component)) coil.Component = from.Component;
            if (string.IsNullOrEmpty(coil.Description)) coil.Description = from.Description;
            if (coil.HasValue && coil.Value == "" && from.HasValue && from.Value != "") coil.Value = from.Value;
        }

        /// <summary>Contacts with a part number or description that belongs to their coil.</summary>
        public static List<KeyValuePair<Page, SymbolEntity>> Loaded(Project p)
        {
            HashSet<string> coils = new HashSet<string>(Coils(p).Select(c => c.Value.Tag), StringComparer.OrdinalIgnoreCase);
            return p.Pages.Where(g => g.LoadError == null && g.Generated == "").SelectMany(g => g.Entities.OfType<SymbolEntity>().Where(s => OfRelay(s) && !string.IsNullOrEmpty(s.Component) && coils.Contains(s.Tag)).Select(s => new KeyValuePair<Page, SymbolEntity>(g, s))).ToList();
        }

        /// <summary>All of it for a project. Returns how many places.</summary>
        public static int Tidy(Project p)
        {
            int n = 0;
            foreach (Copy c in Copies(p)) { foreach (Page g in Merge(c)) g.Modified = true; n++; }
            List<KeyValuePair<Page, SymbolEntity>> coils = Coils(p);
            foreach (var at in Loaded(p))
            {
                var coil = coils.First(c => string.Equals(c.Value.Tag, at.Value.Tag, StringComparison.OrdinalIgnoreCase));
                ToCoil(at.Value, coil.Value);
                if (string.Equals(at.Value.Description, coil.Value.Description, StringComparison.OrdinalIgnoreCase) || string.Equals(at.Value.Description, at.Value.Component, StringComparison.OrdinalIgnoreCase)) at.Value.Description = "";
                if (!string.Equals(at.Value.Component, coil.Value.Component, StringComparison.OrdinalIgnoreCase)) continue;       // two different numbers: his to say which is right
                at.Value.Component = "";
                at.Key.Modified = coil.Key.Modified = true;
                n++;
            }
            return n;
        }
    }
}
