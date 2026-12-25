using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AutomationCad.Core
{
    public class StockItem
    {
        public string Code = "", Vendor = "", Maker = "", Text = "";
    }

    /// <summary>
    /// The company's stock list: stock code, the maker's part number, maker, description. It is this PC's own file (_data\Stock.csv, not
    /// on GitHub). It comes from the ERP's list, which has only the code and one text: the part number and the maker are read out of it.
    /// </summary>
    public static class Stock
    {
        public static string FilePath { get { return Path.Combine(App.DataRoot, "Stock.csv"); } }
        private static List<StockItem> items;
        private static DateTime read;

        public static List<StockItem> Items
        {
            get
            {
                DateTime now = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
                if (items == null || now != read)
                {
                    read = now;
                    try { items = now == DateTime.MinValue ? new List<StockItem>() : Parse(File.ReadAllText(FilePath, Encoding.UTF8)); }
                    catch (IOException) { items = items ?? new List<StockItem>(); }
                }
                return items;
            }
        }

        public static StockItem Find(string vendor)
        {
            string v = Norm(vendor);
            return v == "" ? null : Items.FirstOrDefault(i => Norm(i.Vendor) == v) ?? Items.FirstOrDefault(i => Norm(i.Code) == v);
        }

        /// <summary>FX5-16EX-ES and FX5-16EX/ES, DILM40(230V,50HZ) and DILM40 (230V 50HZ) are the same number.</summary>
        public static string Norm(string v) { return new string((v ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray()); }

        // ------------------------------------------------------------ reading
        /// <summary>Two columns (code, text; from the ERP or Excel) or the four of the file, with tabs or semicolons.</summary>
        public static List<StockItem> Parse(string text)
        {
            List<StockItem> list = new List<StockItem>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in (text ?? "").TrimStart('\uFEFF').Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Trim() == "") continue;
                List<string> c = Cells(line, line.IndexOf('\t') >= 0 ? '\t' : ';');
                if (c.Count < 2) continue;
                string code = c[0].Trim(), last = Clean(c[c.Count - 1]);
                if (code == "" || last == "" || last == "NULL" || Norm(code) == "KODU" || Norm(code) == "STOCKCODE" || Norm(code) == "STOKKODU" || !seen.Add(code)) continue;
                StockItem i;
                if (c.Count >= 4) i = new StockItem { Code = code, Vendor = c[1].Trim(), Maker = c[2].Trim(), Text = Clean(c[3]) };
                else { i = Split(last); i.Code = code; }
                list.Add(i);
            }
            return list;
        }

        private static string Clean(string s) { return Regex.Replace(s ?? "", @"\s+", " ").Trim(); }

        private static List<string> Cells(string line, char sep)
        {
            List<string> l = new List<string>();
            StringBuilder b = new StringBuilder();
            // quotes only where the whole cell stands in them: 15" is a size
            bool inside = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (inside)
                {
                    if (ch != '"') b.Append(ch);
                    else if (i + 1 < line.Length && line[i + 1] == '"') { b.Append('"'); i++; }
                    else inside = false;
                }
                else if (ch == '"' && b.Length == 0 && line.IndexOf('"', i + 1) > 0 && sep == ';') inside = true;
                else if (ch == sep) { l.Add(b.ToString()); b.Clear(); }
                else b.Append(ch);
            }
            l.Add(b.ToString());
            return l;
        }

        private static readonly string[] Makers = { "Mitsubishi", "Omron", "Siemens", "Schneider", "Telemecanique", "Merlin Gerin", "Moeller", "Weidm\u00fcller", "Klemsan", "Sick", "Leuze", "Pilz", "Reer", "Schrack", "Crouzet", "Balluff", "Elgo", "Igus", "Emas", "Hertz", "HSD", "Hiteco",
            "Teknomotor", "Meanwell", "Keyence", "Festo", "Banner", "Zebra", "Toshiba", "Nexcom", "Pfannenberg", "Elimko", "Enda", "Bussmann", "Datalogic", "ESD", "Harting", "Hirshmann", "Dell", "Heidenhain", "Esit", "Bah\u00e7\u0131van", "Liming", "Sumitomo", "Camozzi", "Advantech", "ABB", "Eaton", "Gamak", "Watt" };
        // whose numbers begin so, where the text does not say it
        private static readonly string[][] Begins =
        {
            new[] { "Mitsubishi", @"^(FX\d[A-Z]|FX5-|FR-[A-Z]|MR-|HG[- ]|HF-|HF\d|MDS-|FCU|FCA|GT\d|GS2|GOT|Q1[27]\d|Q\d\d[A-Z]|Q\dB|QJ|QY|QX|QD|LD7|LX4|LY4|L\d+P|L02|RD7|RD6|RX4|RY4|R04|R6|AL2|CNV2|CNP|CNU|MM-GKR|TM-R|OSA|FFR-)" },
            new[] { "Eaton Moeller", @"^(DIL|PKZ|M22-|BZMB|CLS6|NHI)" },
            new[] { "Schneider", @"^(LC1|LP1|LA1|LAD|GV2|XB[456]|EZ[AC]|ZB|XCM|ZC|XBT|TWD|LE1|DF\d|ATV|XVG)" },
            new[] { "Omron", @"^(R88|R7[ADM]|CJ|CS1|CP1|CPM|C200|NS\d|NT\d|E2[AE]|E3|D4|G3|G7|P7S|S8|SG[DM]|3G3|CIMR|JEPMC|XW2|H3DE|A16)" },
            new[] { "Sick", @"^(C40|C20|C4C|UE4|FX3-|S30|S32|WT|RZ|IM[EN]?\d|IME|DOL|STE|IN40|i10|iE10|MICS|SX0|BEF|RE13)" },
            new[] { "Pepperl+Fuchs", @"^(NBB|NBN|V[13]1?-[WG]|OBT|ML100|RJ21|V1-G)" },
            new[] { "Elgo", @"^(EMIX|LMIX|EMAX|EMAB|IZ1|Z17)" },
            new[] { "Pilz", @"^(PNOZ|PSEN)" },
            new[] { "Reer", @"^EOS" },
            new[] { "Pfannenberg", @"^PFA? \d" },
            new[] { "Schrack", @"^(RT|RX|PT) ?\d{5}" },
        };
        // what looks like a part number but is a size, a voltage, a power, a length
        private static readonly Regex Unit = new Regex(@"^(\d+[.,]?\d*\*?)*\d*[.,]?\d*(V|VDC|VAC|VA|KVA|KW|W|A|MM|MM2|CM|M|RPM|HZ|NM|D/D|KA|MA|NA|NK|NA/NK|NA-NK|NA-1NK|NC|NO|G|C|TC|GB|MB|P|PIN|PINLI|INC|K|OHM|HP|N|PCS|LI|LU|L\u0130|AD|DI|DO|KTP|BAR|SN|DK|X\d.*)$", RegexOptions.CultureInvariant);
        private static readonly Regex Token = new Regex(@"[A-Za-z0-9](?:[A-Za-z0-9\-/.+_]|,(?=\d)){3,}(\([^()]{2,14}\))?", RegexOptions.CultureInvariant);

        private static bool IsNumber(string t, bool alone)
        {
            if (Regex.IsMatch(t, @"\p{Ll}{4,}|\p{Lu}\p{Ll}{2,}\.")) return false;
            string u = t.Trim().ToUpperInvariant();
            if (Regex.IsMatch(u, @"^((\d+([.,]\d+)?(VDC|VAC|V|A|KW|MM|NC|NO|NA|NK)|[A-Z]-\d+V)[/\-]?)+A?$")) return false;
            if (alone && Regex.IsMatch(u, @"^[A-Z]{2,4}-[A-Z]{3,}(-[A-Z]+)*$")) return true;
            if (Regex.IsMatch(u, @"^\d+([.,]\d+)?-\d+([.,]\d+)?A$")) return false;
            if (u.Length < 4 || !u.Any(char.IsDigit) || Unit.IsMatch(u)) return false;
            if (Regex.IsMatch(u, @"^(B\d\d?|IP\d+|PG\d.*|M\d+([*X].*)?|RAL.*|CAT.?\d.*|USB.*|RS-?\d+.*|RJ-?\d+|IE\d|V\d|\d+M|\d+[.,]\d+|\d+[*X]\d+.*|\d+-\d+[A-Z]?|\d+(/\d+)+([A-Z.]*)|\d+[GI]/\d+.*|\d+-?PIN.*|\d+KW-.*|VAC-.*|\d+VAC/.*)$")) return false;
            int digits = u.Count(char.IsDigit), letters = u.Count(char.IsLetter);
            if (letters == 0) return alone && digits >= 5;
            if (alone && digits >= 1 && u.Length >= 5) return true;
            return digits >= 2 || digits >= 1 && u.IndexOf('-') > 0;
        }

        /// <summary>The maker's number and the maker out of one text: "Kontakt\u00f6r 40A 230VAC (DILM40(230V,50HZ))".</summary>
        public static StockItem Split(string text)
        {
            StockItem i = new StockItem { Text = text };
            foreach (string m in Makers) if (Regex.IsMatch(text, @"(?<!\p{L})" + Regex.Escape(m) + @"(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) { i.Maker = m == "Telemecanique" || m == "Merlin Gerin" ? "Schneider" : m == "Moeller" ? "Eaton Moeller" : m; break; }
            // what stands in brackets first (brackets in it included; a cut text has no closing one)
            List<string> groups = new List<string>();
            int depth = 0, from = 0;
            for (int k = 0; k < text.Length; k++)
            {
                if (text[k] == '(' && depth++ == 0) from = k + 1;
                else if (text[k] == ')' && depth > 0 && --depth == 0) groups.Add(text.Substring(from, k - from));
            }
            if (depth > 0) groups.Add(text.Substring(from));
            foreach (string g0 in Enumerable.Reverse(groups))
            {
                string g = g0;
                foreach (string m in Makers) g = Regex.Replace(g, @"(?<!\p{L})" + Regex.Escape(m) + @"(?!\p{L})", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                g = Regex.Replace(g, @"[/ ]*(?<![\p{L}\d])\p{Lu}?\p{Ll}{4,}(?!\d)[/ ]*", " ");
                g = Regex.Replace(Regex.Replace(g, @" \d+ ?V( ?[AD]C)?$", ""), " +", " ").Trim(' ', '/', '-', ',');
                if (g.Length > 34 || g.Count(ch => ch == ' ') > 5 || !IsNumber(g.Replace(" ", ""), true)) continue;
                i.Vendor = g;
                break;
            }
            if (i.Vendor == "")
            {
                // numbers written with spaces
                Match spaced = Regex.Match(text, @"(?<![\p{L}\d])((RT|RX|PT) ?\d{5,6}[A-Z]?(\+PTML\d+)?|EOS4 \d{3,4} ?A|RZT1 \w+ \w+|84 ?873 ?\d+\w*|PSEN \w+[.-][\w-]+|\d{6} PYK)(?![\p{L}\d])", RegexOptions.CultureInvariant);
                if (spaced.Success) i.Vendor = spaced.Value;
            }
            if (i.Vendor == "")
            {
                string rest = text;
                foreach (Match t in Token.Matches(rest))
                {
                    string v = t.Value.Trim('-', '/', '.', '+', '_');
                    if (v.EndsWith(")", StringComparison.Ordinal) && !Regex.IsMatch(v, @"\(\d")) v = v.Substring(0, v.IndexOf('('));
                    if (!IsNumber(v, false) || !Regex.IsMatch(v, "[A-Z]")) continue;
                    if (v.IndexOf('-') < 0 && v.IndexOf('/') < 0 && v.Length < 6) continue;
                    v = Regex.Replace(v, @"/\d+[.,]\d+kW$", "");
                    if (v.Length > i.Vendor.Length) i.Vendor = v;
                }
            }
            if (i.Maker == "" && i.Vendor != "") foreach (string[] b in Begins) if (Regex.IsMatch(i.Vendor, b[1], RegexOptions.CultureInvariant)) { i.Maker = b[0]; break; }
            return i;
        }

        // ------------------------------------------------------------ keeping
        private static string Cell(string s) { s = (s ?? "").Replace("\r", "").Replace("\n", " "); return s.IndexOfAny(new[] { ';', '"' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s; }

        public static string ToCsv(IEnumerable<StockItem> list)
        {
            StringBuilder b = new StringBuilder("Stock code;Vendor code;Maker;Description\r\n");
            foreach (StockItem i in list) b.Append(Cell(i.Code)).Append(';').Append(Cell(i.Vendor)).Append(';').Append(Cell(i.Maker)).Append(';').Append(Cell(i.Text)).Append("\r\n");
            return b.ToString();
        }

        /// <summary>Takes a list in: known codes get the new text, a part number corrected by hand stays. Returns new and changed ones.</summary>
        public static KeyValuePair<int, int> Merge(List<StockItem> more)
        {
            List<StockItem> all = Items.ToList();
            Dictionary<string, StockItem> by = all.ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);
            int added = 0, changed = 0;
            foreach (StockItem n in more)
            {
                StockItem o;
                if (!by.TryGetValue(n.Code, out o)) { all.Add(n); by[n.Code] = n; added++; continue; }
                if (o.Text == n.Text && (n.Vendor == "" || o.Vendor != "")) continue;
                o.Text = n.Text;
                if (o.Vendor == "") o.Vendor = n.Vendor;
                if (o.Maker == "") o.Maker = n.Maker;
                changed++;
            }
            Save(all);
            return new KeyValuePair<int, int>(added, changed);
        }

        public static void Save(List<StockItem> all)
        {
            Directory.CreateDirectory(App.DataRoot);
            if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".bak", true);
            File.WriteAllText(FilePath, ToCsv(all), new UTF8Encoding(true));
            items = null;
        }
    }
}
