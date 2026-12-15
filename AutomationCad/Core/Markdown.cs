using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AutomationCad.Core
{
    /// <summary>Small Markdown to HTML converter for the manual: headings, paragraphs, lists, tables, **bold** and `code`.</summary>
    public static class Markdown
    {
        public class Heading
        {
            public int Level;
            public string Text = "", Id = "";
        }

        private static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*", RegexOptions.Compiled);
        private static readonly Regex Code = new Regex("`([^`]+)`", RegexOptions.Compiled);
        private static readonly Regex Numbered = new Regex(@"^\d+\.\s+", RegexOptions.Compiled);

        private static string Inline(string text)
        {
            string s = WebUtility.HtmlEncode(text);
            s = Code.Replace(s, "<code>$1</code>");
            return Bold.Replace(s, "<b>$1</b>");
        }

        /// <summary>Plain text of a heading (without the Markdown marks).</summary>
        private static string Plain(string text) { return text.Replace("**", "").Replace("`", "").Trim(); }

        public static string ToHtml(string markdown, List<Heading> headings)
        {
            StringBuilder sb = new StringBuilder();
            string[] lines = (markdown ?? "").Replace("\r", "").Split('\n');
            string list = null;                 // "ul" / "ol" while a list is open
            bool table = false, paragraph = false;
            Action close = delegate
            {
                if (list != null) { sb.Append("</").Append(list).Append(">\n"); list = null; }
                if (table) { sb.Append("</table>\n"); table = false; }
                if (paragraph) { sb.Append("</p>\n"); paragraph = false; }
            };
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd();
                string t = line.TrimStart();
                if (t == "") { close(); continue; }
                if (t.StartsWith("#"))
                {
                    close();
                    int level = 0;
                    while (level < t.Length && t[level] == '#') level++;
                    string text = t.Substring(level).Trim();
                    string id = "h" + (headings != null ? headings.Count : i);
                    if (headings != null) headings.Add(new Heading { Level = level, Text = Plain(text), Id = id });
                    sb.Append("<h").Append(level).Append(" id=\"").Append(id).Append("\">").Append(Inline(text)).Append("</h").Append(level).Append(">\n");
                    continue;
                }
                if (t.StartsWith("|"))
                {
                    string[] cells = t.Trim('|').Split('|');
                    if (Regex.IsMatch(t, @"^\|[\s:\-|]+\|?$")) continue;         // the |---|---| line
                    if (!table) { close(); sb.Append("<table>\n"); table = true; }
                    bool head = i + 1 < lines.Length && Regex.IsMatch(lines[i + 1].Trim(), @"^\|[\s:\-|]+\|?$");
                    sb.Append("<tr>");
                    foreach (string c in cells) sb.Append(head ? "<th>" : "<td>").Append(Inline(c.Trim())).Append(head ? "</th>" : "</td>");
                    sb.Append("</tr>\n");
                    continue;
                }
                bool bullet = t.StartsWith("- ") || t.StartsWith("* ");
                Match num = Numbered.Match(t);
                if (bullet || num.Success)
                {
                    string kind = bullet ? "ul" : "ol";
                    if (list != kind) { close(); sb.Append("<").Append(kind).Append(">\n"); list = kind; }
                    sb.Append("<li>").Append(Inline(bullet ? t.Substring(2) : t.Substring(num.Length))).Append("</li>\n");
                    continue;
                }
                if (list != null || table) close();
                if (!paragraph) { sb.Append("<p>"); paragraph = true; } else sb.Append(' ');
                sb.Append(Inline(t));
            }
            close();
            return sb.ToString();
        }

        /// <summary>A complete page for the manual window (dark = the colours of the dark theme).</summary>
        public static string ToPage(string markdown, List<Heading> headings, bool dark = false)
        {
            string text = dark ? "#e8e8e4" : "#1f1f24", back = dark ? "#1f201e" : "#ffffff", accent = dark ? "#3ccf9a" : "#0b7a5b",
                   line = dark ? "#363833" : "#e3e3de", soft = dark ? "#272926" : "#f6f6f3";
            return "<!DOCTYPE html><html><head><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\"><meta charset=\"utf-8\"><style>" +
                "body{font-family:'Segoe UI',Arial,sans-serif;font-size:10.5pt;color:" + text + ";background:" + back + ";margin:18px 26px 40px 26px;line-height:1.5}" +
                "h1{font-size:19pt;font-weight:600;margin:4px 0 12px 0}" +
                "h2{font-size:14pt;font-weight:600;color:" + accent + ";margin:26px 0 8px 0;padding-bottom:4px;border-bottom:1px solid " + line + "}" +
                "h3{font-size:11.5pt;font-weight:600;margin:18px 0 6px 0}" +
                "p{margin:6px 0}li{margin:3px 0}ul,ol{margin:6px 0 6px 4px;padding-left:22px}a{color:" + accent + "}" +
                "code{font-family:Consolas,monospace;font-size:10pt;background:" + soft + ";padding:1px 4px;border:1px solid " + line + "}" +
                "table{border-collapse:collapse;margin:8px 0}th,td{border:1px solid " + line + ";padding:4px 10px;text-align:left;vertical-align:top}th{background:" + soft + "}" +
                "</style></head><body>" + ToHtml(markdown, headings) + "</body></html>";
        }
    }
}
