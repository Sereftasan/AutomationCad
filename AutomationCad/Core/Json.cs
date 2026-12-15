using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AutomationCad.Core
{
    /// <summary>JSON object that keeps the order of its keys (so saved files stay stable and readable).</summary>
    public class JsonObject
    {
        private readonly List<string> keys = new List<string>();
        private readonly Dictionary<string, object> map = new Dictionary<string, object>();

        public IList<string> Keys { get { return keys; } }
        public int Count { get { return keys.Count; } }
        public bool Has(string key) { return map.ContainsKey(key); }

        public object this[string key]
        {
            get { object v; return map.TryGetValue(key, out v) ? v : null; }
            set { if (!map.ContainsKey(key)) keys.Add(key); map[key] = value; }
        }

        public void Remove(string key) { if (map.Remove(key)) keys.Remove(key); }

        public string Str(string key, string def = "")
        {
            object v = this[key];
            if (v == null) return def;
            if (v is string) return (string)v;
            if (v is bool) return (bool)v ? "true" : "false";
            if (v is double) return Json.Num((double)v);
            return def;
        }

        public double Num(string key, double def = 0)
        {
            object v = this[key];
            if (v is double) return (double)v;
            if (v is string)
            {
                double d;
                if (double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            }
            return def;
        }

        public float F(string key, float def = 0) { return (float)Num(key, def); }

        public bool Bool(string key, bool def = false)
        {
            object v = this[key];
            if (v is bool) return (bool)v;
            if (v is string) return string.Equals((string)v, "true", StringComparison.OrdinalIgnoreCase);
            if (v is double) return (double)v != 0;
            return def;
        }

        public JsonObject Obj(string key) { return this[key] as JsonObject; }
        public List<object> Arr(string key) { return this[key] as List<object>; }

        /// <summary>Adds the value only when it differs from the default (keeps files short).</summary>
        public void SetIf(string key, string value) { if (!string.IsNullOrEmpty(value)) this[key] = value; }
        public void SetIf(string key, bool value) { if (value) this[key] = true; }
        public void SetIf(string key, double value, double def) { if (Math.Abs(value - def) > 1e-9) this[key] = value; }
    }

    public class JsonException : Exception
    {
        public JsonException(string message) : base(message) { }
    }

    /// <summary>
    /// Small dependency-free JSON reader/writer.
    /// Values are: JsonObject, List&lt;object&gt;, string, double, bool, null.
    /// The reader tolerates // and /* */ comments and trailing commas (AI output is not always strict).
    /// The writer keeps small objects/arrays on one line so every entity is one line in the file.
    /// </summary>
    public static class Json
    {
        public const int InlineWidth = 150;

        // ---------------------------------------------------------------- parse
        public static object Parse(string text)
        {
            int i = 0;
            if (text.Length > 0 && text[0] == '﻿') i = 1;
            object v = ParseValue(text, ref i);
            SkipWs(text, ref i);
            if (i < text.Length) throw Error(text, i, "Unexpected text after the end of the JSON value");
            return v;
        }

        public static JsonObject ParseObject(string text)
        {
            JsonObject o = Parse(text) as JsonObject;
            if (o == null) throw new JsonException("The JSON root must be an object { ... }");
            return o;
        }

        private static JsonException Error(string s, int pos, string msg)
        {
            int line = 1, col = 1;
            for (int k = 0; k < pos && k < s.Length; k++)
            {
                if (s[k] == '\n') { line++; col = 1; } else col++;
            }
            return new JsonException(msg + " (line " + line + ", column " + col + ")");
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') { i++; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? s.Length : end + 2;
                    continue;
                }
                break;
            }
        }

        private static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw Error(s, i, "Unexpected end of JSON");
            char c = s[i];
            if (c == '{') return ParseObj(s, ref i);
            if (c == '[') return ParseArr(s, ref i);
            if (c == '"') return ParseStr(s, ref i);
            if (c == '-' || (c >= '0' && c <= '9')) return ParseNum(s, ref i);
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            throw Error(s, i, "Unexpected character '" + c + "'");
        }

        private static JsonObject ParseObj(string s, ref int i)
        {
            JsonObject o = new JsonObject();
            i++;
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw Error(s, i, "Missing '}'");
                if (s[i] == '}') { i++; return o; }
                if (s[i] != '"') throw Error(s, i, "Expected a property name in quotes");
                string key = ParseStr(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw Error(s, i, "Expected ':' after property name \"" + key + "\"");
                i++;
                o[key] = ParseValue(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return o; }
                throw Error(s, i, "Expected ',' or '}'");
            }
        }

        private static List<object> ParseArr(string s, ref int i)
        {
            List<object> a = new List<object>();
            i++;
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw Error(s, i, "Missing ']'");
                if (s[i] == ']') { i++; return a; }
                a.Add(ParseValue(s, ref i));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return a; }
                throw Error(s, i, "Expected ',' or ']'");
            }
        }

        private static string ParseStr(string s, ref int i)
        {
            StringBuilder sb = new StringBuilder();
            i++;
            while (true)
            {
                if (i >= s.Length) throw Error(s, i, "Unterminated string");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw Error(s, i, "Unterminated string");
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw Error(s, i, "Bad \\u escape");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
        }

        private static object ParseNum(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            double d;
            if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                throw Error(s, start, "Bad number");
            return d;
        }

        // ---------------------------------------------------------------- write
        public static string Num(double d)
        {
            return Math.Round(d, 4).ToString("0.####", CultureInfo.InvariantCulture);
        }

        public static string Write(object value)
        {
            StringBuilder sb = new StringBuilder();
            WriteValue(sb, value, 0, true);
            sb.Append("\r\n");
            return sb.ToString();
        }

        /// <summary>Single-line form (used for the clipboard and undo snapshots).</summary>
        public static string WriteCompact(object value)
        {
            StringBuilder sb = new StringBuilder();
            WriteInline(sb, value);
            return sb.ToString();
        }

        private static bool IsContainer(object v) { return v is JsonObject || v is List<object>; }

        private static int Depth(object v)
        {
            int d = 0;
            JsonObject o = v as JsonObject;
            if (o != null)
            {
                foreach (string k in o.Keys) d = Math.Max(d, Depth(o[k]));
                return d + 1;
            }
            List<object> a = v as List<object>;
            if (a != null)
            {
                foreach (object x in a) d = Math.Max(d, Depth(x));
                return d + 1;
            }
            return 0;
        }

        private static void WriteValue(StringBuilder sb, object v, int indent, bool root)
        {
            if (!IsContainer(v)) { WriteInline(sb, v); return; }

            if (!root && Depth(v) <= 3)
            {
                StringBuilder one = new StringBuilder();
                WriteInline(one, v);
                if (one.Length <= InlineWidth) { sb.Append(one); return; }
            }

            string pad = new string(' ', (indent + 1) * 2);
            string padEnd = new string(' ', indent * 2);
            JsonObject o = v as JsonObject;
            if (o != null)
            {
                if (o.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\r\n");
                for (int k = 0; k < o.Keys.Count; k++)
                {
                    sb.Append(pad);
                    WriteString(sb, o.Keys[k]);
                    sb.Append(": ");
                    WriteValue(sb, o[o.Keys[k]], indent + 1, false);
                    sb.Append(k < o.Keys.Count - 1 ? ",\r\n" : "\r\n");
                }
                sb.Append(padEnd).Append('}');
                return;
            }
            List<object> a = (List<object>)v;
            if (a.Count == 0) { sb.Append("[]"); return; }
            sb.Append("[\r\n");
            for (int k = 0; k < a.Count; k++)
            {
                sb.Append(pad);
                WriteValue(sb, a[k], indent + 1, false);
                sb.Append(k < a.Count - 1 ? ",\r\n" : "\r\n");
            }
            sb.Append(padEnd).Append(']');
        }

        private static void WriteInline(StringBuilder sb, object v)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is string) { WriteString(sb, (string)v); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is double) { sb.Append(Num((double)v)); return; }
            if (v is float) { sb.Append(Num((float)v)); return; }
            if (v is int) { sb.Append(((int)v).ToString(CultureInfo.InvariantCulture)); return; }
            JsonObject o = v as JsonObject;
            if (o != null)
            {
                sb.Append('{');
                for (int k = 0; k < o.Keys.Count; k++)
                {
                    if (k > 0) sb.Append(", ");
                    WriteString(sb, o.Keys[k]);
                    sb.Append(": ");
                    WriteInline(sb, o[o.Keys[k]]);
                }
                sb.Append('}');
                return;
            }
            List<object> a = v as List<object>;
            if (a != null)
            {
                sb.Append('[');
                for (int k = 0; k < a.Count; k++)
                {
                    if (k > 0) sb.Append(", ");
                    WriteInline(sb, a[k]);
                }
                sb.Append(']');
                return;
            }
            WriteString(sb, Convert.ToString(v, CultureInfo.InvariantCulture));
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
