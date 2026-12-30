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
    /// The window's frame, the same as the Automation Suite's: one row at the top (menus, icons, command search, colours,
    /// settings), the list of pages at the left with the projects under it, the page beside them. The drawing is one of the
    /// pages; Home, Devices, Wire Numbers, Translations and Problems are the others.
    /// </summary>
    public partial class MainForm
    {
        private readonly Panel header = new Panel { Height = 46 };
        private readonly ToolStrip rightBar = new ToolStrip();
        private readonly SplitContainer split = new SplitContainer();
        private readonly Panel navPanel = new Panel(), navLine = new Panel { Height = 17 };
        private readonly ToolStrip nav = new ToolStrip();
        private readonly Dictionary<string, TabButton> navButtons = new Dictionary<string, TabButton>();
        private readonly Dictionary<string, KeyValuePair<string, bool>> badges = new Dictionary<string, KeyValuePair<string, bool>>();
        private readonly Panel views = new Panel();                      // the middle: the drawing, or one of the other pages
        private readonly Dictionary<string, ToolPage> toolPages = new Dictionary<string, ToolPage>();
        private readonly ProjectHome home = new ProjectHome();
        private ToolWindow translationsWindow;
        private ToolStripMenuItem sideListItem, focusItem;
        private string view = "drawing";

        // ================================================================== the frame

        private void BuildWindow()
        {
            status.SizingGrip = false;
            status.AutoSize = false;
            status.Height = 26;
            status.BackColor = Theme.Window;
            status.Font = StatusFont;
            status.Padding = new Padding(8, 0, 8, 0);
            status.Renderer = new ModernRenderer();
            status.ShowItemToolTips = true;

            menu.ShowItemToolTips = true;
            menu.BackColor = Theme.Window;
            menu.Font = Theme.MenuFont;
            menu.Padding = new Padding(6, 4, 6, 4);
            menu.Renderer = new ModernRenderer();
            menu.MenuActivate += delegate { HideCommandList(); RichTip.HideTip(); };
            foreach (ToolStrip bar in new[] { toolbar, drawBar, rightBar })
            {
                bar.GripStyle = ToolStripGripStyle.Hidden;
                bar.BackColor = Theme.Window;
                bar.Renderer = new CardRenderer();
                bar.AutoSize = false;
                bar.ShowItemToolTips = false;
            }
            toolbar.Padding = new Padding(2, 2, 2, 2);
            drawBar.Padding = new Padding(8, 1, 8, 1);
            drawBar.Height = 35;
            rightBar.CanOverflow = false;
            rightBar.ShowItemToolTips = true;
            rightBar.Padding = new Padding(0, 0, 10, 0);
            canvas.ShowOpenEnds = App.Settings.Bool("showOpenEnds", true);
            SetupCommandSearch();
            SetupPageTabs();
            zoomSlider.ValueChanged += delegate { canvas.SetZoomPercent(zoomSlider.Value); };

            // the drawing: the page tabs, the drawing tools, the sheet
            Ui.Add(pageCard, pageTabs, DockStyle.Top);
            Ui.Add(pageCard, drawBar, DockStyle.Top);
            Ui.Add(pageCard, canvas, DockStyle.Fill);
            views.BackColor = Theme.Window;
            home.Dock = DockStyle.Fill;
            home.Visible = false;
            pageCard.Dock = DockStyle.Fill;
            views.Controls.Add(pageCard);
            views.Controls.Add(home);

            // the list of pages at the left (the open one a light blue pill), under it the projects with their sheets
            nav.GripStyle = ToolStripGripStyle.Hidden;
            nav.LayoutStyle = ToolStripLayoutStyle.VerticalStackWithOverflow;
            nav.CanOverflow = false;
            nav.AutoSize = false;
            nav.BackColor = Theme.Window;
            nav.Renderer = new NavRenderer();
            nav.Padding = new Padding(0);
            nav.ShowItemToolTips = true;
            nav.Resize += delegate { FitNav(); };
            navPanel.BackColor = Theme.Window;
            navLine.BackColor = Theme.Window;
            navLine.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Divider)) e.Graphics.DrawLine(p, 16, 8, navLine.Width - 16, 8);
            };
            navFold.BackColor = Theme.Window;
            navFold.Cursor = Cursors.Hand;
            navFold.Paint += delegate(object s, PaintEventArgs e)
            {
                Rectangle b = NavFoldBox;
                if (navFoldHot) Theme.FillRound(e.Graphics, Theme.Hover, b, 7);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float x = b.X + b.Width / 2f, y = b.Y + b.Height / 2f, d = compactNav ? 2.5f : -2.5f;
                using (Pen p = new Pen(Theme.SubText, 1.6f)) e.Graphics.DrawLines(p, new[] { new PointF(x - d, y - 5), new PointF(x + d, y), new PointF(x - d, y + 5) });
            };
            navFold.MouseMove += delegate(object s, MouseEventArgs e) { bool hot = NavFoldBox.Contains(e.Location); if (hot != navFoldHot) { navFoldHot = hot; navFold.Invalidate(); } };
            navFold.MouseLeave += delegate { navFoldHot = false; navFold.Invalidate(); };
            navFold.Click += delegate { ToggleSideList(); };
            navFold.Resize += delegate { navFold.Invalidate(); };
            Ui.Add(navPanel, navFold, DockStyle.Top);
            Ui.Add(navPanel, nav, DockStyle.Top);
            Ui.Add(navPanel, navLine, DockStyle.Top);
            Ui.Add(navPanel, pagesPanel, DockStyle.Fill);
            split.Panel1.Controls.Add(navPanel);
            navPanel.Dock = DockStyle.Fill;
            split.Panel2.Controls.Add(host);
            host.Dock = DockStyle.Fill;
            split.FixedPanel = FixedPanel.Panel1;
            split.SplitterWidth = 6;
            split.BackColor = Theme.Window;
            split.Panel1.BackColor = Theme.Window;
            split.Panel2.BackColor = Theme.Window;
            split.Panel1.Padding = new Padding(0, 4, 0, 4);
            split.Panel1MinSize = 60;

            // one row at the top: the menus from the left end, the icon row, the search, the colours and the settings
            MainMenuStrip = menu;
            header.BackColor = Theme.Window;
            menu.Dock = toolbar.Dock = rightBar.Dock = DockStyle.None;
            header.Controls.Add(menu);
            header.Controls.Add(toolbar);
            header.Controls.Add(rightBar);
            header.Resize += delegate { LayoutHeader(); };
            Ui.Add(this, header, DockStyle.Top);
            Ui.Add(this, status, DockStyle.Bottom);
            Ui.Add(this, split, DockStyle.Fill);

            // the suite's arrangement is the default (once; later moves are remembered)
            if (App.Settings.Num("layoutVersion", 0) < 3)
            {
                foreach (string k in new[] { "dock", "dockBottomWide", "dockBottomHeight", "dockLeftWidth", "dockRightWidth", "toolbarNames" }) App.Settings.Remove(k);
                App.Settings["dockLeftCollapsed"] = false;
                App.Settings["dockRightCollapsed"] = false;
                App.Settings["dockBottomCollapsed"] = false;
                App.Settings["layoutVersion"] = 3.0;
            }
            dock = new DockManager(host, views);
            dock.Add(new DockTab { Key = "symbols", Icon = "symbols", Title = "Components", Content = symbolsPanel, Spot = DockSpot.RightTop });
            dock.Add(new DockTab { Key = "options", Icon = "options", Title = "Options", Content = optionsPanel, Spot = DockSpot.RightTop });
            dock.Add(new DockTab { Key = "properties", Icon = "properties", Title = "Properties", Content = propsPanel, Spot = DockSpot.RightBottom });
            dock.Activate("symbols");
            translationsWindow = new ToolWindow(dock, this, "translations", "Translations", "translate", translationsPanel) { FloatSize = new Size(1100, 560), DefaultSpot = DockSpot.Bottom };
            Theme.Changed += delegate { BeginInvoke(new Action(AfterThemeChange)); };

            home.GetProject = delegate { return project; };
            home.Run = RunHomeAction;
            home.OpenFolder = OpenProject;
            home.GoTo = GoToIssue;
            home.Checked = delegate(int errors, int warnings) { SetBadge("verify", errors + warnings, errors > 0); };
            Load += delegate
            {
                compactNav = App.Settings.Bool("sideListHidden");
                ApplyNav();
            };
        }

        private bool layingOutHeader;

        /// <summary>The top row: the menus at the left end, the search and the two buttons at the right, the icons between
        /// them (the last ones in a \u00bb menu when the window is narrow).</summary>
        private void LayoutHeader()
        {
            if (layingOutHeader || commandHost == null) return;
            layingOutHeader = true;
            try
            {
                const int gap = 28;
                Func<ToolStrip, int> widthOf = s => s.Padding.Horizontal + s.Items.Cast<ToolStripItem>().Where(i => i.Available)
                    .Sum(i => (i.AutoSize ? i.GetPreferredSize(Size.Empty).Width : i.Width) + i.Margin.Horizontal);
                int w = header.ClientSize.Width, h = header.Height;
                int mw = widthOf(menu) + 4, tw = toolbar.Visible ? widthOf(toolbar) + 8 : 0;
                int others = rightBar.Padding.Horizontal + rightBar.Items.Cast<ToolStripItem>().Where(i => i != commandHost).Sum(i => i.Width + i.Margin.Horizontal) + commandHost.Margin.Horizontal + 4;
                int sw = Math.Max(150, Math.Min(230, w - mw - gap - tw - others - 16));
                if (commandHost.Width != sw) commandHost.Size = new Size(sw, 36);
                if (commandBox.Width != sw) commandBox.Width = sw;
                int rw = others + sw;
                menu.AutoSize = false;
                menu.SetBounds(0, (h - 44) / 2, mw, 44);
                rightBar.SetBounds(Math.Max(menu.Right, w - rw), (h - 42) / 2, rw, 42);
                rightBar.PerformLayout();
                if (toolbar.Visible) toolbar.SetBounds(menu.Right + gap, (h - 40) / 2, Math.Max(44, rightBar.Left - 10 - menu.Right - gap), 40);
            }
            finally { layingOutHeader = false; }
        }

        /// <summary>The right end of the top row: command search, light / dark colours, settings.</summary>
        private void BuildRightBar()
        {
            rightBar.SuspendLayout();
            rightBar.Items.Clear();
            commandBox.Placeholder = L.T("Go to: page, device, command\u2026");
            if (commandHost == null) commandHost = new ToolStripControlHost(commandBox) { AutoSize = false, Size = new Size(230, 40), Margin = new Padding(0, 5, 14, 5) };
            rightBar.Items.Add(commandHost);
            rightBar.Items.Add(new ToolStripButton("", Icons.Get(Theme.IsDark ? "sun" : "moon", 20), delegate { ToggleTheme(); })
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image, ImageScaling = ToolStripItemImageScaling.None, AutoSize = false, Size = new Size(40, 40),
                ToolTipText = Theme.IsDark ? L.T("Light colours") : L.T("Dark colours")
            });
            ToolStripDropDownButton gear = new ToolStripDropDownButton("", Icons.Get("settings", 20))
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image, ImageScaling = ToolStripItemImageScaling.None, AutoSize = false, Size = new Size(40, 40),
                ShowDropDownArrow = false, ToolTipText = L.T("Program paths and settings")
            };
            ToolStripMenuItem uiEn = new ToolStripMenuItem("English", null, delegate { SetUiLanguage("en"); }) { Checked = L.Lang == "en" };
            ToolStripMenuItem uiTr = new ToolStripMenuItem("T\u00fcrk\u00e7e", null, delegate { SetUiLanguage("tr"); }) { Checked = L.Lang == "tr" };
            gear.DropDownItems.Add(Sub("Program Language", uiEn, uiTr));
            gear.DropDownItems.Add(new ToolStripSeparator());
            gear.DropDownItems.Add(Item("Projects Folder...", delegate { ChooseProjectsFolder(); }, "folder"));
            gear.DropDownItems.Add(Item("Open Library Folder", delegate { OpenFolder(App.LibraryPath); }, "folder"));
            Theme.Roomy(gear.DropDownItems);
            rightBar.Items.Add(gear);
            rightBar.ResumeLayout();
        }

        /// <summary>The right end of the drawing tools: the machine variant and the language the sheet shows.</summary>
        private void BuildDrawBarEnd()
        {
            // full screen, at the right end; in it the open page's number and name are here instead of on a tab
            screenButton = new ToolStripButton(L.T("Full screen"), Icons.Get("float", ToolIcon), delegate { SetFocusMode(!focusMode); canvas.Focus(); }) { Tag = "float" };
            StyleToolItem(screenButton);
            screenButton.AutoToolTip = false;
            screenButton.Alignment = ToolStripItemAlignment.Right;
            screenButton.Margin = new Padding(6, 0, 0, 0);
            RichTip.Attach(screenButton, () => new[] { L.T("Full screen"), "F11", L.T("The sheet and the drawing tools on the whole screen. Esc or F11 goes back; PageUp / PageDown shows the page before / after.") });
            screenPage = new ToolStripLabel("") { Alignment = ToolStripItemAlignment.Right, Font = Theme.FontBold, ForeColor = Theme.Text, Margin = new Padding(6, 0, 10, 0) };
            drawBar.Items.Add(screenButton);
            langPill = new PillButton("EN", Icons.Get("language", 16)) { Alignment = ToolStripItemAlignment.Right };
            RichTip.Attach(langPill, () => new[] { L.T("Drawing language:").TrimEnd(':'), "", L.T("The language of the texts on the sheets.") });
            optionsPill = new PillButton(L.T("All options"), Icons.Get("options", 16)) { Alignment = ToolStripItemAlignment.Right };
            RichTip.Attach(optionsPill, () => new[] { L.T("Options"), "", L.T("Shown option combination (machine variants)") });
            optionsPill.DropDownOpening += delegate { FillOptionsPill(); };
            optionsPill.DropDownItems.Add(new ToolStripMenuItem("..."));        // filled when it opens
            drawBar.Items.Add(langPill);
            drawBar.Items.Add(optionsPill);
            drawBar.Items.Add(screenPage);
            screenButton.Overflow = langPill.Overflow = optionsPill.Overflow = ToolStripItemOverflow.Never;      // when it is narrow the seldom used tools go first
            UpdateScreenPage();
            UpdateOptionsPill();
            BuildRightBar();
        }

        // ================================================================== the list of pages

        private void BuildNav()
        {
            nav.SuspendLayout();
            nav.Items.Clear();
            navButtons.Clear();
            AddNav("home", "cube", "Home");
            AddNav("drawing", "pages", "Drawing");
            AddNav("devices", "devices", "Devices");
            AddNav("io", "plc", "Inputs / Outputs");
            AddNav("wirenumbers", "wire_numbers", "Wire Numbers");
            AddNav("translations", "translate", "Translations");
            AddNav("verify", "warning", "Problems");
            AddNav("ai", "ai_request", "AI Request");
            nav.Height = navButtons.Count * 40 + 4;
            nav.ResumeLayout();
            foreach (KeyValuePair<string, KeyValuePair<string, bool>> b in badges) ShowBadge(b.Key);
            foreach (ToolPage p in toolPages.Values) p.Retitle();
            MarkNav();
            ApplyNav();
        }

        private TabButton AddNav(string key, string icon, string name)
        {
            TabButton b = new TabButton(L.T(name), Icons.Get(icon, 20), delegate { if (key == "ai") AiRequest(); else ShowView(key); }) { AutoToolTip = false, ToolTipText = L.T(name) };
            b.Font = Theme.Font;
            navButtons[key] = b;
            nav.Items.Add(b);
            return b;
        }

        private void FitNav()
        {
            foreach (TabButton b in navButtons.Values) b.Width = Math.Max(40, nav.ClientSize.Width - nav.Padding.Horizontal - 1);
        }

        private void MarkNav()
        {
            foreach (KeyValuePair<string, TabButton> kv in navButtons) kv.Value.Checked = kv.Key == view;
            nav.Invalidate();
        }

        private void SetBadge(string key, int count, bool bad = false)
        {
            badges[key] = new KeyValuePair<string, bool>(count > 0 ? count.ToString() : "", bad);
            ShowBadge(key);
        }

        private void ShowBadge(string key)
        {
            TabButton b;
            if (!navButtons.TryGetValue(key, out b)) return;
            b.Badge = badges[key].Key;
            b.BadgeColor = badges[key].Value ? Theme.Bad : Color.Empty;
            b.Invalidate();
        }

        private bool compactNav, focusMode, navFoldHot;
        private readonly Panel navFold = new BufferedPanel { Height = 28 };          // the list's button: names and pages, or only the icons
        private readonly ToolTip navFoldTip = new ToolTip();
        private Rectangle NavFoldBox { get { return compactNav ? new Rectangle((navFold.Width - 32) / 2, 1, 32, 26) : new Rectangle(navFold.Width - 40, 1, 32, 26); } }

        private class BufferedPanel : Panel { public BufferedPanel() { DoubleBuffered = true; } }

        /// <summary>The side list narrowed to the pages' icons, or whole (View > Side List, Ctrl+B); remembered.</summary>
        private void ToggleSideList()
        {
            if (focusMode) SetFocusMode(false);
            compactNav = !compactNav;
            App.Settings["sideListHidden"] = compactNav;
            App.SaveSettings();
            ApplyNav();
        }

        private void ApplyNav()
        {
            pagesPanel.Visible = navLine.Visible = !compactNav;
            foreach (TabButton b in navButtons.Values) { b.Compact = compactNav; b.ToolTipText = compactNav ? b.Text : ""; }
            try { if (split.Width > 400) split.SplitterDistance = compactNav ? 64 : Math.Max(200, (int)App.Settings.Num("sideListWidth", 280)); }
            catch (InvalidOperationException) { /* the window is still too small */ }
            split.IsSplitterFixed = compactNav;
            if (sideListItem != null) sideListItem.Checked = !compactNav;
            if (focusItem != null) focusItem.Checked = focusMode;
            navFoldTip.SetToolTip(navFold, L.T(compactNav ? "Show the list with its names and pages (Ctrl+B)" : "Narrow the list to its icons: more room for the drawing (Ctrl+B)"));
            navFold.Invalidate();
            FitNav();
        }

        private ToolStripButton screenButton;
        private ToolStripLabel screenPage;
        private FormWindowState stateBefore;
        private Rectangle boundsBefore;

        private void UpdateScreenPage()
        {
            PageButtons();
            if (screenPage == null) return;
            Page p = canvas.Page;
            screenPage.Visible = focusMode && p != null;
            if (p != null) screenPage.Text = p.Id + "   " + p.Title.Get(App.Lang);
            SetChecked(screenButton, focusMode);
        }

        /// <summary>F11: the sheet and the drawing tools on the whole screen - without the title bar, the menus, the tabs, the side
        /// list, the panels and the status line. Esc or F11 brings them back as they were.</summary>
        private void SetFocusMode(bool on)
        {
            if (on == focusMode) return;
            focusMode = on;
            SuspendLayout();
            header.Visible = status.Visible = pageTabs.Visible = !on;
            split.Panel1Collapsed = on;
            dock.CanPeek = on && view == "drawing";
            dock.Alone = on || view != "drawing";
            if (focusItem != null) focusItem.Checked = on;
            if (on)
            {
                stateBefore = WindowState;
                boundsBefore = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                Rectangle whole = Screen.FromControl(this).Bounds;
                WindowState = FormWindowState.Normal;         // a maximized window would leave the task bar free
                FormBorderStyle = FormBorderStyle.None;
                Bounds = whole;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = boundsBefore;
                WindowState = stateBefore;
            }
            ResumeLayout(true);
            LayoutHeader();
            UpdateScreenPage();
            if (on) canvas.ShowToast(L.T("Esc or F11: back to the window. PageUp / PageDown: the page before / after."));
        }

        // ================================================================== the pages

        /// <summary>Shows a page of the window: "home", "drawing", "devices", "wirenumbers", "translations" or "verify".</summary>
        private void ShowView(string key)
        {
            if (key != "home" && key != "drawing" && project == null) key = "home";
            if (focusMode && key != "drawing") SetFocusMode(false);
            if (key != "drawing" && spotlight != null) spotlight.End();
            Control show;
            if (key == "home") show = home;
            else if (key == "drawing") show = pageCard;
            else
            {
                ToolWindow w = WindowOf(key);
                ToolPage p;
                if (!toolPages.TryGetValue(key, out p))
                {
                    p = new ToolPage(key == "verify" ? "Problems" : w.Title) { Dock = DockStyle.Fill };
                    p.Beside.Click += delegate { ShowView("drawing"); w.Show(); if (w.DockedAt == DockSpot.Bottom) dock.EnsureBottomHeight(320); };
                    w.Closed += delegate { if (view == key) ShowView("drawing"); };
                    w.LeavesPage += delegate { p.GiveKeys(); };
                    toolPages[key] = p;
                    views.Controls.Add(p);
                }
                Hold(true);
                w.AsPage(p.Body);
                p.TakeKeys(w.Content);
                show = p;
            }
            bool changed = view != key;
            view = key;
            views.SuspendLayout();
            show.Visible = true;
            show.BringToFront();
            foreach (Control c in views.Controls) if (c != show) c.Visible = false;
            views.ResumeLayout();
            dock.CanPeek = focusMode && key == "drawing";
            dock.Alone = focusMode || key != "drawing";
            MarkNav();
            foreach (ToolStripItem i in status.Items) if (i != statusHint) i.Visible = key == "drawing";
            UpdateStatus();
            if (key == "drawing" && changed) canvas.Focus();
            if (key == "drawing") return;
            // the page is on the screen first, with what it had; then its table is looked through
            Hold(false);
            Update();
            System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
            if (key == "home") home.Fill();
            else if (key == "devices") devicesPanel.Fill();
            else if (key == "io") ioPanel.Fill();
            else if (key == "verify" && changed) verifyPanel.Run();
            else if (key == "wirenumbers") wirePanel.SetProject(project);
            else if (key == "translations") translationsPanel.Refill();
            SlowLog.Note("filling the page " + key, took.ElapsedMilliseconds);
        }

        private void Hold(bool on)
        {
            if (devicesPanel != null) devicesPanel.Held = on;
            if (ioPanel != null) ioPanel.Held = on;
            if (wirePanel != null) wirePanel.Held = on;
        }

        private static string PageHint(string key)
        {
            switch (key)
            {
                case "devices": return "Type a tag, description or part number: a new tag goes to every part of the device. Double-click: show it on the drawing.";
                case "io": return "Every PLC input and output with its device, wire and text: type here instead of on the sheets, also a device at a free terminal. Double-click: show it on the drawing.";
                case "wirenumbers": return "The numbers of the wires: those without one, those used twice, and new numbers for them.";
                case "translations": return "The texts of the drawings in every language. A key can be put on the page or dragged onto it.";
                default: return "What the check found, with suggested corrections. Double-click: show the place on the drawing.";
            }
        }

        private ToolWindow WindowOf(string key)
        {
            switch (key)
            {
                case "devices": MakeDevices(); return devicesWindow;
                case "io": MakeIo(); return ioWindow;
                case "wirenumbers": MakeWires(); return wireWindow;
                case "verify": MakeVerify(); return verifyWindow;
                default: return translationsWindow;
            }
        }

        /// <summary>Another project is shown: the counts in the list and Home are its own.</summary>
        private void ProjectChanged()
        {
            SetBadge("verify", 0);
            if (IsHandleCreated) BeginInvoke(new Action(delegate { CompareMachine(true); }));
            CountMissing();
            symbolsPanel.Fill();            // the project's own components are in the list too
            RefillHome();
        }

        private void RefillHome() { if (view == "home") home.Fill(); }

        /// <summary>How many texts of the drawing have no translation in one of the project's languages.</summary>
        private void CountMissing() { SetBadge("translations", project == null ? 0 : ProjectHome.MissingTexts(project).Count); }

        private void RunHomeAction(string what)
        {
            switch (what)
            {
                case "devices": ShowView("devices"); break;
                case "translations": ShowView("translations"); translationsPanel.ShowMissing(); break;
                case "verify": ShowView("verify"); break;
                case "drawing": ShowView("drawing"); break;
                case "add": AddPage(); ShowView("drawing"); break;
                case "save": Save(); home.Fill(); break;
                case "database": EditComponents(); break;
                case "lists": GenerateLists(); break;
                case "ai": AiRequest(); break;
                case "aihelp": AskAiForHelp(); break;
                case "history": ShowHistory(); break;
                case "properties": ProjectProperties(); home.Fill(); break;
                case "preview": Print(false); break;
                case "new": NewProject(); break;
                case "open": OpenProjectDialog(); break;
                case "plcio": PlcIoPages(); break;
            }
        }
    }

    /// <summary>A table with keys of its own: they stand beside the title when it is a page, as on the Automation Suite's pages, and under the
    /// table when it is beside the drawing.</summary>
    public interface IPageKeys { FlowLayoutPanel Keys { get; } }

    /// <summary>A page that holds one of the program's tables whole: its title (a line about it is in the footnote), its keys and the button that
    /// puts the table beside the drawing instead.</summary>
    public class ToolPage : Panel
    {
        public readonly Panel Body = new Panel { Padding = new Padding(4, 0, 0, 0) };
        public readonly Button Beside;
        private readonly Panel head = new Panel { Height = 48 };
        private readonly string title;

        public ToolPage(string title)
        {
            this.title = title;
            BackColor = Theme.Window;
            head.BackColor = Theme.Window;
            Body.BackColor = Theme.Window;
            Beside = Ui.IconBtn("dock_bottom", L.T("Beside the drawing"), null, 170);
            head.Controls.Add(Beside);
            head.Resize += delegate { Arrange(); };
            head.Paint += delegate(object s, PaintEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Theme.Window)) e.Graphics.FillRectangle(b, head.ClientRectangle);
                TextRenderer.DrawText(e.Graphics, L.T(this.title), Theme.PageTitle, new Point(10, 6), Theme.Text, TextFormatFlags.NoPrefix);
            };
            Ui.Add(this, head, DockStyle.Top);
            Ui.Add(this, Body, DockStyle.Fill);
        }

        public void Retitle()
        {
            Beside.Text = L.T("Beside the drawing");
            Beside.Image = Icons.Get("dock_bottom", 20);
            Beside.Width = TextRenderer.MeasureText(Beside.Text, Theme.FontBold).Width + 64;
            Arrange();
        }

        private const int Row = 48;
        private FlowLayoutPanel keys;
        private Control owner;
        private bool arranging;

        public void TakeKeys(Control table)
        {
            IPageKeys k = table as IPageKeys;
            if (k == null || keys != null) { Arrange(); return; }
            owner = table;
            keys = k.Keys;
            keys.AutoSize = false;
            keys.Dock = DockStyle.None;
            head.Controls.Add(keys);
            keys.Layout += KeysChanged;
            Arrange();
        }

        public void GiveKeys()
        {
            if (keys == null) return;
            FlowLayoutPanel k = keys;
            keys = null;
            k.Layout -= KeysChanged;
            k.Dock = DockStyle.Bottom;
            k.WrapContents = true;
            k.AutoSize = true;
            owner.Controls.Add(k);                   // the last one is placed first: at the very bottom
            Arrange();
        }

        private void KeysChanged(object s, LayoutEventArgs e) { Arrange(); }

        /// <summary>The keys between the title and "Beside the drawing"; when the window is too narrow for them, in a second row.</summary>
        private void Arrange()
        {
            if (arranging) return;
            arranging = true;
            try
            {
                Beside.Location = new Point(Math.Max(300, head.Width - Beside.Width - 12), 7);
                if (keys == null) { head.Height = Row; return; }
                int x = TextRenderer.MeasureText(L.T(title), Theme.PageTitle).Width + 30, room = Beside.Left - x - 8;
                keys.WrapContents = false;
                bool one = keys.GetPreferredSize(new Size(20000, 0)).Width <= room;
                keys.WrapContents = !one;
                int h = one ? Row - 4 : keys.GetPreferredSize(new Size(Math.Max(200, head.Width - 12), 0)).Height;
                keys.Bounds = one ? new Rectangle(x, 0, room, h) : new Rectangle(4, Row - 2, Math.Max(200, head.Width - 12), h);
                head.Height = one ? Row : Row + h;
            }
            finally { arranging = false; head.Invalidate(); }
        }
    }
}
