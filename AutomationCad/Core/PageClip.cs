using System;
using System.Collections.Generic;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// Copy and paste of whole pages, also from one project to another. The clipboard text is the page JSON with
    /// the option definitions and the project's own translation texts the page uses, so the copy looks the same elsewhere.
    /// </summary>
    public static class PageClip
    {
        public const string Prefix = "AUTOMATIONCAD-PAGES:";

        public static string Export(Project p, IList<Page> pages)
        {
            JsonObject o = new JsonObject();
            o["format"] = 1.0;
            o["from"] = p.Name ?? "";
            List<object> arr = new List<object>();
            HashSet<string> options = new HashSet<string>(StringComparer.OrdinalIgnoreCase), keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (Page pg in pages)
            {
                if (pg.LoadError != null) continue;
                arr.Add(pg.ToJson());
                foreach (OptTerm t in OptionExpr.Parse(pg.Opt)) options.Add(t.Id);
                foreach (Entity e in pg.Entities)
                {
                    foreach (OptTerm t in OptionExpr.Parse(e.Opt)) options.Add(t.Id);
                    TextEntity te = e as TextEntity;
                    if (te != null && !string.IsNullOrEmpty(te.Key)) keys.Add(te.Key);
                }
            }
            o["pages"] = arr;
            List<object> opts = new List<object>();
            foreach (OptionDef d in p.Options) if (options.Contains(d.Id)) opts.Add(d.ToJson());
            o["options"] = opts;
            JsonObject tr = new JsonObject();
            foreach (string k in keys.OrderBy(x => x, StringComparer.Ordinal))
                if (p.Translations.ContainsKey(k)) tr[k] = p.Translations[k].ToJson();
            o["translations"] = tr;
            return Prefix + Json.WriteCompact(o);
        }

        public static bool IsPages(string text) { return text != null && text.StartsWith(Prefix, StringComparison.Ordinal); }

        public class Result
        {
            public List<Page> Pages = new List<Page>();
            public List<string> AddedOptions = new List<string>(), AddedKeys = new List<string>(), DifferentKeys = new List<string>();
        }

        /// <summary>
        /// Inserts the pages after the page 'after' (or at the end) with the next free numbers. Option definitions and project
        /// texts that the target project does not have are added; a text key the target already has with another text keeps
        /// the target's text (it is listed in DifferentKeys).
        /// </summary>
        public static Result Import(Project p, string text, Page after)
        {
            if (!IsPages(text)) throw new FormatException("No AutomationCad pages on the clipboard.");
            JsonObject o = Json.Parse(text.Substring(Prefix.Length)) as JsonObject;
            if (o == null) throw new FormatException("The pages on the clipboard cannot be read.");
            Result r = new Result();
            List<object> opts = o.Arr("options");
            if (opts != null)
                foreach (JsonObject oo in opts.OfType<JsonObject>())
                {
                    OptionDef d = OptionDef.FromJson(oo);
                    if (d.Id == "" || p.FindOption(d.Id) != null) continue;
                    p.Options.Add(d);
                    r.AddedOptions.Add(d.Id);
                }
            JsonObject tr = o["translations"] as JsonObject;
            if (tr != null)
                foreach (string k in tr.Keys.ToList())
                {
                    LocText t = LocText.FromJson(tr[k]);
                    LocText have = App.FindTranslationIn(p, App.Lib, k);
                    if (have == null) { p.Translations[k] = t; p.TranslationsModified = true; r.AddedKeys.Add(k); }
                    else if (Json.WriteCompact(have.ToJson()) != Json.WriteCompact(t.ToJson())) r.DifferentKeys.Add(k);
                }
            List<object> arr = o.Arr("pages");
            Page prev = after;
            if (arr != null)
                foreach (JsonObject po in arr.OfType<JsonObject>())
                {
                    Page pg = new Page();
                    pg.LoadJson(po, true);
                    pg.Modified = true;
                    if (prev != null && p.Pages.Contains(prev)) p.InsertPageAfter(prev, pg, false);
                    else
                    {
                        pg.Id = p.NextPageId();
                        p.Pages.Add(pg);
                        p.Modified = true;
                    }
                    r.Pages.Add(pg);
                    prev = pg;
                }
            if (r.AddedOptions.Count > 0) p.Modified = true;
            return r;
        }
    }
}
