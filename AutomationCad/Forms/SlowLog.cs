using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// _data\slow.log (the program's folder): every click, key, mouse wheel turn, drawing ... the program took a quarter of a second
    /// or more to answer, with the control it went to, its page and the machine - what to look at when the program feels slow.
    /// It costs nothing while the program answers quickly.
    /// </summary>
    public sealed class SlowLog : IMessageFilter
    {
        /// <summary>The project and the page open (set by the main window).</summary>
        public static Func<string> Where;
        private const long Limit = 250;
        private static SlowLog instance;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private long start = -1, idleAt;
        private bool idleSince;
        private int msg;
        private IntPtr hwnd;

        public static string FilePath { get { return Path.Combine(App.DataRoot, "slow.log"); } }

        public static void Install()
        {
            if (instance != null) return;
            instance = new SlowLog();
            Application.AddMessageFilter(instance);
            Application.Idle += instance.OnIdle;
            Application.ApplicationExit += delegate { Application.Idle -= instance.OnIdle; };
        }

        private void OnIdle(object sender, EventArgs e)
        {
            if (idleSince) return;
            idleAt = clock.ElapsedMilliseconds;
            idleSince = true;
        }

        public bool PreFilterMessage(ref Message m)
        {
            long now = clock.ElapsedMilliseconds;
            // the message before this one took until the queue was empty, or until this one came
            if (start >= 0)
            {
                long took = (idleSince ? idleAt : now) - start;
                if (took >= (msg == 0x020A || msg == 0x000F ? 100 : Limit)) Write(took, msg, hwnd, now - start);
            }
            start = now;
            idleSince = false;
            msg = m.Msg;
            hwnd = m.HWnd;
            return false;
        }

        /// <summary>A step the program timed itself (a sync, a page filled).</summary>
        public static void Note(string what, long ms)
        {
            if (ms >= Limit) Append(DateTime.Now, ms, what);
        }

        private static void Write(long took, int message, IntPtr handle, long ago)
        {
            string name = Name(message);
            if (name == null) return;                             // a window being moved, a scroll bar held: the user's own time
            Control c = null;
            try { c = Control.FromChildHandle(handle); } catch (Exception) { }
            if (c is ScrollBar) return;
            Append(DateTime.Now.AddMilliseconds(-ago), took, name + "  " + Describe(c));
        }

        private static void Append(DateTime at, long ms, string what)
        {
            try
            {
                string where = "";
                try { if (Where != null) where = Where(); } catch (Exception) { }
                string f = FilePath;
                if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) File.Copy(f, Path.Combine(App.DataRoot, "slow.old.log"), true);
                if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) File.Delete(f);
                File.AppendAllText(f, at.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ms.ToString().PadLeft(6) + " ms  " + what + (where != "" ? "  ·  " + where : "") + "\r\n");
            }
            catch (Exception) { }
        }

        /// <summary>The control and the page it is on: "RichTextBox in PlcPage".</summary>
        private static string Describe(Control c)
        {
            if (c == null) return "(no control)";
            string s = c.GetType().Name + (c.Name != "" ? " '" + c.Name + "'" : "");
            for (Control p = c.Parent; p != null; p = p.Parent)
            {
                string t = p.GetType().Name;
                if (t.EndsWith("Page") || t.EndsWith("Card") || p is Form) return s + " in " + t;
            }
            return s;
        }

        private static string Name(int m)
        {
            switch (m)
            {
                case 0x000F: return "drawing";
                case 0x0200: return "mouse move";
                case 0x0201: return "mouse down";
                case 0x0202: return "click";
                case 0x0203: return "double click";
                case 0x0204: case 0x0205: return "right click";
                case 0x020A: case 0x020E: return "mouse wheel";
                case 0x0100: return "key";
                case 0x0102: return "typing";
                case 0x0104: return "Alt key";
                case 0x0113: case 0x0118: return "timer";
                case 0x00A1: case 0x00A3: case 0x00A4: case 0x0112: case 0x0231: return null;   // title bar, frame, menus of Windows
            }
            return m >= 0xC000 ? "a step after the last one" : "message 0x" + m.ToString("X4");
        }
    }
}
