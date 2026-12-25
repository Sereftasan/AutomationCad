using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// The colour of the core at a connection point (an encoder's or a sensor's own cable). Files keep the code of IEC 60757 (BN, WH,
    /// GNYE), the drawing shows the word in its language. What is no colour (SHIELD, 1) stays as it is typed.
    /// </summary>
    public class WireColor
    {
        public string Code, En, Tr, De;
        public Color Show, Second;

        private static WireColor C(string code, string en, string tr, string de, int rgb) { return new WireColor { Code = code, En = en, Tr = tr, De = de, Show = Color.FromArgb(255, Color.FromArgb(rgb)) }; }

        public static readonly List<WireColor> All = new List<WireColor>
        {
            C("BN", "BROWN", "KAHVERENGİ", "BRAUN", 0x8B5A2B), C("WH", "WHITE", "BEYAZ", "WEISS", 0xFFFFFF), C("BU", "BLUE", "MAVİ", "BLAU", 0x1E6FD9),
            C("BK", "BLACK", "SİYAH", "SCHWARZ", 0x202020), C("GN", "GREEN", "YEŞİL", "GRÜN", 0x2E9E44), C("YE", "YELLOW", "SARI", "GELB", 0xF5D000),
            C("GY", "GREY", "GRİ", "GRAU", 0x8C8C8C), C("PK", "PINK", "PEMBE", "ROSA", 0xF08CB4), C("RD", "RED", "KIRMIZI", "ROT", 0xD93025),
            C("OG", "ORANGE", "TURUNCU", "ORANGE", 0xF28C28), C("VT", "PURPLE", "MOR", "VIOLETT", 0x8E44AD), C("GNYE", "GREEN-YELLOW", "SARI-YEŞİL", "GRÜN-GELB", 0x2E9E44)
        };

        static WireColor() { All[All.Count - 1].Second = Color.FromArgb(0xF5, 0xD0, 0x00); }

        private static readonly Dictionary<string, string> Also = new Dictionary<string, string>
        {
            { "GRAY", "GY" }, { "VIOLET", "VT" }, { "LILA", "VT" }, { "KAHVE", "BN" }, { "BR", "BN" }, { "YELLOW-GREEN", "GNYE" }, { "YESIL-SARI", "GNYE" }, { "SCHUTZLEITER", "GNYE" }, { "ERD", "" }
        };

        /// <summary>Without dots and accents, so YESIL, Yeşil and YEŞİL are one word.</summary>
        private static string Plain(string s)
        {
            s = (s ?? "").Trim().Replace('ı', 'i').Replace('İ', 'I').ToUpperInvariant();
            foreach (string p in new[] { "İI", "ŞS", "ĞG", "ÜU", "ÖO", "ÇC", "ßS" }) s = s.Replace(p[0], p[1]);
            return s.Replace(" / ", "-").Replace("/", "-").Replace(" - ", "-");
        }

        /// <summary>The colour that is meant by a code or a word of any of the languages; null when it is none.</summary>
        public static WireColor Find(string text)
        {
            string p = Plain(text), code;
            if (p == "") return null;
            WireColor c = All.FirstOrDefault(x => x.Code == p || Plain(x.En) == p || Plain(x.Tr) == p || Plain(x.De) == p);
            if (c == null && Also.TryGetValue(p, out code)) c = All.FirstOrDefault(x => x.Code == code);
            return c;
        }

        /// <summary>How it is kept in the file.</summary>
        public static string Keep(string typed) { WireColor c = Find(typed); return c != null ? c.Code : (typed ?? "").Trim(); }

        public string Word(string lang) { return lang == "tr" ? Tr : lang == "de" ? De : En; }

        /// <summary>How it is written on the drawing.</summary>
        public static string Text(string kept, string lang) { WireColor c = Find(kept); return c != null ? c.Word(lang) : kept ?? ""; }

        /// <summary>The words of a code in a table: BN = BROWN, BN-WH = BROWN-WHITE (a core with two colours). Null: it is no colour code.</summary>
        public static string Shown(string code, string lang)
        {
            if (string.IsNullOrEmpty(code) || code.Length > 9) return null;
            List<WireColor> c = code.Split('-').Select(x => All.FirstOrDefault(k => k.Code == x)).ToList();
            return c.Count > 2 || c.Contains(null) ? null : string.Join("-", c.Select(k => k.Word(lang)));
        }

        /// <summary>A table's word as it is kept: Kahve-Beyaz = BN-WH. What is no colour's name stays.</summary>
        public static string KeepWord(string typed)
        {
            string t = (typed ?? "").Trim();
            if (t.Length < 3) return t;
            WireColor one = Find(t);
            if (one != null) return one.Code;
            List<WireColor> c = t.Replace(" ", "").Split('-', '/').Select(x => x.Length < 2 ? null : Find(x)).ToList();
            return c.Count != 2 || c.Contains(null) ? t : c[0].Code + "-" + c[1].Code;
        }

        /// <summary>A small piece of core in the colour, for lists and menus.</summary>
        public void Paint(Graphics g, Rectangle r)
        {
            using (SolidBrush b = new SolidBrush(Show)) g.FillRectangle(b, r);
            if (!Second.IsEmpty) using (SolidBrush b = new SolidBrush(Second)) g.FillRectangle(b, r.X, r.Y + r.Height / 3, r.Width, r.Height / 3);
            using (Pen p = new Pen(Color.FromArgb(120, 128, 128, 128))) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        public Image Picture(int size)
        {
            Bitmap b = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(b)) Paint(g, new Rectangle(1, size / 4, size - 2, size / 2));
            return b;
        }
    }
}
