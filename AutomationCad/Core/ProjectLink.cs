using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AutomationCad.Core
{
    /// <summary>
    /// The file in a project's folder that opens the project from the Explorer: "FA 2020.acproj". It opens the folder
    /// it lies in and holds no path, so a folder that is moved, copied or renamed still opens its own drawing.
    /// </summary>
    public static class ProjectLink
    {
        public const string Ext = ".acproj";
        private const string Kind = "AutomationCad.Project";

        public static bool Is(string file) { return string.Equals(Path.GetExtension(file), Ext, StringComparison.OrdinalIgnoreCase); }

        public static string SafeName(string name) { return string.Concat((name ?? "").Split(Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToArray())).Trim().TrimEnd('.'); }

        /// <summary>
        /// Puts the file there when the project has none, and gives it the project's new name when that was changed. One the user
        /// named himself is left alone. A folder that cannot be written has no such file; the project opens all the same.
        /// </summary>
        public static void Ensure(Project p)
        {
            try
            {
                string name = SafeName(p.Name);
                if (name == "") name = SafeName(Path.GetFileName(p.Folder.TrimEnd('\\', '/')));
                if (name == "") return;
                string want = Path.Combine(p.Folder, name + Ext);
                string[] have = Directory.GetFiles(p.Folder, "*" + Ext).Where(Is).ToArray();
                if (File.Exists(want) || have.Length > 1) return;
                if (have.Length == 1)
                {
                    string made = "";
                    try { made = Json.ParseObject(File.ReadAllText(have[0])).Str("name"); } catch (Exception) { }
                    if (!string.Equals(made, Path.GetFileNameWithoutExtension(have[0]), StringComparison.OrdinalIgnoreCase)) return;
                }
                JsonObject o = new JsonObject();
                if (have.Length == 1) try { o = Json.ParseObject(File.ReadAllText(have[0])); } catch (Exception) { }     // where it came from stays
                o["program"] = "AutomationCad";
                o["name"] = name;
                o["about"] = "Double-click opens the AutomationCad project in this folder.";
                App.WriteText(want, Json.Write(o));
                if (have.Length == 1) File.Delete(have[0]);
            }
            catch (Exception) { }
        }

        /// <summary>Notes in the new project's file which one it was saved from, and whether the question if a machine is to use it was
        /// answered with no: the Automation Suite reads both. The folder stands beside them, a later copy of it is no answer.</summary>
        public static void Note(string folder, string from, bool notForMachine)
        {
            try
            {
                foreach (string f in Directory.GetFiles(folder, "*" + Ext).Where(Is))
                {
                    JsonObject o = Json.ParseObject(File.ReadAllText(f));
                    o["from"] = from;
                    o["savedAs"] = folder;
                    if (notForMachine) o["notForMachine"] = folder;
                    App.WriteText(f, Json.Write(o));
                }
            }
            catch (Exception) { }
        }

        /// <summary>Tells Windows (for this user, no administrator needed) that these files belong to this program.</summary>
        public static void Register()
        {
            try
            {
                string exe = Application.ExecutablePath, open = "\"" + exe + "\" \"%1\"";
                bool changed = Set(@"Software\Classes\" + Ext, Kind);
                changed |= Set(@"Software\Classes\" + Kind, L.T("AutomationCad project"));
                changed |= Set(@"Software\Classes\" + Kind + @"\DefaultIcon", "\"" + exe + "\",0");
                changed |= Set(@"Software\Classes\" + Kind + @"\shell\open\command", open);
                if (changed) SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);         // the Explorer shows the icon at once
            }
            catch (Exception) { /* not allowed on this PC, or not Windows: the menus open projects as before */ }
        }

        private static bool Set(string key, string value)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key))
            {
                if (k == null || k.GetValue("") as string == value) return false;
                k.SetValue("", value);
                return true;
            }
        }

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);
    }
}
