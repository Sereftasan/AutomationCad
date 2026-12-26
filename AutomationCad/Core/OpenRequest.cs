using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AutomationCad.Core
{
    /// <summary>
    /// What the program is asked to open on its command line (the Automation Suite does it this way):
    /// AutomationCad.exe "project folder" [--page 012] [--select e5]; the page may be io (Inputs / Outputs) or problems too. The project's project.json, or the .acproj
    /// file beside it (a double-click in the Explorer), may be given instead of its folder. An AutomationCad that is open already takes the request over (a named pipe), so its window shows
    /// the drawing instead of a second one opening.
    /// </summary>
    public class OpenRequest
    {
        public string Folder = "", Page = "", Entity = "";

        /// <summary>The request of the command line; null when it names no project.</summary>
        public static OpenRequest Parse(string[] args)
        {
            OpenRequest r = new OpenRequest();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--page") { if (i + 1 < args.Length) r.Page = args[++i]; }
                else if (a == "--select") { if (i + 1 < args.Length) r.Entity = args[++i]; }
                else if (!a.StartsWith("--", StringComparison.Ordinal) && r.Folder == "") r.Folder = a.Trim().Trim('"');
            }
            if (r.Folder == "") return null;
            try
            {
                r.Folder = Path.GetFullPath(r.Folder);
                if (Path.GetFileName(r.Folder).Equals("project.json", StringComparison.OrdinalIgnoreCase) || (ProjectLink.Is(r.Folder) && !Directory.Exists(r.Folder))) r.Folder = Path.GetDirectoryName(r.Folder);
            }
            catch (Exception) { /* not a path: the window says that there is no project there */ }
            return r;
        }

        // ------------------------------------------------------------ the open window

        /// <summary>A pipe of this user in this Windows session: another user's AutomationCad is not asked.</summary>
        private static string PipeName
        {
            get { return "AutomationCad.Open." + Environment.UserName + "." + Process.GetCurrentProcess().SessionId; }
        }

        /// <summary>Gives the request to an AutomationCad that is open. False = there is none (or it does not answer).</summary>
        public bool HandOver()
        {
            try
            {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
                {
                    pipe.Connect(400);
                    AllowForeground();
                    StreamWriter w = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                    w.WriteLine(OneLine(Folder));
                    w.WriteLine(OneLine(Page));
                    w.WriteLine(OneLine(Entity));
                    return new StreamReader(pipe, Encoding.UTF8).ReadLine() == "ok";
                }
            }
            catch (Exception) { return false; }     // TimeoutException: no program is listening
        }

        private static string OneLine(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", " "); }

        /// <summary>
        /// Listens for the requests of programs started later. The first AutomationCad listens; one started beside it by hand
        /// takes over when the first is closed. The handler is called on the listening thread.
        /// </summary>
        public static void Listen(Action<OpenRequest> handler)
        {
            Thread t = new Thread(delegate()
            {
                while (true)
                {
                    try
                    {
                        using (NamedPipeServerStream pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1))
                        {
                            pipe.WaitForConnection();
                            StreamReader rd = new StreamReader(pipe, Encoding.UTF8);
                            OpenRequest r = new OpenRequest { Folder = rd.ReadLine() ?? "", Page = rd.ReadLine() ?? "", Entity = rd.ReadLine() ?? "" };
                            if (r.Folder == "") continue;
                            handler(r);
                            StreamWriter w = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                            w.WriteLine("ok");
                            try { pipe.WaitForPipeDrain(); } catch (Exception) { }     // the answer is read before the pipe is closed
                        }
                    }
                    catch (Exception) { Thread.Sleep(1000); }       // another AutomationCad has the pipe, or the other side went away
                }
            });
            t.IsBackground = true;
            t.Name = "Open requests";
            t.Start();
        }

        /// <summary>Windows lets a window come to the front only when the program the user is working with allows it.</summary>
        private static void AllowForeground()
        {
            try { AllowSetForegroundWindow(-1); } catch (Exception) { }
        }

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
