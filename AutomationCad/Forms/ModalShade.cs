using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AutomationCad.Forms
{
    /// <summary>
    /// A pop-up stands out: a window of the program that cannot be used because something in front of it waits for an answer - a window, a message box or a file
    /// dialog - lies under a dark glass. A window that stays open beside the main window (a card taken out, the properties, a drawing) is not touched.
    /// The glass takes no click and is never the active window. (The same file is in AutomationSuite and, as Helpers\ModalShade.cs, in Kaban HMI.)
    /// </summary>
    public static class ModalShade
    {
        /// <summary>How dark (the glass's opacity).</summary>
        public static double Darkness = 0.42;
        private static readonly bool Windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        private static readonly Dictionary<Form, Glass> Glasses = new Dictionary<Form, Glass>();
        private static readonly Timer Watch = new Timer { Interval = 60 };
        private static bool _on, _busy;

        /// <summary>The windows under a glass now (tests).</summary>
        public static List<Form> Shaded { get { return Glasses.Keys.ToList(); } }

        /// <summary>The glass itself or a pop-up's plate (PopupFrame), among the program's open windows: nothing to scale or to restyle.</summary>
        public static bool IsGlass(Form f) { return f is Glass || PopupFrame.IsPlate(f); }

        /// <summary>For the whole program, once.</summary>
        public static void Install()
        {
            if (_on) return;
            _on = true;
            Application.Idle += (s, e) => Sync();
            // a message box and a file dialog are no windows of WinForms': the program is told that one opens, and looks on while anything is open
            if (Windows)
            {
                Application.EnterThreadModal += (s, e) => Watch.Start();
                Application.LeaveThreadModal += (s, e) => Sync();
            }
            Watch.Tick += (s, e) => Sync();
        }

        /// <summary>A window that is one of the program's pages or dialogs: a short note or the keyboard on the screen is not.</summary>
        private static bool Counts(Form f)
        {
            return f != null && !IsGlass(f) && !f.IsDisposed && f.IsHandleCreated && f.Visible && f.WindowState != FormWindowState.Minimized
                && (f.ShowInTaskbar || f.Modal || f.FormBorderStyle != FormBorderStyle.None);
        }

        /// <summary>The glasses as the open windows are now. Cheap when nothing is in front.</summary>
        public static void Sync()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                var open = Application.OpenForms.Cast<Form>().Where(Counts).ToList();
                var top = open.LastOrDefault(f => f.Modal);
                // on Windows the windows themselves say whether they can be used; elsewhere (the tests) everything opened before the last question
                var waiting = Windows ? open.Where(f => !IsWindowEnabled(f.Handle)).ToList() : top == null ? new List<Form>() : open.TakeWhile(f => f != top).ToList();
                foreach (var gone in Glasses.Keys.Where(f => !waiting.Contains(f)).ToList()) { Glasses[gone].Dispose(); Glasses.Remove(gone); }
                foreach (var f in waiting) Cover(f, top);
                if (waiting.Count > 0) Watch.Start(); else Watch.Stop();
            }
            catch (InvalidOperationException) { }           // a window opened meanwhile: the next time
            finally { _busy = false; }
        }

        private static void Cover(Form f, Form top)
        {
            Glass g;
            bool made = Glasses.TryGetValue(f, out g) && !g.IsDisposed;
            if (!made) Glasses[f] = g = new Glass { Owner = f, Opacity = Darkness };
            // a pop-up under another one: its plate lies under the glass with it
            var plate = PopupFrame.PlateOf(f);
            var at = plate.IsEmpty ? Seen(f) : plate;
            if (g.Bounds.Size != at.Size || !made) Shape(g, at.Size, !plate.IsEmpty);
            if (!Windows)
            {
                if (g.Bounds != at) g.Bounds = at;
                if (made) return;
                g.Show();
                if (top != null) { top.BringToFront(); PopupFrame.Raise(top); }
                return;
            }
            // right over its window: under everything that lies in front of that
            var over = GetWindow(f.Handle, GW_HWNDPREV);
            if (made && over == g.Handle && g.Bounds == at) return;
            SetWindowPos(g.Handle, over == g.Handle ? IntPtr.Zero : over, at.X, at.Y, at.Width, at.Height, SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW | (over == g.Handle ? SWP_NOZORDER : 0));
        }

        /// <summary>With the round corners of the plate it covers.</summary>
        private static void Shape(Form g, Size size, bool round)
        {
            var had = g.Region;
            if (had == null && !round) return;
            g.Region = round ? PopupFrame.Shape(size, PopupFrame.Corner) : null;
            if (had != null) had.Dispose();
        }

        /// <summary>The window as it is seen: without the border Windows keeps invisible around it.</summary>
        private static Rectangle Seen(Form f)
        {
            if (!Windows) return f.Bounds;
            RECT w, d;
            if (!GetWindowRect(f.Handle, out w)) return f.Bounds;
            try
            {
                if (DwmGetWindowAttribute(f.Handle, DWMWA_EXTENDED_FRAME_BOUNDS, out d, 16) == 0 && d.Left >= w.Left && d.Top >= w.Top && d.Right <= w.Right && d.Bottom <= w.Bottom && d.Right > d.Left && d.Bottom > d.Top) w = d;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return Rectangle.FromLTRB(w.Left, w.Top, w.Right, w.Bottom);
        }

        private sealed class Glass : Form
        {
            private const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
            private const int WM_NCHITTEST = 0x84, HTTRANSPARENT = -1, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;

            public Glass()
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; ControlBox = false; StartPosition = FormStartPosition.Manual;
                BackColor = Color.Black; Text = ""; Name = "modalShade";
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE; return cp; } }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_NCHITTEST) { m.Result = (IntPtr)HTTRANSPARENT; return; }
                if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
                base.WndProc(ref m);
            }
        }

        // ---- Windows ----------------------------------------------------------------------------------------------------------------------------------

        private const uint GW_HWNDPREV = 3, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_NOOWNERZORDER = 0x200;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out RECT r, int size);
    }
}
