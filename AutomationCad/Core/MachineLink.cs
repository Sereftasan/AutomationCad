using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AutomationCad.Core
{
    /// <summary>An input or output of the machine as its other parts have it: the PLC program, the HMI and the I/O plan.</summary>
    public class MachineSignal
    {
        public int Plc = 1;
        public string Address = "", Label = "", Comment = "";
        public string HmiDevice = "", HmiWire = "", HmiText = "";
        public string PlanDevice = "", PlanKind = "", Alarm = "";
        public Dictionary<string, string> PlanTexts = new Dictionary<string, string>();
        public string Key { get { return Plc + "|" + Address; } }

        /// <summary>The device's name as the plan, else the HMI has it.</summary>
        public string Device { get { return PlanDevice != "" ? PlanDevice : HmiDevice; } }

        /// <summary>The function text in a language: the plan's, else the HMI's (English), else "".</summary>
        public string Text(string lang)
        {
            string s;
            if (PlanTexts.TryGetValue(lang, out s) && s != "") return s;
            return lang == "en" ? HmiText : "";
        }

        /// <summary>The label's words: IN_GirisKonv_Sikma6_Geride -> Giris Konv Sikma 6 Geride.</summary>
        public string LabelText
        {
            get
            {
                string s = System.Text.RegularExpressions.Regex.Replace(Label, "^(IN|OUT|I|O|X|Y)_", "");
                s = System.Text.RegularExpressions.Regex.Replace(s, "(?<=[a-zçğıöşü])(?=[A-ZÇĞİÖŞÜ0-9])", " ");
                return s.Replace('_', ' ').Trim();
            }
        }
    }

    /// <summary>
    /// The machine a drawing belongs to, written by the Automation Suite at every sync into this user's
    /// AppData\Local\Kaban\Machines (one file for each machine: its parts and its inputs and outputs). The drawing's own
    /// folder is not touched by it. The format is in the suite's SuiteFormat.md, "The machine file for the other programs".
    /// </summary>
    public class MachineLink
    {
        public string Name = "", File = "", Suite = "", Synced = "", HmiModule = "";
        public readonly List<string> Drawings = new List<string>();
        public readonly List<MachineSignal> Signals = new List<MachineSignal>();
        /// <summary>First addresses and PLC numbers of cards set by hand in the suite: page|kind.</summary>
        public readonly Dictionary<string, KeyValuePair<int, string>> Cards = new Dictionary<string, KeyValuePair<int, string>>(StringComparer.OrdinalIgnoreCase);
        private DateTime read;
        private string source = "";

        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kaban", "Machines"); } }

        public MachineSignal Signal(int plc, string address) { return Signals.FirstOrDefault(s => s.Plc == plc && s.Address == address); }

        /// <summary>True when the suite has written the file again since it was read.</summary>
        public bool Stale { get { try { return !System.IO.File.Exists(source) || System.IO.File.GetLastWriteTimeUtc(source) != read; } catch (Exception) { return false; } } }

        /// <summary>The machine of a drawing's folder, null when no machine of the suite has it.</summary>
        public static MachineLink Of(string projectFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(projectFolder) || !Directory.Exists(Folder)) return null;
                string mine = Clean(projectFolder);
                MachineLink best = null;
                foreach (string f in Directory.GetFiles(Folder, "*.json"))
                {
                    MachineLink m;
                    try { m = Load(f); } catch (Exception) { continue; }        // half written: the next look reads it
                    if (!m.Drawings.Any(d => string.Equals(Clean(d), mine, StringComparison.OrdinalIgnoreCase))) continue;
                    if (best == null || m.read > best.read) best = m;           // a copy of a machine may have the same drawing
                }
                return best;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Every machine that has this drawing and can be changed (its folder and the suite are there).</summary>
        public static List<MachineLink> AllOf(string projectFolder)
        {
            List<MachineLink> r = new List<MachineLink>();
            try
            {
                if (string.IsNullOrEmpty(projectFolder) || !Directory.Exists(Folder)) return r;
                string mine = Clean(projectFolder);
                foreach (string f in Directory.GetFiles(Folder, "*.json"))
                    try
                    {
                        MachineLink m = Load(f);
                        if (m.Drawings.Any(d => string.Equals(Clean(d), mine, StringComparison.OrdinalIgnoreCase)) && System.IO.File.Exists(m.File) && System.IO.File.Exists(m.Suite)) r.Add(m);
                    }
                    catch (Exception) { }
            }
            catch (Exception) { }
            return r;
        }

        /// <summary>Asks the suite to use the drawing in the folder now instead of the one in the folder old. The suite changes its own
        /// machine.json: the open one at once, else one started for it without a window.</summary>
        public bool Follow(string old, string now)
        {
            try
            {
                string args = "\"" + Path.GetDirectoryName(File) + "\" --drawing \"" + Clean(old) + "\" \"" + Clean(now) + "\"";
                using (Process p = Process.Start(new ProcessStartInfo(Suite, args) { UseShellExecute = false }))
                    return p.WaitForExit(10000) && p.ExitCode == 0;
            }
            catch (Exception) { return false; }
        }

        private static string Clean(string folder)
        {
            try { return Path.GetFullPath(folder).TrimEnd('\\', '/'); } catch (Exception) { return folder.TrimEnd('\\', '/'); }
        }

        public static MachineLink Load(string file)
        {
            MachineLink m = new MachineLink { source = file, read = System.IO.File.GetLastWriteTimeUtc(file) };
            JsonObject o = Json.ParseObject(System.IO.File.ReadAllText(file, Encoding.UTF8));
            m.Name = o.Str("name"); m.File = o.Str("machine"); m.Suite = o.Str("suite"); m.Synced = o.Str("synced"); m.HmiModule = o.Str("hmi");
            m.Drawings.AddRange((o.Arr("drawings") ?? new List<object>()).OfType<string>());
            foreach (JsonObject c in (o.Arr("cards") ?? new List<object>()).OfType<JsonObject>())
                m.Cards[c.Str("page") + "|" + c.Str("kind")] = new KeyValuePair<int, string>((int)c.Num("plc", 1), c.Str("start"));
            foreach (JsonObject s in (o.Arr("signals") ?? new List<object>()).OfType<JsonObject>())
            {
                MachineSignal g = new MachineSignal
                {
                    Plc = (int)s.Num("plc", 1), Address = s.Str("address"), Label = s.Str("label"), Comment = s.Str("comment"), HmiDevice = s.Str("hmiDevice"),
                    HmiWire = s.Str("hmiWire"), HmiText = s.Str("hmiText"), PlanDevice = s.Str("planDevice"), PlanKind = s.Str("planKind"), Alarm = s.Str("alarm")
                };
                JsonObject t = s.Obj("planText");
                if (t != null) foreach (string k in t.Keys) g.PlanTexts[k] = t.Str(k);
                m.Signals.Add(g);
            }
            return m;
        }

        /// <summary>Opens the machine in the Automation Suite, at a signal when given (the open suite shows it).</summary>
        public void ShowInSuite(int plc = 0, string address = "")
        {
            if (Suite == "" || !System.IO.File.Exists(Suite)) throw new FileNotFoundException(L.T("The Automation Suite was not found:") + " " + Suite);
            string args = "\"" + Path.GetDirectoryName(File) + "\"" + (address == "" ? "" : " --signal " + address + "@" + plc);
            Process.Start(new ProcessStartInfo(Suite, args) { UseShellExecute = true });
        }
    }
}
