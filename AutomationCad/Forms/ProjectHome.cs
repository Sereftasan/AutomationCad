using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// The project at a glance, laid out as the Automation Suite's Home: its name and what it is, the figures as tiles, the
    /// next things to do as cards, then the last versions and the other projects.
    /// </summary>
    public class ProjectHome : Panel
    {
        public Func<Project> GetProject;
        public Action<string> Run;                  // a command of the main window ("verify", "devices", "ai" ...)
        public Action<string> OpenFolder;
        public Action<Issue> GoTo;
        public Action<int, int> Checked;            // the check ran: errors, warnings

        private readonly Panel head = new Panel { Height = 70 };
        private readonly Panel page = new Panel { AutoScroll = true };
        private readonly FlowLayoutPanel buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        private readonly TableLayoutPanel tiles = new TableLayoutPanel { RowCount = 1, Height = 126 };
        private readonly CardGrid next = new CardGrid { CardHeight = 184 };
        private readonly Timer check = new Timer { Interval = 60 };
        private HomeCard versions, others;
        private StatTile problems;
        private string title = "", detail = "";
        private Project shown;

        public ProjectHome()
        {
            DoubleBuffered = true;
            head.Controls.Add(buttons);
            buttons.Dock = DockStyle.Right;
            buttons.Width = 480;
            buttons.Padding = new Padding(0, 16, 4, 0);
            head.Resize += delegate { head.Invalidate(); };
            head.Paint += delegate(object s, PaintEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Theme.Window)) e.Graphics.FillRectangle(b, head.ClientRectangle);
                int w = Math.Max(50, head.Width - buttons.Width - 20);
                TextRenderer.DrawText(e.Graphics, title, Theme.PageTitle, new Rectangle(8, 4, w, 36), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(e.Graphics, detail, Theme.Font, new Rectangle(12, 40, w, 22), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            };
            page.Resize += delegate { Arrange(); };
            page.Controls.Add(tiles);
            page.Controls.Add(next);
            Ui.Add(this, head, DockStyle.Top);
            Ui.Add(this, page, DockStyle.Fill);
            check.Tick += delegate { check.Stop(); RunCheck(); };
        }

        /// <summary>The keys used on the sheets that have no text in one of the project's languages.</summary>
        public static List<string> MissingTexts(Project p)
        {
            List<string> r = new List<string>();
            if (p.Languages.Count < 2) return r;
            foreach (string k in Usage.CountKeys(p).Keys)
            {
                LocText t = App.FindTranslationIn(p, App.Lib, k);
                if (t != null && p.Languages.Any(l => string.IsNullOrWhiteSpace(t.GetExact(l)))) r.Add(k);
            }
            return r;
        }

        private static KeyValuePair<string, Action> Act(string text, Action a) { return new KeyValuePair<string, Action>(text, a); }

        private StatTile Tile(string icon, string number, string caption, string text, Color color, string command)
        {
            StatTile t = new StatTile { Icon = icon, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0) };
            t.Set(number, caption, text, color);
            if (command != "") t.Click2 = delegate { Run(command); };
            tiles.Controls.Add(t);
            return t;
        }

        public void Fill()
        {
            Project p = GetProject == null ? null : GetProject();
            shown = p;
            SuspendLayout();
            page.SuspendLayout();
            BackColor = head.BackColor = page.BackColor = buttons.BackColor = tiles.BackColor = next.BackColor = Theme.Window;
            page.AutoScrollPosition = Point.Empty;
            foreach (Control c in buttons.Controls.Cast<Control>().Concat(tiles.Controls.Cast<Control>()).ToList()) c.Dispose();
            foreach (Control c in new Control[] { versions, others }) if (c != null) { page.Controls.Remove(c); c.Dispose(); }
            versions = others = null;
            problems = null;
            next.Clear();
            next.Title = L.T("Up next");
            next.Count = "";
            next.CountColor = Theme.Info;
            tiles.Visible = p != null;
            if (p == null) FillEmpty(); else FillProject(p);
            FillOthers(p);
            page.ResumeLayout();
            ResumeLayout();
            Arrange();
            head.Invalidate();
            if (p != null) { check.Stop(); check.Start(); }
        }

        private void FillEmpty()
        {
            title = "AutomationCad";
            detail = L.T("Electrical and pneumatic drawings of machines");
            next.Add(new NextCard(Theme.Info, "open", L.T("Open a project"), L.T("A folder with a project.json - it is added to the projects that are open."), "", () => Run("open"), null, Act(L.T("Open"), () => Run("open"))));
            next.Add(new NextCard(Theme.Info, "new", L.T("New project"), L.T("An empty project in a folder of its own."), "", () => Run("new"), null, Act(L.T("New"), () => Run("new"))));
            next.Add(new NextCard(Theme.Purple, "ai_help", L.T("Ask an AI how to do it"), L.T("Makes a prompt with the manual and your question for an AI chat."), "AI", () => Run("aihelp"), null, Act(L.T("Ask"), () => Run("aihelp"))));
        }

        private void FillProject(Project p)
        {
            title = p.Name != "" ? p.Name : Path.GetFileName(p.Folder.TrimEnd('\\', '/'));
            detail = string.Join("  \u00b7  ", new[] { p.Customer, p.Revision != "" ? L.T("Revision") + " " + p.Revision : "", p.Folder }.Where(s => !string.IsNullOrEmpty(s)));
            buttons.Controls.Add(Ui.IconBtn("add", L.T("New page"), delegate { Run("add"); }, 130, true));
            buttons.Controls.Add(Ui.IconBtn("print_preview", L.T("Print Preview"), delegate { Run("preview"); }, 130));
            buttons.Controls.Add(Ui.IconBtn("properties", L.T("Properties"), delegate { Run("properties"); }, 120));

            List<Page> drawn = p.Pages.Where(x => x.Generated == "").ToList();
            List<Device> devices = DeviceTools.Build(p).Where(d => !d.IsTerminal && !d.IsReference).ToList();
            List<Device> noPart = devices.Where(d => d.Component == "").ToList();
            List<string> missing = MissingTexts(p);
            int pneumatic = drawn.Count(x => x.Type == "pneumatic");

            tiles.ColumnStyles.Clear();
            tiles.ColumnCount = 5;
            for (int i = 0; i < 5; i++) tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            Tile("pages", p.Pages.Count.ToString(), L.T("pages"),
                string.Format(L.T("{0} electrical, {1} pneumatic, {2} lists"), drawn.Count - pneumatic, pneumatic, p.Pages.Count - drawn.Count), Theme.Info, "drawing");
            Tile("devices", devices.Count.ToString(), L.T("devices"), string.Format(L.T("{0} terminals and references beside them"), DeviceTools.Build(p).Count - devices.Count), Theme.Info, "devices");
            problems = Tile("warning", "\u2026", L.T("problems"), L.T("being checked"), Theme.SubText, "verify");
            Tile("translate", missing.Count.ToString(), L.T("texts to translate"), p.Languages.Count < 2 ? L.T("one language") : string.Join(", ", p.Languages.Select(x => x.ToUpperInvariant())), missing.Count > 0 ? Theme.Warn : Theme.Good, "translations");
            Tile("database", noPart.Count.ToString(), L.T("without a part number"), L.T("they are missing in the parts list"), noPart.Count > 0 ? Theme.Warn : Theme.Good, "devices");

            if (p.AnyModified)
                next.Add(new NextCard(Theme.Warn, "save", L.T("The project has changes that are not saved"), L.T("Every save is kept as a version - an earlier one can be opened again."), L.T("Not saved"), () => Run("save"), null, Act(L.T("Save"), () => Run("save"))));
            if (missing.Count > 0)
                next.Add(new NextCard(Theme.Warn, "translate", string.Format(L.T("{0} texts have no translation"), missing.Count),
                    string.Join(", ", missing.Take(4).Select(k => "\u201c" + (App.FindTranslationIn(p, App.Lib, k).Get(App.Lang) ?? "").Replace("\n", " ").Trim() + "\u201d")) + (missing.Count > 4 ? " ..." : ""),
                    L.T("Translations"), () => Run("translations"), null, Act(L.T("Show them"), () => Run("translations")), Act(L.T("Ask AI"), () => Run("ai"))));
            if (noPart.Count > 0)
                next.Add(new NextCard(Theme.Warn, "database", string.Format(L.T("{0} devices have no part number"), noPart.Count),
                    string.Join(", ", noPart.Take(12).Select(d => d.Tag)) + (noPart.Count > 12 ? " ..." : ""), L.T("Parts list"), () => Run("devices"), null,
                    Act(L.T("Devices"), () => Run("devices")), Act(L.T("Component database"), () => Run("database"))));
            if (Reports.Existing(p).Count == 0)
                next.Add(new NextCard(Theme.Info, "lists", L.T("The project has no lists yet"), L.T("Parts, terminals, wires, cables and the table of contents are made as pages from the drawing."), L.T("Suggestion"), () => Run("lists"), null, Act(L.T("Generate"), () => Run("lists"))));
            if (drawn.Count < 3)
                next.Add(new NextCard(Theme.Info, "plc", L.T("Start from the PLC's input / output list"), L.T("Paste the list from Excel: the PLC pages are drawn with the cards, the sensors and the valves."), L.T("Suggestion"), () => Run("plcio"), null, Act(L.T("Start"), () => Run("plcio"))));
            next.Add(new NextCard(Theme.Purple, "ai_request", L.T("Let an AI change the project"), L.T("Write what you want, add the documents: the program makes the prompt with the project's files, the component library and your samples."),
                "AI", () => Run("ai"), null, Act(L.T("New AI request"), () => Run("ai"))));
            CountNext();
        }

        private void CountNext()
        {
            int n = next.Controls.OfType<NextCard>().Count();
            next.Count = n == 1 ? L.T("1 thing") : string.Format(L.T("{0} things"), n);
        }

        private void FillOthers(Project p)
        {
            if (p != null)
            {
                List<VersionInfo> v = new List<VersionInfo>();
                try { v = History.List(p).OrderByDescending(x => x.Date).ToList(); } catch (Exception) { }
                versions = new HomeCard(L.T("Last versions"), "history", v.Count > 0 ? v.Count.ToString() : "", Theme.Info);
                if (v.Count == 0) versions.AddText(L.T("Every save is kept here as a version."));
                foreach (VersionInfo x in v.Take(5))
                    versions.AddRow(x.Auto ? Theme.Outline : Theme.Info, x.Comment != "" ? x.Comment : x.Auto ? L.T("Saved") : L.T("Version"),
                        x.Date.ToString("dd.MM.yyyy  HH:mm") + "  \u00b7  " + string.Format(L.T("{0} pages"), x.Pages), () => Run("history"));
                page.Controls.Add(versions);
            }
            List<string> recent = App.GetList("recentProjects").Where(f => File.Exists(Path.Combine(f, "project.json")) && (p == null || !string.Equals(f.TrimEnd('\\', '/'), p.Folder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))).ToList();
            others = new HomeCard(L.T("Other projects"), "folder", recent.Count > 0 ? recent.Count.ToString() : "", Theme.Info);
            if (recent.Count == 0) others.AddText(L.T("The projects you open are listed here."));
            foreach (string f in recent.Take(5))
            {
                string folder = f;
                others.AddRow(Theme.Info, Path.GetFileName(f.TrimEnd('\\', '/')), Path.GetDirectoryName(f.TrimEnd('\\', '/')) + "  \u00b7  " + File.GetLastWriteTime(Path.Combine(f, "project.json")).ToString("dd.MM.yyyy"), () => OpenFolder(folder));
            }
            page.Controls.Add(others);
        }

        /// <summary>The check runs after the page is on the screen; its result goes to the tile, a card and the list at the left.</summary>
        private void RunCheck()
        {
            Project p = GetProject == null ? null : GetProject();
            if (p == null || p != shown || problems == null || problems.IsDisposed) return;
            List<Issue> issues;
            try { issues = Verifier.Run(p, App.Lib).Where(i => !i.Waits(p)).ToList(); } catch (Exception) { return; }          // the Problems page says what went wrong
            int errors = issues.Count(i => i.Error), warnings = issues.Count - errors;
            problems.Set(issues.Count.ToString(), L.T("problems"), string.Format(L.T("{0} errors, {1} warnings"), errors, warnings), errors > 0 ? Theme.Bad : warnings > 0 ? Theme.Warn : Theme.Good);
            if (Checked != null) Checked(errors, warnings);
            if (issues.Count == 0) return;
            Issue first = issues.FirstOrDefault(i => i.Error) ?? issues[0];
            NextCard c = new NextCard(errors > 0 ? Theme.Bad : Theme.Warn, "warning",
                errors > 0 ? string.Format(L.T("{0} errors in the check"), errors) : string.Format(L.T("{0} warnings in the check"), warnings),
                (first.PageId != "" ? L.T("Page") + " " + first.PageId + ": " : "") + first.Message, L.T("Problems"), () => Run("verify"), null,
                Act(L.T("Show them"), () => Run("verify")), Act(L.T("The first one"), first.PageId != "" && GoTo != null ? (Action)(() => GoTo(first)) : null));
            next.Add(c);
            next.Controls.SetChildIndex(c, 0);
            CountNext();
            Arrange();
        }

        private bool arranging;

        private void Arrange()
        {
            if (arranging || page.ClientSize.Width < 100) return;
            arranging = true;
            page.SuspendLayout();
            int w = Math.Min(1700, page.ClientSize.Width - 28), x = 8, y = 4 + page.AutoScrollPosition.Y;
            if (tiles.Visible) { tiles.SetBounds(x, y, w, 126); y += 126 + 14; }
            next.FitHeight(w);
            next.Location = new Point(x, y);
            y += next.Height + 10;
            bool two = versions != null && others != null && w >= 760;
            int half = two ? (w - 16) / 2 : w;
            int h = 0;
            if (versions != null) { versions.FitHeight(half); versions.Location = new Point(x, y); if (two) h = versions.Height; else y += versions.Height + 12; }
            if (others != null) { others.FitHeight(half); others.Location = new Point(two ? x + half + 16 : x, y); h = Math.Max(h, others.Height); }
            if (two) versions.Height = others.Height = h;
            page.ResumeLayout();
            arranging = false;
        }
    }
}
