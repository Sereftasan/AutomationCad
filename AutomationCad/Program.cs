using System;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Forms;

namespace AutomationCad
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Forms.ModalShade.Install();
            PopupFrame.Colours = Theme.Plate;
            // An unexpected error in one command must not close the program and lose the open drawings:
            // show it, write it to a log file and keep running.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e) { Report(e.Exception); };
            // --change "request.json": an input or output changed from the Automation Suite, no window
            if (args.Length == 2 && args[0] == "--change")
            {
                try { App.Init(); Environment.ExitCode = SignalChange.Run(args[1]); } catch (Exception) { Environment.ExitCode = 1; }
                return;
            }
            // "project folder" --page 012 --select e5: an AutomationCad that is open shows it, else this one does
            OpenRequest request = OpenRequest.Parse(args);
            if (request != null && request.HandOver()) return;
            try
            {
                App.Init();
                Theme.Init();
                SlowLog.Install();
                ProjectLink.Register();
            }
            catch (Exception ex)
            {
                MessageBox.Show("AutomationCad could not start:\n" + ex.Message, "AutomationCad", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Application.Run(new MainForm { StartRequest = request });
        }

        private static bool reporting;

        private static void Report(Exception ex)
        {
            if (reporting) return;                  // a failing repaint would otherwise open one box after another
            reporting = true;
            try
            {
                string log = "";
                try
                {
                    log = System.IO.Path.Combine(App.DataRoot, "error.log");
                    System.IO.File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + ex + "\r\n\r\n");
                }
                catch (Exception) { log = ""; }
                MessageBox.Show(L.T("Something went wrong in the last action. Your drawings are still open; save your work.") + "\n\n" + ex.Message +
                                (log != "" ? "\n\n" + L.T("Details were written to:") + "\n" + log : ""),
                    "AutomationCad", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { reporting = false; }
        }
    }
}
