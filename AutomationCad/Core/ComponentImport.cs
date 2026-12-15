using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AutomationCad.Core
{
    /// <summary>
    /// Adds parts to the component database from a file: the program's own JSON ({"components":[...]}) or a table with a
    /// header line (CSV with ; , or tab). Existing parts are never overwritten; only their empty fields are filled.
    /// Header names (any letter case): partNo / part no / type, manufacturer / supplier, category / group,
    /// description or description_xx / xx (language code), specs, symbol, stockNo.
    /// </summary>
    public static class ComponentImport
    {
        public class Result
        {
            public int Total, Added, Completed;
        }

        public static Result FromFile(Library lib, string file)
        {
            string text = File.ReadAllText(file, Encoding.UTF8);
            string trimmed = text.TrimStart('﻿', ' ', '\r', '\n', '\t');
            List<Component> list = trimmed.StartsWith("{") || trimmed.StartsWith("[") ? FromJson(trimmed) : FromTable(trimmed);
            return Merge(lib, list);
        }

        public static List<Component> FromJson(string text)
        {
            object root = Json.Parse(text);
            List<object> arr = root as List<object>;
            JsonObject o = root as JsonObject;
            if (arr == null && o != null) arr = o.Arr("components");
            if (arr == null) throw new FormatException("No \"components\" list in the file.");
            return arr.OfType<JsonObject>().Select(Component.FromJson).Where(c => c.PartNo.Trim() != "").ToList();
        }

        /// <summary>Splits one line of a table; quotes may enclose a field that contains the separator.</summary>
        public static List<string> SplitLine(string line, char sep)
        {
            List<string> cells = new List<string>();
            StringBuilder sb = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else sb.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == sep) { cells.Add(sb.ToString().Trim()); sb.Length = 0; }
                else sb.Append(c);
            }
            cells.Add(sb.ToString().Trim());
            return cells;
        }

        public static List<Component> FromTable(string text)
        {
            string[] lines = text.Replace("\r", "").Split('\n').Where(l => l.Trim() != "").ToArray();
            if (lines.Length < 2) throw new FormatException("The table needs a header line and at least one part.");
            char sep = new[] { ';', '\t', ',' }.OrderByDescending(c => lines[0].Count(x => x == c)).First();
            List<string> heads = SplitLine(lines[0], sep).Select(h => h.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace(".", "")).ToList();
            Func<string[], int> col = names => heads.FindIndex(h => names.Contains(h));
            int part = col(new[] { "partno", "partnumber", "type", "parçano", "parcano", "tip", "tipi" });
            if (part < 0) throw new FormatException("No part number column (header: partNo).");
            int maker = col(new[] { "manufacturer", "supplier", "üretici", "uretici", "marka" });
            int cat = col(new[] { "category", "group", "kategori", "grup" });
            int specs = col(new[] { "specs", "remarks", "not", "özellik", "ozellik" });
            int symbol = col(new[] { "symbol", "symbolid", "sembol" });
            int stock = col(new[] { "stockno", "stock", "stokno", "stokkodu" });
            // description columns: "description" (English), "description(tr)", "descriptiontr", or just a language code
            Dictionary<int, string> desc = new Dictionary<int, string>();
            for (int i = 0; i < heads.Count; i++)
            {
                string h = heads[i].Replace("(", "").Replace(")", "");
                if (h == "description" || h == "açıklama" || h == "aciklama") desc[i] = h == "description" ? "en" : "tr";
                else if (h.StartsWith("description") && h.Length == 13) desc[i] = h.Substring(11);
                else if (h.Length == 2 && h != "no") desc[i] = h;
            }
            List<Component> list = new List<Component>();
            foreach (string line in lines.Skip(1))
            {
                List<string> c = SplitLine(line, sep);
                Func<int, string> at = i => i >= 0 && i < c.Count ? c[i] : "";
                if (at(part) == "") continue;
                Component comp = new Component { PartNo = at(part), Manufacturer = at(maker), Category = at(cat), Specs = at(specs), Symbol = at(symbol) };
                if (at(stock) != "") comp.Specs = (comp.Specs != "" ? comp.Specs + ", " : "") + "Stock no " + at(stock);
                foreach (KeyValuePair<int, string> d in desc) if (at(d.Key) != "") comp.Description.Set(d.Value, at(d.Key));
                list.Add(comp);
            }
            return list;
        }

        public static Result Merge(Library lib, List<Component> list)
        {
            Result r = new Result { Total = list.Count };
            foreach (Component c in list)
            {
                Component have = lib.FindComponent(c.PartNo.Trim());
                if (have == null)
                {
                    c.PartNo = c.PartNo.Trim();
                    lib.Components.Add(c);
                    r.Added++;
                    continue;
                }
                bool changed = false;
                if (have.Manufacturer == "" && c.Manufacturer != "") { have.Manufacturer = c.Manufacturer; changed = true; }
                if (have.Category == "" && c.Category != "") { have.Category = c.Category; changed = true; }
                if (have.Specs == "" && c.Specs != "") { have.Specs = c.Specs; changed = true; }
                if (have.Symbol == "" && c.Symbol != "") { have.Symbol = c.Symbol; changed = true; }
                foreach (KeyValuePair<string, string> d in c.Description.Map)
                    if (d.Value != "" && have.Description.GetExact(d.Key) == "") { have.Description.Set(d.Key, d.Value); changed = true; }
                if (changed) r.Completed++;
            }
            return r;
        }
    }
}
