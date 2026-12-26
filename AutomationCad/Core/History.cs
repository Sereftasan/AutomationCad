using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AutomationCad.Core
{
    public class VersionInfo
    {
        public string File = "";
        public DateTime Date;
        public string Comment = "";
        public bool Auto;
        public int Pages;
        public string Hash = "";
        public string Label
        {
            get { return Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + (Comment != "" ? "  -  " + Comment : ""); }
        }
    }

    /// <summary>
    /// Old versions of a project: each save stores the project files in a zip in the "_history" folder of the project.
    /// Saves without a comment are automatic and the oldest of them are removed after MaxAuto; named versions stay.
    /// </summary>
    public static class History
    {
        public const int MaxAuto = 200;
        private const string InfoEntry = "version.json";

        public static string Folder(Project p) { return Path.Combine(p.Folder, "_history"); }

        private static IEnumerable<string> ProjectFiles(string folder)
        {
            string pj = Path.Combine(folder, "project.json");
            if (File.Exists(pj)) yield return pj;
            string tr = Path.Combine(folder, "translations.json");
            if (File.Exists(tr)) yield return tr;
            string pages = Path.Combine(folder, "pages");
            if (Directory.Exists(pages))
                foreach (string f in Directory.GetFiles(pages, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) yield return f;
        }

        private static string HashOf(string folder)
        {
            using (SHA1 sha = SHA1.Create())
            {
                StringBuilder all = new StringBuilder();
                foreach (string f in ProjectFiles(folder))
                    all.Append(Rel(folder, f)).Append('\n').Append(File.ReadAllText(f, Encoding.UTF8)).Append('\n');
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(all.ToString()));
                return BitConverter.ToString(h).Replace("-", "");
            }
        }

        private static string Rel(string folder, string file)
        {
            return file.Substring(folder.TrimEnd('\\', '/').Length + 1).Replace('\\', '/');
        }

        /// <summary>Stores the files of the project as they are on disk now. Returns null when nothing changed since the last version.</summary>
        public static VersionInfo Save(Project p, string comment, bool auto)
        {
            string hash = HashOf(p.Folder);
            string dir = Folder(p);
            if (auto && LatestHash(dir) == hash) return null;
            Directory.CreateDirectory(dir);
            DateTime now = DateTime.Now;
            string file = Path.Combine(dir, now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
            int n = 1;
            while (File.Exists(file)) file = Path.Combine(dir, now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + n++ + ".zip");
            VersionInfo info = new VersionInfo
            {
                File = file, Date = now, Comment = comment ?? "", Auto = auto, Hash = hash,
                Pages = p.Pages.Count
            };
            using (FileStream fs = new FileStream(file, FileMode.CreateNew))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (string f in ProjectFiles(p.Folder))
                {
                    ZipArchiveEntry e = zip.CreateEntry(Rel(p.Folder, f), CompressionLevel.Optimal);
                    using (Stream s = e.Open())
                    {
                        byte[] bytes = File.ReadAllBytes(f);
                        s.Write(bytes, 0, bytes.Length);
                    }
                }
                JsonObject o = new JsonObject();
                o["date"] = now.ToString("o", CultureInfo.InvariantCulture);
                o["comment"] = info.Comment;
                o["auto"] = auto;
                o["pages"] = (double)info.Pages;
                o["hash"] = hash;
                ZipArchiveEntry ie = zip.CreateEntry(InfoEntry);
                using (StreamWriter w = new StreamWriter(ie.Open(), new UTF8Encoding(false))) w.Write(Json.Write(o));
            }
            Prune(p);
            return info;
        }

        /// <summary>Versions, newest first.</summary>
        public static List<VersionInfo> List(Project p)
        {
            List<VersionInfo> list = new List<VersionInfo>();
            string dir = Folder(p);
            if (!Directory.Exists(dir)) return list;
            foreach (string file in Directory.GetFiles(dir, "*.zip"))
            {
                try
                {
                    using (ZipArchive zip = ZipFile.OpenRead(file))
                    {
                        ZipArchiveEntry e = zip.GetEntry(InfoEntry);
                        if (e == null) continue;
                        JsonObject o;
                        using (StreamReader r = new StreamReader(e.Open(), Encoding.UTF8)) o = Json.ParseObject(r.ReadToEnd());
                        DateTime d;
                        DateTime.TryParse(o.Str("date"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d);
                        list.Add(new VersionInfo
                        {
                            File = file, Date = d, Comment = o.Str("comment"), Auto = o.Bool("auto"),
                            Pages = (int)o.Num("pages"), Hash = o.Str("hash")
                        });
                    }
                }
                catch { /* damaged zip: not listed */ }
            }
            return list.OrderByDescending(v => v.Date).ToList();
        }

        public static void SetComment(VersionInfo v, string comment)
        {
            using (ZipArchive zip = ZipFile.Open(v.File, ZipArchiveMode.Update))
            {
                ZipArchiveEntry e = zip.GetEntry(InfoEntry);
                JsonObject o;
                using (StreamReader r = new StreamReader(e.Open(), Encoding.UTF8)) o = Json.ParseObject(r.ReadToEnd());
                e.Delete();
                o["comment"] = comment ?? "";
                o["auto"] = string.IsNullOrEmpty(comment);
                ZipArchiveEntry ne = zip.CreateEntry(InfoEntry);
                using (StreamWriter w = new StreamWriter(ne.Open(), new UTF8Encoding(false))) w.Write(Json.Write(o));
            }
            v.Comment = comment ?? "";
            v.Auto = string.IsNullOrEmpty(comment);
        }

        /// <summary>
        /// Hash of the newest version. Only that one file is opened (the file names start with the date), so saving stays
        /// quick when the history is long.
        /// </summary>
        private static string LatestHash(string dir)
        {
            if (!Directory.Exists(dir)) return null;
            foreach (string file in Directory.GetFiles(dir, "*.zip").OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).Take(3))
            {
                try
                {
                    using (ZipArchive zip = ZipFile.OpenRead(file))
                    {
                        ZipArchiveEntry e = zip.GetEntry(InfoEntry);
                        if (e == null) continue;
                        using (StreamReader r = new StreamReader(e.Open(), Encoding.UTF8)) return Json.ParseObject(r.ReadToEnd()).Str("hash");
                    }
                }
                catch (Exception) { /* damaged zip: try the one before */ }
            }
            return null;
        }

        private static void Prune(Project p)
        {
            string dir = Folder(p);
            if (!Directory.Exists(dir) || Directory.GetFiles(dir, "*.zip").Length <= MaxAuto) return;     // nothing to remove yet
            List<VersionInfo> autos = List(p).Where(v => v.Auto).ToList();
            foreach (VersionInfo v in autos.Skip(MaxAuto))
                try { File.Delete(v.File); } catch { /* in use */ }
        }

        /// <summary>Opens an old version (read-only copy in the temp folder).</summary>
        public static Project Load(VersionInfo v)
        {
            string dir = Path.Combine(Path.GetTempPath(), "AutomationCad", "versions", Path.GetFileNameWithoutExtension(v.File) + "-" + Math.Abs(v.File.GetHashCode()));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            using (ZipArchive zip = ZipFile.OpenRead(v.File))
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (e.FullName == InfoEntry || e.FullName.Contains("..")) continue;
                    string target = Path.Combine(dir, e.FullName.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target, true);
                }
            return Project.Load(dir);
        }

        /// <summary>Writes an old version into a new folder as a separate project (to look at it next to the current one).</summary>
        public static string ExportCopy(Project current, VersionInfo v)
        {
            string parent = Path.GetDirectoryName(current.Folder.TrimEnd('\\', '/'));
            string name = Path.GetFileName(current.Folder.TrimEnd('\\', '/')) + " (" + v.Date.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ")";
            string dir = Path.Combine(parent ?? "", name);
            int n = 2;
            while (Directory.Exists(dir)) dir = Path.Combine(parent ?? "", name + " " + n++);
            Directory.CreateDirectory(dir);
            using (ZipArchive zip = ZipFile.OpenRead(v.File))
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (e.FullName == InfoEntry || e.FullName.Contains("..")) continue;
                    string target = Path.Combine(dir, e.FullName.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target, true);
                }
            return dir;
        }

        /// <summary>Copies the files of an old version over the project (the current state is stored as a version first).</summary>
        public static void Restore(Project current, VersionInfo v)
        {
            Save(current, "Before restoring " + v.Label, false);
            string pages = Path.Combine(current.Folder, "pages");
            if (Directory.Exists(pages))
                foreach (string f in Directory.GetFiles(pages, "*.json")) File.Delete(f);
            string tr = Path.Combine(current.Folder, "translations.json");
            using (ZipArchive zip = ZipFile.OpenRead(v.File))
            {
                if (zip.GetEntry("translations.json") == null && File.Exists(tr)) File.Delete(tr);
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (e.FullName == InfoEntry || e.FullName.Contains("..")) continue;
                    string target = Path.Combine(current.Folder, e.FullName.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target, true);
                }
            }
        }
    }

    // =====================================================================
    //  Comparing two versions
    // =====================================================================
    public enum ChangeKind { Added, Removed, Modified }

    public class EntityChange
    {
        public ChangeKind Kind;
        public Entity Old, New;
        public string What = "";        // e.g. "Symbol -K1 (coil)"
        public string Details = "";     // e.g. "x: 60 -> 75"
    }

    public class PageChange
    {
        public Page Old, New;
        public ChangeKind Kind;
        public readonly List<string> HeaderChanges = new List<string>();
        public readonly List<EntityChange> Changes = new List<EntityChange>();
        public string Id { get { return New != null ? New.Id : Old.Id; } }
        public string Title { get { return (New ?? Old).Title.Get(App.Lang); } }
    }

    public class ProjectChanges
    {
        public readonly List<string> Project = new List<string>();
        public readonly List<PageChange> Pages = new List<PageChange>();
        public bool Empty { get { return Project.Count == 0 && Pages.Count == 0; } }
    }

    public static class Compare
    {
        public static string Describe(Entity e)
        {
            SymbolEntity s = e as SymbolEntity;
            if (s != null) return L.T("Component") + " " + (s.Tag != "" ? s.Tag + " " : "") + "(" + s.Symbol + ")";
            WireEntity w = e as WireEntity;
            if (w != null) return L.T("Wire") + (w.Label != "" ? " " + w.Label : "");
            TextEntity t = e as TextEntity;
            if (t != null) return L.T("Text") + " \"" + (t.Text.Length > 30 ? t.Text.Substring(0, 30) + "..." : t.Text).Replace("\n", " ") + "\"";
            ParamTableEntity pt = e as ParamTableEntity;
            if (pt != null) return L.T("Parameter table") + " " + (pt.Title.Text != "" ? pt.Title.Text : pt.Device);
            return e.TypeName;
        }

        private static string Value(object v)
        {
            if (v == null) return "-";
            string s = v is string ? (string)v : Json.WriteCompact(v);
            return s.Length > 40 ? s.Substring(0, 40) + "..." : s;
        }

        /// <summary>Which properties differ, e.g. "x: 60 -> 75; tag: -K1 -> -K2".</summary>
        public static string Details(JsonObject a, JsonObject b)
        {
            List<string> parts = new List<string>();
            foreach (string k in a.Keys.Concat(b.Keys).Distinct())
            {
                if (k == "id") continue;
                string va = a.Has(k) ? Json.WriteCompact(a[k]) : null, vb = b.Has(k) ? Json.WriteCompact(b[k]) : null;
                if (va == vb) continue;
                if (k == "points") { parts.Add(L.T("points changed")); continue; }
                parts.Add(k + ": " + Value(a[k]) + " -> " + Value(b[k]));
            }
            return string.Join("; ", parts);
        }

        public static PageChange Pages(Page oldPage, Page newPage)
        {
            PageChange pc = new PageChange { Old = oldPage, New = newPage, Kind = oldPage == null ? ChangeKind.Added : newPage == null ? ChangeKind.Removed : ChangeKind.Modified };
            if (oldPage == null || newPage == null) return pc;
            if (oldPage.Id != newPage.Id) pc.HeaderChanges.Add(L.T("Page number") + ": " + oldPage.Id + " -> " + newPage.Id);
            string ot = Json.WriteCompact(oldPage.Title.ToJson()), nt = Json.WriteCompact(newPage.Title.ToJson());
            if (ot != nt) pc.HeaderChanges.Add(L.T("Title") + ": " + oldPage.Title.Get(App.Lang) + " -> " + newPage.Title.Get(App.Lang));
            if (oldPage.Type != newPage.Type) pc.HeaderChanges.Add(L.T("Type") + ": " + oldPage.Type + " -> " + newPage.Type);
            if (oldPage.Opt != newPage.Opt) pc.HeaderChanges.Add(L.T("Option") + ": " + (oldPage.Opt == "" ? "-" : oldPage.Opt) + " -> " + (newPage.Opt == "" ? "-" : newPage.Opt));
            Dictionary<string, Entity> olds = new Dictionary<string, Entity>();
            foreach (Entity e in oldPage.Entities) if (e.Id != "" && !olds.ContainsKey(e.Id)) olds[e.Id] = e;
            HashSet<string> matched = new HashSet<string>();
            foreach (Entity n in newPage.Entities)
            {
                Entity o;
                if (n.Id != "" && olds.TryGetValue(n.Id, out o) && o.TypeName == n.TypeName)
                {
                    matched.Add(n.Id);
                    JsonObject jo = o.ToJson(), jn = n.ToJson();
                    if (Json.WriteCompact(jo) != Json.WriteCompact(jn))
                        pc.Changes.Add(new EntityChange { Kind = ChangeKind.Modified, Old = o, New = n, What = Describe(n), Details = Details(jo, jn) });
                }
                else pc.Changes.Add(new EntityChange { Kind = ChangeKind.Added, New = n, What = Describe(n) });
            }
            foreach (Entity o in oldPage.Entities)
                if (!matched.Contains(o.Id))
                    pc.Changes.Add(new EntityChange { Kind = ChangeKind.Removed, Old = o, What = Describe(o) });
            return pc;
        }

        public static ProjectChanges Projects(Project oldP, Project newP)
        {
            ProjectChanges r = new ProjectChanges();
            JsonObject a = oldP.ToJson(), b = newP.ToJson();
            a.Remove("pages"); b.Remove("pages");
            foreach (string k in a.Keys.Concat(b.Keys).Distinct())
            {
                string va = a.Has(k) ? Json.WriteCompact(a[k]) : "-", vb = b.Has(k) ? Json.WriteCompact(b[k]) : "-";
                if (va != vb) r.Project.Add(k + ": " + Value(a[k]) + " -> " + Value(b[k]));
            }
            string ta = Json.WriteCompact(TransJson(oldP)), tb = Json.WriteCompact(TransJson(newP));
            if (ta != tb) r.Project.Add(L.T("Project translations changed"));

            // pages: same number first; pages that got another number are found by their title
            List<Page> leftOld = new List<Page>(oldP.Pages), leftNew = new List<Page>(newP.Pages);
            List<KeyValuePair<Page, Page>> pairs = new List<KeyValuePair<Page, Page>>();
            foreach (Page n in newP.Pages)
            {
                Page o = leftOld.FirstOrDefault(x => string.Equals(x.Id, n.Id, StringComparison.OrdinalIgnoreCase));
                if (o == null) continue;
                pairs.Add(new KeyValuePair<Page, Page>(o, n));
                leftOld.Remove(o);
                leftNew.Remove(n);
            }
            foreach (Page n in leftNew.ToList())
            {
                string title = Json.WriteCompact(n.Title.ToJson());
                Page o = leftOld.FirstOrDefault(x => Json.WriteCompact(x.Title.ToJson()) == title && x.Type == n.Type);
                if (o == null) continue;
                pairs.Add(new KeyValuePair<Page, Page>(o, n));
                leftOld.Remove(o);
                leftNew.Remove(n);
            }
            foreach (Page n in newP.Pages)
            {
                KeyValuePair<Page, Page> pair = pairs.FirstOrDefault(x => x.Value == n);
                PageChange pc = Pages(pair.Key, n);
                if (pc.Kind != ChangeKind.Modified || pc.Changes.Count > 0 || pc.HeaderChanges.Count > 0) r.Pages.Add(pc);
            }
            foreach (Page o in leftOld) r.Pages.Add(Pages(o, null));
            return r;
        }

        private static JsonObject TransJson(Project p)
        {
            JsonObject o = new JsonObject();
            foreach (string k in p.Translations.Keys.OrderBy(x => x, StringComparer.Ordinal)) o[k] = p.Translations[k].ToJson();
            return o;
        }
    }
}
