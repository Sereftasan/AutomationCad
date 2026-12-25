using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AutomationCad.Core
{
    public class KeyUsage
    {
        public string ProjectName = "";
        public string ProjectFolder = "";
        public string PageId = "";
        public string EntityId = "";
        public string Text = "";
    }

    public class OptionUse
    {
        public Page Page;
        public int Added;          // parts that exist only with the option
        public int Removed;        // parts that the option switches off
        public bool PageLevel;     // the whole page belongs to the option
    }

    /// <summary>Where translation keys and options are used, in this project and in other projects on the disk.</summary>
    public static class Usage
    {
        public static List<KeyUsage> InProject(Project p, string key)
        {
            List<KeyUsage> list = new List<KeyUsage>();
            foreach (Page pg in p.Pages)
                foreach (TextEntity t in pg.AllTexts())
                    if (string.Equals(t.Key, key, StringComparison.Ordinal))
                        list.Add(new KeyUsage { ProjectName = p.Name, ProjectFolder = p.Folder, PageId = pg.Id, EntityId = t.Id, Text = t.Text });
            return list;
        }

        public static Dictionary<string, int> CountKeys(Project p)
        {
            Dictionary<string, int> d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Page pg in p.Pages)
                foreach (TextEntity t in pg.AllTexts())
                    if (!string.IsNullOrEmpty(t.Key)) d[t.Key] = (d.ContainsKey(t.Key) ? d[t.Key] : 0) + 1;
            return d;
        }

        /// <summary>Project folders below the projects folder (3 levels deep) and the given extra folders.</summary>
        public static List<string> ProjectFolders(IEnumerable<string> extra)
        {
            List<string> result = new List<string>();
            Action<string, int> walk = null;
            walk = delegate(string dir, int depth)
            {
                try
                {
                    if (File.Exists(Path.Combine(dir, "project.json"))) { result.Add(dir); return; }
                    if (depth <= 0) return;
                    foreach (string sub in Directory.GetDirectories(dir))
                    {
                        string name = Path.GetFileName(sub);
                        if (name.StartsWith("_") || name.StartsWith(".")) continue;     // _history, _backup
                        walk(sub, depth - 1);
                    }
                }
                catch { /* no access */ }
            };
            if (Directory.Exists(App.ProjectsDir)) walk(App.ProjectsDir, 3);
            foreach (string f in extra)
                if (!string.IsNullOrEmpty(f) && File.Exists(Path.Combine(f, "project.json"))) result.Add(f);
            return result.Select(f => Path.GetFullPath(f).TrimEnd('\\', '/'))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string NameOf(string folder)
        {
            try { return Json.ParseObject(File.ReadAllText(Path.Combine(folder, "project.json"), Encoding.UTF8)).Str("name", Path.GetFileName(folder)); }
            catch { return Path.GetFileName(folder); }
        }

        /// <summary>Uses of one key in other projects (from their files on the disk).</summary>
        public static List<KeyUsage> InOtherProjects(string key, IEnumerable<string> folders, IEnumerable<string> except)
        {
            HashSet<string> skip = new HashSet<string>(except.Select(f => Path.GetFullPath(f).TrimEnd('\\', '/')), StringComparer.OrdinalIgnoreCase);
            List<KeyUsage> list = new List<KeyUsage>();
            foreach (string folder in folders)
                if (!skip.Contains(folder))
                    list.AddRange(KeysWithUsage(folder).Where(kv => string.Equals(kv.Key, key, StringComparison.Ordinal)).Select(kv => kv.Value));
            return list;
        }

        /// <summary>For every key: the names of the other projects that use it.</summary>
        public static Dictionary<string, SortedSet<string>> KeysOfOtherProjects(IEnumerable<string> folders, IEnumerable<string> except)
        {
            HashSet<string> skip = new HashSet<string>(except.Select(f => Path.GetFullPath(f).TrimEnd('\\', '/')), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, SortedSet<string>> d = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            foreach (string folder in folders)
            {
                if (skip.Contains(folder)) continue;
                foreach (KeyValuePair<string, KeyUsage> kv in KeysWithUsage(folder))
                {
                    SortedSet<string> set;
                    if (!d.TryGetValue(kv.Key, out set)) d[kv.Key] = set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    set.Add(kv.Value.ProjectName);
                }
            }
            return d;
        }

        /// <summary>(key, use) pairs of a project folder on the disk.</summary>
        public static IEnumerable<KeyValuePair<string, KeyUsage>> KeysWithUsage(string folder)
        {
            string pages = Path.Combine(folder, "pages");
            if (!Directory.Exists(pages)) yield break;
            string name = NameOf(folder);
            foreach (string file in Directory.GetFiles(pages, "*.json"))
            {
                string text;
                try { text = File.ReadAllText(file, Encoding.UTF8); }
                catch { continue; }
                if (text.IndexOf("\"key\"", StringComparison.Ordinal) < 0) continue;
                JsonObject o;
                try { o = Json.ParseObject(text); }
                catch { continue; }
                List<object> ents = o.Arr("entities");
                if (ents == null) continue;
                foreach (JsonObject e in ents.OfType<JsonObject>())
                {
                    JsonObject fields = e.Str("type") == "symbol" ? e.Obj("fields") : null;
                    if (fields != null)
                        foreach (JsonObject x in fields.Keys.Select(k => fields[k]).OfType<JsonObject>())
                            if (x.Str("key") != "")
                                yield return new KeyValuePair<string, KeyUsage>(x.Str("key"), new KeyUsage { ProjectName = name, ProjectFolder = folder, PageId = Path.GetFileNameWithoutExtension(file), EntityId = e.Str("id"), Text = x.Str("text") });
                    string key = e.Str("key");
                    if (key == "" || e.Str("type") != "text") continue;
                    yield return new KeyValuePair<string, KeyUsage>(key, new KeyUsage
                    {
                        ProjectName = name, ProjectFolder = folder, PageId = Path.GetFileNameWithoutExtension(file), EntityId = e.Str("id"), Text = e.Str("text")
                    });
                }
            }
        }

        // ------------------------------------------------------------ symbols
        /// <summary>Whether a placed symbol is this component, or an old one that it has replaced.</summary>
        private static bool Is(string placed, string id)
        {
            if (string.Equals(placed, id, StringComparison.OrdinalIgnoreCase)) return true;
            SymbolDef d = App.Lib.FindSymbol(placed);
            return d != null && d.Retired && d.ReplacedBy != null && string.Equals(d.ReplacedBy.Symbol, id, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Where a symbol is placed in this project (Text = device tag).</summary>
        public static List<KeyUsage> SymbolInProject(Project p, string symbolId)
        {
            List<KeyUsage> list = new List<KeyUsage>();
            foreach (Page pg in p.Pages)
                foreach (SymbolEntity s in pg.Entities.OfType<SymbolEntity>())
                    if (Is(s.Symbol, symbolId))
                        list.Add(new KeyUsage { ProjectName = p.Name, ProjectFolder = p.Folder, PageId = pg.Id, EntityId = s.Id, Text = s.Tag });
            return list;
        }

        /// <summary>Where a symbol is placed in other projects (from their files on the disk).</summary>
        public static List<KeyUsage> SymbolInOtherProjects(string symbolId, IEnumerable<string> folders, IEnumerable<string> except, Func<bool> stop = null)
        {
            HashSet<string> skip = new HashSet<string>(except.Select(f => Path.GetFullPath(f).TrimEnd('\\', '/')), StringComparer.OrdinalIgnoreCase);
            List<KeyUsage> list = new List<KeyUsage>();
            List<string> ids = App.Lib.Symbols.Keys.Where(k => Is(k, symbolId)).DefaultIfEmpty(symbolId).ToList();
            foreach (string folder in folders)
            {
                if (skip.Contains(folder)) continue;
                string pages = Path.Combine(folder, "pages");
                if (!Directory.Exists(pages)) continue;
                string name = null;
                foreach (string file in Directory.GetFiles(pages, "*.json"))
                {
                    string text;
                    if (stop != null && stop()) return list;
                    try { text = File.ReadAllText(file, Encoding.UTF8); }
                    catch { continue; }
                    if (!ids.Any(k => text.IndexOf("\"" + k + "\"", StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    JsonObject o;
                    try { o = Json.ParseObject(text); }
                    catch { continue; }
                    List<object> ents = o.Arr("entities");
                    if (ents == null) continue;
                    foreach (JsonObject e in ents.OfType<JsonObject>())
                    {
                        if (e.Str("type") != "symbol" || !Is(e.Str("symbol"), symbolId)) continue;
                        if (name == null) name = NameOf(folder);
                        list.Add(new KeyUsage { ProjectName = name, ProjectFolder = folder, PageId = o.Str("id", Path.GetFileNameWithoutExtension(file)), EntityId = e.Str("id"), Text = e.Str("tag") });
                    }
                }
            }
            return list;
        }

        // ------------------------------------------------------------ options
        public static List<OptionUse> OfOption(Project p, string id)
        {
            List<OptionUse> list = new List<OptionUse>();
            Func<string, int> has = expr =>
            {
                foreach (OptTerm t in OptionExpr.Parse(expr))
                    if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t.Neg ? -1 : 1;
                return 0;
            };
            foreach (Page pg in p.Pages)
            {
                OptionUse u = new OptionUse { Page = pg, PageLevel = has(pg.Opt) != 0 };
                foreach (Entity e in pg.Entities)
                {
                    int h = has(e.Opt);
                    if (h > 0) u.Added++;
                    else if (h < 0) u.Removed++;
                }
                if (u.PageLevel || u.Added > 0 || u.Removed > 0) list.Add(u);
            }
            return list;
        }

        /// <summary>1 = the expression needs the option, -1 = it needs the option to be off, 0 = it does not mention it.</summary>
        public static int Mentions(string expr, string id)
        {
            foreach (OptTerm t in OptionExpr.Parse(expr))
                if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t.Neg ? -1 : 1;
            return 0;
        }
    }
}
