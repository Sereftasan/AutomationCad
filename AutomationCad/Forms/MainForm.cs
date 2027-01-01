using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Drawing;

namespace AutomationCad.Forms
{
    public partial class MainForm : Form
    {
        private Project project;                                         // the active project
        private readonly List<Project> projects = new List<Project>();   // all open projects (shown in the Pages panel)
        private readonly HashSet<Project> collapsed = new HashSet<Project>();
        private readonly Dictionary<Project, Page> lastPage = new Dictionary<Project, Page>();
        private const int HeaderHeight = 38, PageRowHeight = 30;
        private readonly CadCanvas canvas = new CadCanvas();
        private readonly MenuStrip menu = new MenuStrip();
        private readonly ToolStrip toolbar = new ToolStrip();          // the icon row beside the menus: the project's commands
        private readonly ToolStrip drawBar = new ToolStrip();          // over the drawing: the drawing tools
        private ToolStrip toolTarget;                                  // the bar Tool() adds to
        private readonly StatusStrip status = new StatusStrip();
        private readonly ToolStripStatusLabel statusHint = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statusOptions = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statusPos = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statusSel = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel zoomLabel = new ToolStripStatusLabel();
        private readonly ZoomSlider zoomSlider = new ZoomSlider();
        private ChipButton snapChip, gridChip;
        private static readonly Font StatusFont = new Font("Segoe UI", 9f);

        // the window: cards on the window background
        private readonly CardHost host = new CardHost();
        private readonly Card pageCard = new Card();
        private readonly PageTabStrip pageTabs = new PageTabStrip();
        private readonly PropertiesPanel propsPanel;

        // the menu row: command search, option selector, drawing language, theme, settings
        private readonly SearchBox commandBox = new SearchBox();
        private readonly CommandPopup commandPopup = new CommandPopup();
        private ToolStripControlHost commandHost;
        private PillButton optionsPill, langPill;
        private ToolStripButton xrefButton;
        private const int ToolIcon = 20;

        // side panels
        private readonly Panel pagesPanel = new Panel();
        private readonly ToolStrip pagesBar = new ToolStrip();
        private readonly ListBox pageList = new ListBox();
        private readonly SymbolsPanel symbolsPanel = new SymbolsPanel();
        private readonly TranslationsPanel translationsPanel = new TranslationsPanel();
        private readonly PropertyGrid props = new PropertyGrid();
        private readonly OptionsPanel optionsPanel;
        private DockManager dock;

        private readonly Dictionary<CadTool, ToolStripButton> toolButtons = new Dictionary<CadTool, ToolStripButton>();
        private ToolStripButton gridButton, snapButton, namesButton, openEndsButton, duplicateButton;
        private ToolStripMenuItem duplicateMenuItem;
        private VerifyPanel verifyPanel;
        private ToolWindow verifyWindow, wireWindow;
        private WireNumbersPanel wirePanel;
        private FindPanel findPanel;
        private DevicesPanel devicesPanel;
        private ToolWindow findWindow, devicesWindow;
        private bool updatingUi, showPageNames;

        public MainForm()
        {
            Theme.Apply(this);
            Text = "AutomationCad";
            BackColor = Theme.Window;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1400, 860);
            MinimumSize = new Size(900, 560);
            WindowState = FormWindowState.Maximized;
            showPageNames = App.Settings.Bool("showPageNames", true);
            ToolStripManager.Renderer = new ModernRenderer();

            // ----- pages panel
            pagesPanel.BackColor = pageList.BackColor = Theme.Window;
            StyleBar(pagesBar);
            pageList.DrawMode = DrawMode.OwnerDrawVariable;
            pageList.IntegralHeight = false;
            pageList.BorderStyle = BorderStyle.None;
            pageList.MeasureItem += delegate(object s, MeasureItemEventArgs e)
            {
                e.ItemHeight = e.Index >= 0 && e.Index < pageList.Items.Count && pageList.Items[e.Index] is Project ? HeaderHeight : PageRowHeight;
            };
            pageList.DrawItem += DrawPageItem;
            pageList.SelectedIndexChanged += delegate { if (!updatingUi) PageListSelected(); };
            pageList.MouseDown += PageListMouseDown;
            pageList.DoubleClick += delegate
            {
                Project hp = pageList.SelectedItem as Project;
                if (hp != null) ToggleCollapse(hp); else if (pageList.SelectedItem is Page) PageProperties();
            };
            Ui.Add(pagesPanel, pagesBar, DockStyle.Top);
            Ui.Add(pagesPanel, pageList, DockStyle.Fill);

            // ----- symbols panel
            symbolsPanel.Place = delegate(string id) { ShowView("drawing"); if (canvas.Page != null) canvas.StartPlaceSymbol(id); };
            canvas.SymbolPlaced += delegate(string id) { symbolsPanel.NoteRecent(id); };
            symbolsPanel.GoTo = GoToUsage;
            symbolsPanel.LookAt = LookAtUse;
            symbolsPanel.Edit = EditComponent;
            canvas.PlaceRail = PlaceRail;
            symbolsPanel.UpdateOld = UpdateComponents;
            symbolsPanel.Retire = RetireComponent;
            symbolsPanel.GetProject = delegate { return project; };
            symbolsPanel.ExtraFolders = OtherProjectFolders;
            translationsPanel.GoTo = GoToUsage;
            translationsPanel.ExtraFolders = OtherProjectFolders;
            translationsPanel.PlaceKey = delegate(string key, string text) { ShowView("drawing"); if (canvas.Page != null) canvas.StartPlaceKey(key, text); };
            translationsPanel.Saved = delegate
            {
                CountMissing();
                FillLanguages();
                canvas.Invalidate();
                RefreshPages(canvas.Page);
                UpdateTitle();
            };

            // ----- properties panel: a header with the symbol preview, name, tag and place over the property list
            Theme.Style(props);
            props.PropertyValueChanged += delegate { canvas.CommitChange(); UpdateProperties(); };
            propsPanel = new PropertiesPanel(props) { EditPage = PageProperties };

            // ----- options panel
            optionsPanel = new OptionsPanel(canvas);
            optionsPanel.GetProject = delegate { return project; };
            optionsPanel.Verify = ShowVerify;
            optionsPanel.Export = ExportCombination;
            optionsPanel.OptionsChanged += delegate { OptionsChanged(); };

            BuildWindow();

            canvas.NewText = delegate(TextEntity t) { using (TextForm f = new TextForm(project, canvas.Page, t)) return f.ShowDialog(this) == DialogResult.OK; };
            canvas.AskSplitNumbers = delegate(string label, List<WireEntity> pieces)
            {
                using (SplitNumbersForm f = new SplitNumbersForm(project, canvas.Page, label, pieces)) f.ShowDialog(this);
            };
            canvas.ContextMenuRequested += ShowCanvasMenu;
            canvas.EditFields = EditFields;
            canvas.EditTable = EditTable;
            canvas.KeyDown += ToolKey;
            EscKey.Busy = c => c is CadCanvas && !((CadCanvas)c).Idle;
            canvas.EditWire = w => EditWires(new List<WireEntity> { w });
            canvas.FollowLink = place => GoToUsage(project.Folder, place.Page.Id, place.Symbol != null ? place.Symbol.Id : place.EntityId);
            canvas.ShowAllLinks = ShowAllLinks;
            canvas.Travel = Travel;
            canvas.EditText = EditText;
            canvas.EditSheet = delegate { ProjectProperties(); canvas.Focus(); };
            canvas.EditOther = delegate { dock.Activate("properties"); };
            canvas.ShowPins = App.Settings.Bool("showPins", true);
            SlowLog.Where = () => (project == null ? "" : ShortName(project)) + " \u00b7 " + view;
            canvas.AutoBreakWires = App.Settings.Bool("autoBreakWires", true);
            optionsPanel.GoToPage = delegate(Page pg) { if (pg != canvas.Page) RefreshPages(pg); };
            canvas.FollowWire = FollowWire;
            canvas.SelectionChanged += delegate { if (follow != null && follow.Visible && canvas.Selection.Count > 0) FollowNow(); };
            canvas.SelectionChanged += delegate { UpdateProperties(); if (canvas.Selection.Count == 1) symbolsPanel.Mark(canvas.Selection[0] as SymbolEntity); };
            canvas.PageChanged += delegate { KeepRails(); UpdateTitle(); pageTabs.Keep(); pageTabs.Invalidate(); besideTimer.Stop(); besideTimer.Start(); };
            besideTimer.Tick += delegate { besideTimer.Stop(); FollowBeside(); };
            canvas.ViewMoved += delegate { UpdateZoom(); };
            canvas.ToolChanged += delegate { UpdateToolButtons(); };
            canvas.PasteOther = delegate
            {
                // Ctrl+V on the drawing with a copied page on the clipboard: paste the page
                string text = null;
                try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
                catch (Exception) { return false; }
                if (!PageClip.IsPages(text)) return false;
                PastePage();
                return true;
            };
            canvas.CursorMoved += delegate
            {
                // runs on every mouse move: only the position changes (and a temporary message may have run out)
                if (statusMessage != null && DateTime.Now >= statusUntil) { statusMessage = null; UpdateStatus(); }
                else UpdatePosition();
            };

            BuildUi();
            CopyGrid.Say = t => SetStatus(t);

            Load += delegate
            {
                // open the projects that were open last time
                string last = App.Settings.Str("lastProject");
                List<string> open = App.GetList("openProjects");
                if (open.Count == 0 && last != "") open.Add(last);
                string sample = App.SampleFolder;
                if (StartRequest == null && !open.Any(f => File.Exists(Path.Combine(f, "project.json"))) && File.Exists(Path.Combine(sample, "project.json"))) open.Add(sample);
                Project activate = null;
                foreach (string folder in open)
                {
                    if (!File.Exists(Path.Combine(folder, "project.json"))) continue;
                    Project p = LoadProject(folder);
                    if (p == null) continue;
                    projects.Add(p);
                    if (SameFolder(folder, last)) activate = p;
                }
                Activate(activate ?? projects.FirstOrDefault(), null);
                ShowView(StartRequest == null ? "home" : "drawing");
                ActiveControl = StartRequest == null ? (Control)pageList : canvas;
                canvas.ZoomFit();
                UpdateZoom();
                if (App.Lib.Warnings.Count > 0)
                    Ui.Error(this, L.T("Some library files could not be read:") + "\n\n" + string.Join("\n", App.Lib.Warnings.Take(15)));
                if (StartRequest != null) Open(StartRequest);
                OpenRequest.Listen(delegate(OpenRequest r)
                {
                    try { BeginInvoke(new Action(delegate { Open(r); })); }
                    catch (InvalidOperationException) { /* the window is closing */ }
                });
            };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (!translationsPanel.ConfirmLeave(true) || !ConfirmCloseAll()) { e.Cancel = true; return; }
                SetFocusMode(false);
                HideCommandList();
                RichTip.HideTip();
                SaveOpenList();
                dock.Save();
            };
            Deactivate += delegate { HideCommandList(); RichTip.HideTip(); };
            Activated += delegate
            {
                if (!IsHandleCreated || project == null) return;
                BeginInvoke(new Action(delegate { CheckDisk(); CompareMachine(false); }));
            };
            Move += delegate { HideCommandList(); };
        }

        private static void StyleBar(ToolStrip bar)
        {
            bar.GripStyle = ToolStripGripStyle.Hidden;
            bar.BackColor = Theme.Window;
            bar.Renderer = new CardRenderer();
            bar.Padding = new Padding(4, 2, 4, 2);
        }

        // =================================================================
        //  Menus and toolbars (rebuilt when the program language changes)
        // =================================================================
        private ToolStripMenuItem Item(string text, EventHandler click, string icon = null, Keys shortcut = Keys.None, string shortcutText = null)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(L.T(text), Icons.Get(icon, 16), click);
            if (shortcut != Keys.None) item.ShortcutKeys = shortcut;
            if (shortcutText != null) item.ShortcutKeyDisplayString = shortcutText;
            return item;
        }

        private ToolStripMenuItem Sub(string text, params ToolStripItem[] items)
        {
            ToolStripMenuItem m = new ToolStripMenuItem(L.T(text));
            m.DropDownItems.AddRange(items);
            return m;
        }

        /// <summary>
        /// Button of the icon row or of the drawing tools: the icon. The rich tooltip
        /// shows the full name, the shortcut key and one line of help.
        /// </summary>
        private ToolStripButton Tool(string icon, string name, string shortName, EventHandler click, string key, string help)
        {
            ToolStripButton b = new ToolStripButton(L.T(shortName), Icons.Get(icon, ToolIcon), click) { ImageScaling = ToolStripItemImageScaling.None, Tag = icon };
            AddTool(b, name, key, help);
            return b;
        }

        private void AddTool(ToolStripItem b, string name, string key, string help)
        {
            b.Margin = new Padding(0);
            b.AutoToolTip = false;
            StyleToolItem(b);
            string title = L.T(name), h = L.T(help);
            RichTip.Attach(b, () => new[] { title, key ?? "", h });
            toolTarget.Items.Add(b);
        }

        private void StyleToolItem(ToolStripItem b)
        {
            b.AutoSize = false;
            b.ImageScaling = ToolStripItemImageScaling.None;
            b.DisplayStyle = ToolStripItemDisplayStyle.Image;
            int s = toolTarget == drawBar ? 32 : 36;
            b.Size = new Size(s, s);
        }

        private void Group() { toolTarget.Items.Add(new ToolStripSeparator { Margin = new Padding(3, 0, 3, 0) }); }

        /// <summary>A toggle or the active tool: soft-green background and the icon in the accent colour.</summary>
        private static void SetChecked(ToolStripButton b, bool on)
        {
            if (b == null) return;
            b.Checked = on;
            string icon = b.Tag as string;
            if (icon != null) b.Image = on ? Icons.Accent(icon, ToolIcon) : Icons.Get(icon, ToolIcon);
        }

        private ToolStripButton Small(ToolStrip bar, string icon, string name, EventHandler click)
        {
            ToolStripButton b = Theme.IconButton(icon, L.T(name), click, 20);
            bar.Items.Add(b);
            return b;
        }

        private void BuildUi()
        {
            // ----- menu bar
            menu.Items.Clear();
            ToolStripMenuItem recent = Sub("Recent Projects");
            foreach (string folder in App.GetList("recentProjects").Where(f => File.Exists(Path.Combine(f, "project.json"))).Take(12))
            {
                string f = folder;
                recent.DropDownItems.Add(new ToolStripMenuItem(f, null, delegate { OpenProject(f); }));
            }
            recent.Enabled = recent.DropDownItems.Count > 0;
            menu.Items.Add(Sub("&File",
                Item("New Project...", delegate { NewProject(); }, "new", Keys.Control | Keys.N),
                Item("Open Project...", delegate { OpenProjectDialog(); }, "open", Keys.Control | Keys.O),
                recent,
                Item("Save", delegate { Save(); }, "save", Keys.Control | Keys.S),
                Item("Save All", delegate { SaveAll(); }, "save_all", Keys.Control | Keys.Shift | Keys.S),
                Item("Save As...", delegate { SaveAs(); }, "save_as", Keys.F12),
                Item("Close Project", delegate { if (project != null) CloseProject(project); }, "close"),
                Item("Reload from Disk", delegate { Reload(true); }, "reload", Keys.F5),
                new ToolStripSeparator(),
                Item("Project Properties...", delegate { ProjectProperties(); }, "settings"),
                Item("Open Project Folder", delegate { if (project != null) OpenFolder(project.Folder); }, "folder"),
                Item("Version History...", delegate { ShowHistory(); }, "history"),
                new ToolStripSeparator(),
                Item("Print...", delegate { Print(false); }, "print", Keys.Control | Keys.P),
                Item("Save as PDF...", delegate { Print(true); }, "export", Keys.Control | Keys.Alt | Keys.P),
                Item("Export Bill of Materials (CSV)...", delegate { ExportBom(); }, "table"),
                Item("Export Page as DXF (AutoCAD)...", delegate { ExportDxf(false); }, "dxf"),
                Item("Export All Pages as DXF...", delegate { ExportDxf(true); }, "dxf"),
                Item("Export Shown Combination as Project...", delegate { ExportCombination(); }, "export"),
                new ToolStripSeparator(),
                Item("Exit", delegate { Close(); })));

            menu.Items.Add(Sub("&Edit",
                Item("Undo", delegate { canvas.Undo(); }, "undo", Keys.None, "Ctrl+Z"),
                Item("Redo", delegate { canvas.Redo(); }, "redo", Keys.None, "Ctrl+Y"),
                new ToolStripSeparator(),
                Item("Cut", delegate { canvas.CutSelection(); }, null, Keys.None, "Ctrl+X"),
                Item("Copy", delegate { canvas.CopySelection(); }, null, Keys.None, "Ctrl+C"),
                Item("Paste", delegate { PasteAny(); }, null, Keys.None, "Ctrl+V"),
                Item("Delete", delegate { canvas.DeleteSelection(); }, "delete", Keys.None, "Del"),
                Item("Select All", delegate { canvas.SelectAll(); }, null, Keys.None, "Ctrl+A"),
                new ToolStripSeparator(),
                Item("Find and Replace...", delegate { ShowFind(); }, "find", Keys.Control | Keys.F),
                Item("Select the Whole Potential", delegate { TraceSelectedWire(); }, "potential", Keys.Control | Keys.Shift | Keys.P),
                new ToolStripSeparator(),
                Item("Rotate Counter-clockwise", delegate { canvas.RotateSelection(false); }, "rotate_ccw", Keys.None, "Shift+R"),
                Item("Rotate Clockwise", delegate { canvas.RotateSelection(true); }, "rotate_cw", Keys.None, "R"),
                Item("Mirror Left / Right", delegate { canvas.MirrorSelection(); }, "mirror", Keys.None, "M"),
                Item("Flip Upside Down", delegate { canvas.FlipSelection(); }, "flip_v", Keys.None, "Shift+M"),
                new ToolStripSeparator(),
                Item("Create Component from Selection...", delegate { CreateSymbol(); }, "make_symbol"),
                Item("Explode Component (to change it)", delegate { ExplodeSymbol(); }, "explode"),
                Item("Save Selection as Macro...", delegate { SaveMacro(); }, "macro_save"),
                Item("Insert Macro...", delegate { InsertMacro(); }, "macro", Keys.Control | Keys.M),
                new ToolStripSeparator(),
                Item("Trim (cut away parts of lines and wires)", delegate { canvas.SetTool(CadTool.Trim); canvas.Focus(); }, "trim", Keys.None, "T"),
                AutoBreakItem()));

            menu.Items.Add(Sub("&Page",
                Item("Add Page...", delegate { AddPage(); }, "add"),
                Item("Copy Page", delegate { CopyPage(); }, "copy_page", Keys.None, L.T("Ctrl+C in the page list")),
                Item("Paste Page", delegate { PastePage(); }, "paste_page", Keys.None, L.T("Ctrl+V in the page list")),
                duplicateMenuItem = Item("Duplicate Page for an Option...", delegate { DuplicatePage(); }, "duplicate_page"),
                Item("Page Properties...", delegate { PageProperties(); }, "settings"),
                Item("Delete Page", delegate { DeletePage(); }, "delete"),
                new ToolStripSeparator(),
                Item("Move Up", delegate { MovePage(-1); }, "up"),
                Item("Move Down", delegate { MovePage(1); }, "down"),
                Item("Renumber Pages", delegate { RenumberPages(); }, "renumber")));

            menu.Items.Add(Sub("&View",
                Item("Home", delegate { ShowView("home"); }, "cube", Keys.None, "Ctrl+1"),
                Item("Drawing", delegate { ShowView("drawing"); }, "pages", Keys.None, "Ctrl+2"),
                Item("Devices", delegate { ShowView("devices"); }, "devices", Keys.None, "Ctrl+3"),
                Item("Inputs / Outputs", delegate { ShowView("io"); }, "plc", Keys.None, "Ctrl+4"),
                Item("Wire Numbers", delegate { ShowView("wirenumbers"); }, "wire_numbers", Keys.None, "Ctrl+5"),
                Item("Translations", delegate { ShowView("translations"); }, "translate", Keys.None, "Ctrl+6"),
                Item("Problems", delegate { ShowView("verify"); }, "warning", Keys.None, "Ctrl+7"),
                new ToolStripSeparator(),
                sideListItem = Item("Side List", delegate { ToggleSideList(); }, "dock_left", Keys.Control | Keys.B),
                Sub("Side Panels",
                    Item("Components", delegate { dock.Activate("symbols"); }, "symbols", Keys.None, "7"),
                    Item("Properties", delegate { dock.Activate("properties"); }, "properties", Keys.None, "F4"),
                    Item("Options", delegate { dock.Activate("options"); }, "options")),
                focusItem = Item("Full Screen", delegate { SetFocusMode(!focusMode); }, "float", Keys.F11),
                new ToolStripSeparator(),
                Item("Zoom to Fit", delegate { canvas.ZoomFit(); }, "zoom_fit", Keys.None, "F"),
                Item("Fit the Width", delegate { canvas.ZoomWidth(); }, "zoom_width", Keys.None, "W"),
                Item("Whole Sheet / Back to the Working Zoom", delegate { canvas.ToggleZoom(); }, null, Keys.None, "Z"),
                Item("Zoom In", delegate { canvas.ZoomBy(1.2f); }, null, Keys.None, "+"),
                Item("Zoom Out", delegate { canvas.ZoomBy(1 / 1.2f); }, null, Keys.None, "-"),
                WheelItem(),
                new ToolStripSeparator(),
                Item("Follow the Wire", delegate { FollowWire(); }, "potential", Keys.None, "G"),
                Item("Page Before", delegate { StepPage(-1); }, "page_before", Keys.None, "PageUp"),
                Item("Next Page", delegate { StepPage(1); }, "page_next", Keys.None, "PageDown"),
                new ToolStripSeparator(),
                Item("Show Grid", delegate { ToggleGrid(); }, "grid"),
                Item("Snap to Grid (2.5 mm)", delegate { ToggleSnap(); }, "snap"),
                pinsItem = Item("Show Connection Points", delegate { TogglePins(); }, "pins"),
                Item("Show Open Wire Ends", delegate { ToggleOpenEnds(); }, "open_ends"),
                XrefItem(),
                Item("Show Page Names", delegate { TogglePageNames(); }, "names"),
                new ToolStripSeparator(),
                ThemeItem()));

            menu.Items.Add(Sub("&Tools",
                Item("Check the Project", delegate { ShowVerify(); }, "verify", Keys.F8),
                Item("Problems One by One", delegate { ShowOneByOne(null); }, "find", Keys.Shift | Keys.F8),
                Item("Tidy up the Drawing...", delegate { TidyWires(); }, "check"),
                Item("Connection Numbers (used, free, twice)...", delegate { ShowNumbers(); }, "table", Keys.Control | Keys.T),
                Item("Renumber Devices...", delegate { RenumberDevices(); }, "renumber"),
                Item("Cables...", delegate { EditCables(); }, "cable"),
                new ToolStripSeparator(),
                Item("PLC Inputs / Outputs from a List...", delegate { PlcIoPages(); }, "plc"),
                Item("Parameter Table...", delegate { NewTable(); }, "table"),
                new ToolStripSeparator(),
                Item("Generate Lists (parts, terminals, wires, contents)...", delegate { GenerateLists(); }, "lists"),
                Item("Update Lists", delegate { UpdateLists(); }, "reload", Keys.F9)));

            menu.Items.Add(Sub("&Library",
                Item("Component Database...", delegate { EditComponents(); }, "database"),
                Item("Stock List...", delegate { using (StockForm f = new StockForm(false, "")) f.ShowDialog(this); }, "lists"),
                Item("Import Components (JSON / CSV)...", delegate { ImportComponents(); }, "ai_import"),
                new ToolStripSeparator(),
                Item("Update Components of this Drawing...", delegate { UpdateComponents(); }, "reload"),
                Item("Reload Library", delegate { ReloadLibrary(); }, "reload"),
                Item("Open Library Folder", delegate { OpenFolder(App.LibraryPath); }, "folder")));

            menu.Items.Add(Sub("&AI",
                Item("New AI Request...", delegate { AiRequest(); }, "ai_request", Keys.Control | Keys.R),
                Item("Import AI Response...", delegate { AiImport(); }, "ai_import", Keys.Control | Keys.I)));

            menu.Items.Add(Sub("&Help",
                Item("Manual", delegate { ShowManual(); }, "manual", Keys.F1),
                Item("Keyboard Shortcuts", delegate { ShowKeys(); }, "lists", Keys.Control | Keys.F1),
                Item("Ask an AI how to do it...", delegate { AskAiForHelp(); }, "ai_help"),
                new ToolStripSeparator(),
                Item("File Format Description", delegate { OpenFile(App.FormatDocFile); }, "pages"),
                Item("About", delegate
                {
                    Ui.Info(this, "AutomationCad\n\n" + L.T("CAD for machine automation: electrical and pneumatic drawings stored as simple JSON files that an AI can read and write.") +
                                  "\n\n" + L.T("Library:") + " " + App.LibraryPath);
                }, "help")));
            Theme.Roomy(menu.Items);
            foreach (ToolStripItem top in menu.Items) top.Padding = new Padding(8, 4, 8, 4);

            // ----- the icon row beside the menus: the project's commands, in the Automation Suite's order
            toolbar.SuspendLayout();
            toolbar.Items.Clear();
            toolTarget = toolbar;
            Tool("new", "New Project", "New", delegate { NewProject(); }, "Ctrl+N", "Make a new, empty project in a folder of its own.");
            Tool("open", "Open Project", "Open", delegate { OpenProjectDialog(); }, "Ctrl+O", "Open a project. It is added to the projects that are open.");
            Tool("save", "Save", "Save", delegate { Save(); }, "Ctrl+S", "Save the active project. Every save is also kept as a version.");
            Tool("save_as", "Save As", "Save As", delegate { SaveAs(); }, "F12", "Save the project under a new name in a folder of its own. The project it was made from stays as it was saved last.");
            Group();
            Tool("undo", "Undo", "Undo", delegate { canvas.Undo(); canvas.Focus(); }, "Ctrl+Z", "Undo the last change on this page.");
            Tool("redo", "Redo", "Redo", delegate { canvas.Redo(); canvas.Focus(); }, "Ctrl+Y", "Do the undone change again.");
            Group();
            Tool("find", "Find and Replace...", "Find", delegate { ShowFind(); }, "Ctrl+F", "Find tags, texts, wire numbers and parts in the project, and replace them.");
            Tool("devices", "Devices...", "Devices", delegate { ShowDevices(); }, "Ctrl+D", "Every device of the project: its places, part number and description.");
            Tool("wire_numbers", "Wire Numbers...", "Wire numbers", delegate { ShowWireNumbers(); }, null, "Number the wires that have no number yet.");
            Tool("translate", "Translations...", "Translations", delegate { EditTranslations(null); }, null, "Open the translations of the drawing texts.");
            Tool("lists", "Generate Lists (parts, terminals, wires, contents)...", "Lists", delegate { GenerateLists(); }, null, "Make the parts list, the terminal, wire and cable lists and the table of contents as pages of the project.");
            Tool("verify", "Check the Project", "Check", delegate { ShowVerify(); }, "F8", "Check the project for problems, with suggested corrections.");
            Group();
            Tool("ai_request", "AI Request", "Ask AI", delegate { AiRequest(); }, "Ctrl+R", "Make a prompt for an AI chat from your request and the project files.");
            Tool("ai_import", "Import AI Response", "AI import", delegate { AiImport(); }, "Ctrl+I", "Paste the answer of the AI and write the files it contains.");
            Group();
            ToolStripDropDownButton export = new ToolStripDropDownButton(L.T("Export"), Icons.Get("export", ToolIcon)) { ShowDropDownArrow = false, Tag = "export" };
            export.DropDownItems.Add(Item("Export Bill of Materials (CSV)...", delegate { ExportBom(); }, "table"));
            export.DropDownItems.Add(Item("Export Page as DXF (AutoCAD)...", delegate { ExportDxf(false); }, "dxf"));
            export.DropDownItems.Add(Item("Export All Pages as DXF...", delegate { ExportDxf(true); }, "dxf"));
            Theme.Roomy(export.DropDownItems);
            AddTool(export, "Export", null, "Export the bill of materials, or the pages as DXF files for AutoCAD.");
            Tool("print", "Print...", "Print", delegate { Print(false); }, "Ctrl+P", "The pages as they will be printed: print them or save them as a PDF file.");
            Group();
            Tool("history", "Version History...", "History", delegate { ShowHistory(); }, null, "Compare, restore or open the earlier saved versions.");
            Tool("help", "Manual", "Manual", delegate { ShowManual(); }, "F1", "How everything in the program works.");
            toolbar.ResumeLayout();

            // ----- the drawing tools over the page
            drawBar.SuspendLayout();
            drawBar.Items.Clear();
            toolButtons.Clear();
            toolTarget = drawBar;
            backButton = Tool("back", "Back", "Back", delegate { Travel(-1); }, "Alt+Left", "Back to the place you came from (also the mouse's back button).");
            forwardButton = Tool("forward", "Forward", "Forward", delegate { Travel(1); }, "Alt+Right", "Forward again.");
            backButton.Enabled = back.Count > 0;
            forwardButton.Enabled = forward.Count > 0;
            Group();
            // the page before / after in the project's order (the arrows above go through the places visited)
            pageBefore = Tool("page_before", "Page Before", "Before", delegate { StepPage(-1); canvas.Focus(); }, "PageUp", "The page before this one in the project. The zoom and the place stay.");
            pageCount = new ToolStripButton("") { DisplayStyle = ToolStripItemDisplayStyle.Text, Font = Theme.Font, ForeColor = Theme.Text, AutoToolTip = false, Margin = new Padding(0), Padding = new Padding(2, 0, 2, 0) };
            pageCount.Click += delegate { ShowPageMenu(drawBar.PointToScreen(new Point(pageCount.Bounds.X, drawBar.Height))); };
            RichTip.Attach(pageCount, () => new[] { L.T("Page"), "", L.T("Click: go to any page.") });
            drawBar.Items.Add(pageCount);
            pageNext = Tool("page_next", "Next Page", "Next", delegate { StepPage(1); canvas.Focus(); }, "PageDown", "The page after this one in the project. The zoom and the place stay.");
            Group();
            AddToolButton(CadTool.Select, "select", "Select", "Select", "1, Esc", "Click a part to select it, drag to move it. Drag over empty paper to select with a box.");
            AddToolButton(CadTool.Wire, "wire", "Wire", "Wire", "2", "Click the points of the wire. Right-click or Enter finishes, Esc cancels.");
            AddToolButton(CadTool.Line, "line", "Line", "Line", "3", "Click the points of the line. Right-click or Enter finishes, Esc cancels.");
            AddToolButton(CadTool.Rect, "rect", "Rectangle", "Rectangle", "4", "Click two opposite corners.");
            AddToolButton(CadTool.Circle, "circle", "Circle", "Circle", "5", "Click the centre, then a point on the circle.");
            AddToolButton(CadTool.Text, "text", "Text", "Text", "6", "Click where the text goes, then type it.");
            Tool("symbols", "Component", "Component", delegate { ShowComponents(); }, "7", "Open the components: double-click one or drag it onto the page. In full screen a second click puts them away.");
            Tool("table", "Parameter table...", "Parameters", delegate { NewTable(); }, null, "A table of parameters (an inverter's, a drive's) in one or more columns. Select the device first to put its tag in the title.");
            AddToolButton(CadTool.Trim, "trim", "Trim (cut away parts of lines and wires)", "Trim", "T", "Click the part of a line or wire to cut away, up to the next crossing.");
            Group();
            Tool("rotate_cw", "Rotate Clockwise", "Rotate right", delegate { canvas.RotateSelection(true); canvas.Focus(); }, "R", "Turn the selected parts 90° to the right.");
            Tool("mirror", "Mirror Left / Right", "Mirror", delegate { canvas.MirrorSelection(); canvas.Focus(); }, "M", "Mirror the selected parts left and right.");
            Tool("delete", "Delete", "Delete", delegate { canvas.DeleteSelection(); canvas.Focus(); }, "Del", "Delete the selected parts.");
            Group();
            Tool("make_symbol", "Create Component from Selection...", "Make component", delegate { CreateSymbol(); }, null, "Save the selected lines, wires and texts as a new library component.");
            Tool("explode", "Explode Component (to change it)", "Explode", delegate { ExplodeSymbol(); }, null, "Turn a placed component into lines and texts so it can be changed.");
            Group();
            Tool("zoom_fit", "Zoom to Fit", "Fit", delegate { canvas.ZoomFit(); }, "F", "Show the whole sheet. Z goes from the whole sheet to the zoom you worked with, at the mouse, and back.");
            Tool("zoom_width", "Fit the Width", "Width", delegate { canvas.ZoomWidth(); canvas.Focus(); }, "W", "The sheet as wide as the window: larger, the rest with the wheel (Ctrl) or the scroll bar.");
            gridButton = Tool("grid", "Show Grid", "Grid", delegate { ToggleGrid(); }, null, "Show or hide the grid dots.");
            snapButton = Tool("snap", "Snap to Grid (2.5 mm)", "Snap", delegate { ToggleSnap(); }, null, "Points jump to the 2.5 mm grid while you draw.");
            pinsButton = Tool("pins", "Show Connection Points", "Connections", delegate { TogglePins(); }, null, "The connection points of the components: a dot where a wire holds, a ring where nothing is connected. Stay on one with the mouse: it says where its wire leads.");
            openEndsButton = Tool("open_ends", "Show Open Wire Ends", "Open ends", delegate { ToggleOpenEnds(); }, null, "Red: terminals without a wire and wire ends that are not connected. An orange circle where a wire only looks connected. Right-click a component to leave a terminal open on purpose.");
            xrefButton = Tool("xref", "Show Cross-references", "Cross-refs", delegate { ToggleXrefs(); }, null, "Show under each component where the other parts of its device are.");
            BuildDrawBarEnd();
            SetChecked(gridButton, canvas.ShowGrid);
            SetChecked(snapButton, canvas.SnapEnabled);
            SetChecked(openEndsButton, canvas.ShowOpenEnds);
            SetChecked(pinsButton, canvas.ShowPins);
            SetChecked(xrefButton, Renderer.ShowXrefs);
            drawBar.ResumeLayout();
            BuildNav();
            LayoutHeader();

            // ----- pages panel toolbar
            pagesBar.Items.Clear();
            namesButton = Small(pagesBar, "names", "Show Page Names", delegate { TogglePageNames(); });
            namesButton.Checked = showPageNames;
            namesButton.Overflow = ToolStripItemOverflow.Never;
            pagesBar.Items.Add(new ToolStripSeparator());
            Small(pagesBar, "add", "Add Page...", delegate { AddPage(); });
            Small(pagesBar, "copy_page", "Copy Page", delegate { CopyPage(); });
            Small(pagesBar, "paste_page", "Paste Page (after the selected page)", delegate { PastePage(); });
            duplicateButton = Small(pagesBar, "duplicate_page", "Duplicate Page for an Option...", delegate { DuplicatePage(); });
            Small(pagesBar, "settings", "Page Properties...", delegate { PageProperties(); });
            Small(pagesBar, "delete", "Delete Page", delegate { DeletePage(); });
            pagesBar.Items.Add(new ToolStripSeparator());
            Small(pagesBar, "up", "Move Up", delegate { MovePage(-1); });
            Small(pagesBar, "down", "Move Down", delegate { MovePage(1); });
            Small(pagesBar, "renumber", "Renumber Pages", delegate { RenumberPages(); });

            BuildStatus();
            optionsPanel.Rebuild();
            dock.Retitle();
            FillLanguages();
            UpdateToolButtons();
            LoadSymbolTree();
            UpdateStatus();
        }

        private void AddToolButton(CadTool tool, string icon, string name, string shortName, string key, string help)
        {
            toolButtons[tool] = Tool(icon, name, shortName, delegate { canvas.SetTool(tool); canvas.Focus(); }, key, help);
        }

        // =================================================================
        //  Menu row, right end: command search, options, text language, theme, settings
        // =================================================================
        private ToolStripMenuItem ThemeItem()
        {
            ToolStripMenuItem item = new ToolStripMenuItem(L.T("Dark Colours"), Icons.Get("moon", 16), delegate { ToggleTheme(); }) { Checked = Theme.IsDark };
            return item;
        }

        private void ToggleTheme()
        {
            // after the menu click has finished: the menus are made again in the new colours
            BeginInvoke(new Action(delegate { Theme.SetDark(!Theme.IsDark); }));
        }

        private void AfterThemeChange()
        {
            BuildUi();
            RefillHome();
            symbolsPanel.Fill();
            canvas.Invalidate();
            host.Invalidate(true);
            pageList.Invalidate();
            Theme.FreshBars(this);
            UpdateProperties();
        }

        /// <summary>The selector of the shown option combination (the same as ticking options in the Options panel).</summary>
        private void FillOptionsPill()
        {
            optionsPill.DropDownItems.Clear();
            Project p = project;
            if (p == null || p.Options.Count == 0)
            {
                optionsPill.DropDownItems.Add(Item("No options yet - open the Options panel to add one", delegate { dock.Activate("options"); }, "add"));
                Theme.Roomy(optionsPill.DropDownItems);
                return;
            }
            bool editing = p.EditOption != "";
            ToolStripMenuItem all = Item("Show all options at once", delegate
            {
                if (p.EditOption != "") return;
                p.ShowAllOptions = !p.ShowAllOptions;
                optionsPanel.Reload();
                OptionsChanged();
            }, "show_all");
            all.Checked = p.ShowAllOptions;
            all.Enabled = !editing;
            optionsPill.DropDownItems.Add(all);
            optionsPill.DropDownItems.Add(new ToolStripSeparator());
            foreach (OptionDef o in p.Options.OrderBy(o => o.Group == "" ? 1 : 0).ThenBy(o => o.Group))
            {
                OptionDef od = o;
                string name = o.Name.Get(App.Lang);
                ToolStripMenuItem it = new ToolStripMenuItem(o.Id + (o.Group != "" ? "  [" + o.Group + "]" : "") + (name != "" ? "  -  " + name : ""), ColorDot(o.Color), delegate
                {
                    if (string.Equals(p.EditOption, od.Id, StringComparison.OrdinalIgnoreCase)) return;     // stays active while it is edited
                    p.SetOptionActive(od.Id, !p.ActiveOptions.Contains(od.Id));
                    optionsPanel.Reload();
                    OptionsChanged();
                });
                it.Checked = p.ActiveOptions.Contains(o.Id);
                optionsPill.DropDownItems.Add(it);
            }
            optionsPill.DropDownItems.Add(new ToolStripSeparator());
            optionsPill.DropDownItems.Add(Item("Options Panel", delegate { dock.Activate("options"); }, "options"));
            Theme.Roomy(optionsPill.DropDownItems);
        }

        private string OptionsText()
        {
            Project p = project;
            if (p == null || p.Options.Count == 0) return L.T("No options");
            if (p.ShowAllOptions) return L.T("All options");
            return p.ActiveOptions.Count == 0 ? L.T("Base (no option)") : string.Join(" + ", p.ActiveOptions.OrderBy(x => x));
        }

        private void UpdateOptionsPill()
        {
            if (optionsPill == null) return;
            string text = OptionsText();
            optionsPill.Text = text.Length > 28 ? text.Substring(0, 26) + "…" : text;
            optionsPill.Enabled = project != null;
        }

        // ----- command search (Ctrl+Q): finds any menu command
        private void SetupCommandSearch()
        {
            commandBox.Hint = "Ctrl+Q";
            commandBox.Box.TextChanged += delegate { UpdateCommandList(); };
            commandBox.Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                switch (e.KeyCode)
                {
                    case Keys.Down: commandPopup.MoveSelection(1); e.Handled = e.SuppressKeyPress = true; break;
                    case Keys.Up: commandPopup.MoveSelection(-1); e.Handled = e.SuppressKeyPress = true; break;
                    case Keys.PageDown: commandPopup.MoveSelection(8); e.Handled = e.SuppressKeyPress = true; break;
                    case Keys.PageUp: commandPopup.MoveSelection(-8); e.Handled = e.SuppressKeyPress = true; break;
                    case Keys.Enter:
                        e.Handled = e.SuppressKeyPress = true;
                        if (commandPopup.Visible && commandPopup.Current != null) RunCommand(commandPopup.Current);
                        break;
                    case Keys.Escape:
                        e.Handled = e.SuppressKeyPress = true;
                        commandBox.Box.Text = "";
                        HideCommandList();
                        canvas.Focus();
                        break;
                }
            };
            commandBox.Box.LostFocus += delegate { BeginInvoke(new Action(delegate { if (!commandBox.Box.Focused) HideCommandList(); })); };
            commandPopup.Chosen = RunCommand;
        }

        private void HideCommandList()
        {
            if (commandPopup.Visible) commandPopup.Hide();
        }

        private void RunCommand(CommandEntry c)
        {
            HideCommandList();
            commandBox.Box.Text = "";
            canvas.Focus();
            BeginInvoke(c.Run);
        }

        private static string CleanText(string s) { return (s ?? "").Replace("&&", "\u0001").Replace("&", "").Replace("\u0001", "&"); }

        private static string ShortcutOf(ToolStripMenuItem mi)
        {
            if (!string.IsNullOrEmpty(mi.ShortcutKeyDisplayString)) return mi.ShortcutKeyDisplayString;
            if (mi.ShortcutKeys == Keys.None) return "";
            try { return new KeysConverter().ConvertToString(mi.ShortcutKeys); }
            catch (Exception) { return ""; }
        }

        /// <summary>Every menu command, made from the menus themselves (so the list never goes out of date).</summary>
        private List<CommandEntry> AllCommands()
        {
            List<CommandEntry> list = new List<CommandEntry>();
            foreach (ToolStripItem top in menu.Items)
            {
                ToolStripMenuItem m = top as ToolStripMenuItem;
                if (m != null && m.Alignment == ToolStripItemAlignment.Left) Collect(m, CleanText(m.Text), list);
            }
            return list;
        }

        private static void Collect(ToolStripMenuItem m, string path, List<CommandEntry> list)
        {
            foreach (ToolStripItem i in m.DropDownItems)
            {
                ToolStripMenuItem mi = i as ToolStripMenuItem;
                if (mi == null || !mi.Available) continue;
                if (mi.HasDropDownItems) { Collect(mi, path + " › " + CleanText(mi.Text), list); continue; }
                if (!mi.Enabled) continue;
                ToolStripMenuItem target = mi;
                list.Add(new CommandEntry { Name = CleanText(mi.Text), Path = path, Shortcut = ShortcutOf(mi), Run = delegate { target.PerformClick(); } });
            }
        }

        private static bool Has(string text, string q)
        {
            return text.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void UpdateCommandList()
        {
            string q = commandBox.Box.Text.Trim();
            if (q == "" || !commandBox.Box.Focused) { HideCommandList(); return; }
            string[] words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            List<CommandEntry> hits = Places(q).Concat(AllCommands()
                .Where(c => words.All(w => Has(c.Name + " " + c.Path, w)))
                .GroupBy(c => c.Name + "|" + c.Path).Select(g => g.First())
                .OrderBy(c => c.Name.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0 : Has(c.Name, words[0]) ? 1 : 2)
                .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
                .Take(60).ToList();
            commandPopup.ShowList(commandBox, hits);
        }

        private List<Device> searchDevices;         // read when the search box gets the cursor, not at every letter

        /// <summary>The pages and devices of the project that the search box means: 12, 12.5, F15, a page's name.</summary>
        private List<CommandEntry> Places(string q)
        {
            List<CommandEntry> list = new List<CommandEntry>();
            Project p = project;
            if (p == null) return list;
            string[] at = q.Split('.', ',');
            int n;
            bool number = int.TryParse(at[0], out n);
            foreach (Page g in p.Pages)
            {
                Page page = g;
                int id;
                bool same = number && int.TryParse(g.Id, out id) && id == n || string.Equals(g.Id, q, StringComparison.OrdinalIgnoreCase);
                if (!same && (number || q.Length < 3 || !Has(g.Title.Get(App.Lang), q))) continue;
                list.Add(new CommandEntry { Name = L.T("Page") + " " + g.Id, Path = g.Title.Get(App.Lang), Shortcut = "", Run = delegate { ShowView("drawing"); RefreshPages(page); } });
                if (list.Count == 5) break;
            }
            if (q.Length < 2 || number) return list;
            if (searchDevices == null) searchDevices = DeviceTools.Build(p);
            foreach (Device d in searchDevices.Where(x => x.Parts.Count > 0 && !x.IsReference && x.Tag.StartsWith(q, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Tag.Length).ThenBy(x => x.Tag, StringComparer.OrdinalIgnoreCase).Take(6))
            {
                Xref.Place first = d.Parts[0];
                string what = d.Description != "" ? d.Description.Replace("\n", " ") : first.Symbol.Def != null ? first.Symbol.Def.Name.Get(L.Lang) : "";
                list.Add(new CommandEntry { Name = d.Tag, Path = first.Label + "  \u00b7  " + what, Shortcut = "", Run = delegate { GoToUsage(p.Folder, first.Page.Id, first.Symbol.Id); } });
            }
            return list;
        }

        private void FocusCommandSearch()
        {
            searchDevices = null;
            commandBox.Box.Focus();
            commandBox.Box.SelectAll();
        }

        // ----- page tabs: the recently visited pages over the drawing
        private void SetupPageTabs()
        {
            pageTabs.LabelOf = delegate(PageTab t, bool small)
            {
                string s = t.Page.Id;
                string title = t.Page.Title.Get(App.Lang);
                if (!small && showPageNames && title != "") s += " - " + title;
                if (t.Page.Modified) s += " *";
                if (projects.Count > 1 && t.Project != project) s = ShortName(t.Project) + " · " + s;
                return s;
            };
            pageTabs.TipOf = delegate(PageTab t) { return ShortName(t.Project) + " › " + t.Page.DisplayName; };
            pageTabs.TabSelected += GoToTab;
            pageTabs.TabClosed += CloseTab;
            pageTabs.AddClicked += ShowPageMenu;
        }

        /// <summary>The project's name; with its folder's when two open projects have the same name (a folder copied in the Explorer).</summary>
        private string ShortName(Project p)
        {
            if (p == null) return "";
            string folder = Path.GetFileName(p.Folder.TrimEnd('\\', '/'));
            if (p.Name == "") return folder;
            return projects.Any(x => x != p && string.Equals(x.Name, p.Name, StringComparison.CurrentCultureIgnoreCase)) && folder != p.Name ? p.Name + "  (" + folder + ")" : p.Name;
        }

        private void GoToTab(PageTab t)
        {
            if (t == null || !projects.Contains(t.Project) || !t.Project.Pages.Contains(t.Page)) return;
            t.Passing = false;
            if (t.Project != project) Activate(t.Project, t.Page);
            else if (t.Page != canvas.Page) RefreshPages(t.Page);
            canvas.Focus();
        }

        private void CloseTab(PageTab t)
        {
            if (!pageTabs.Closable) return;
            int i = pageTabs.Tabs.IndexOf(t);
            pageTabs.Tabs.Remove(t);
            if (t == pageTabs.Active)
            {
                pageTabs.Active = null;
                GoToTab(pageTabs.Tabs[Math.Max(0, Math.Min(i, pageTabs.Tabs.Count - 1))]);
            }
            pageTabs.Invalidate();
        }

        /// <summary>The + of the page tabs: a list of the pages of the open projects.</summary>
        private void ShowPageMenu(Point screen)
        {
            ContextMenuStrip m = new ContextMenuStrip { Renderer = new ModernRenderer() };
            foreach (Project p in projects)
            {
                Project owner = p;
                List<ToolStripItem> items = new List<ToolStripItem>();
                foreach (Page pg in p.Pages)
                {
                    Page target = pg;
                    ToolStripMenuItem it = new ToolStripMenuItem(pg.DisplayName, null, delegate { GoToTab(new PageTab { Project = owner, Page = target }); });
                    it.Checked = pg == canvas.Page;
                    items.Add(it);
                }
                if (projects.Count == 1) m.Items.AddRange(items.ToArray());
                else
                {
                    ToolStripMenuItem sub = new ToolStripMenuItem(ShortName(p), Icons.Get("folder", 16));
                    sub.DropDownItems.AddRange(items.ToArray());
                    m.Items.Add(sub);
                }
            }
            if (m.Items.Count == 0) m.Items.Add(new ToolStripMenuItem(L.T("No project is open")) { Enabled = false });
            Theme.Roomy(m.Items);
            m.Show(screen);
        }

        // =================================================================
        //  Status bar: position, toggle chips, selection, hint | options, text language, zoom
        // =================================================================
        private void BuildStatus()
        {
            status.Items.Clear();
            statusPos.Font = Theme.Mono;
            statusPos.ForeColor = Theme.SubText;
            statusPos.Margin = new Padding(2, 0, 10, 0);
            status.Items.Add(statusPos);
            snapChip = new ChipButton(L.T("Snap 2.5 mm"), delegate { ToggleSnap(); }) { ToolTipText = L.T("Snap to Grid (2.5 mm)") };
            gridChip = new ChipButton(L.T("Grid"), delegate { ToggleGrid(); }) { ToolTipText = L.T("Show Grid") };
            snapChip.Checked = canvas.SnapEnabled;
            gridChip.Checked = canvas.ShowGrid;
            status.Items.Add(snapChip);
            status.Items.Add(gridChip);
            statusSel.ForeColor = Theme.SubText;
            statusSel.Margin = new Padding(10, 0, 6, 0);
            status.Items.Add(statusSel);
            statusHint.Spring = true;
            statusHint.TextAlign = ContentAlignment.MiddleLeft;
            statusHint.ForeColor = Theme.SubText;
            status.Items.Add(statusHint);
            statusOptions.ForeColor = Theme.SubText;
            statusOptions.Margin = new Padding(8, 0, 8, 0);
            status.Items.Add(statusOptions);
            statusText.ForeColor = Theme.SubText;
            statusText.Margin = new Padding(4, 0, 10, 0);
            status.Items.Add(statusText);
            ToolStripButton minus = new ToolStripButton(null, Glyphs.Get("minus", 16, Theme.SubText), delegate { canvas.SetZoomPercent(canvas.ZoomPercent / 1.2f); })
                { ToolTipText = L.T("Zoom out"), Margin = new Padding(0, 3, 0, 3) };
            ToolStripButton plus = new ToolStripButton(null, Glyphs.Get("plus", 16, Theme.SubText), delegate { canvas.SetZoomPercent(canvas.ZoomPercent * 1.2f); })
                { ToolTipText = L.T("Zoom in"), Margin = new Padding(0, 3, 4, 3) };
            zoomLabel.Font = Theme.Mono;
            zoomLabel.ForeColor = Theme.SubText;
            zoomLabel.AutoSize = false;
            zoomLabel.Width = 54;
            zoomLabel.TextAlign = ContentAlignment.MiddleCenter;
            status.Items.Add(minus);
            status.Items.Add(zoomLabel);
            status.Items.Add(plus);
            status.Items.Add(new ToolStripControlHost(zoomSlider) { AutoSize = false, Size = new Size(110, 22), Margin = new Padding(2, 4, 4, 4), ToolTipText = L.T("Zoom") });
            UpdateZoom();
        }

        private void UpdateZoom()
        {
            float z = canvas.ZoomPercent;
            zoomLabel.Text = Math.Round(z).ToString("0") + " %";
            zoomSlider.Value = z;
        }

        private void ToggleXrefs()
        {
            Renderer.ShowXrefs = !Renderer.ShowXrefs;
            App.Settings["showXrefs"] = Renderer.ShowXrefs;
            App.SaveSettings();
            SetChecked(xrefButton, Renderer.ShowXrefs);
            canvas.Invalidate();
        }

        /// <summary>View > Show Cross-references: under each symbol, where the other parts of the same device are.</summary>
        private ToolStripMenuItem XrefItem()
        {
            Renderer.ShowXrefs = App.Settings.Bool("showXrefs", true);
            ToolStripMenuItem item = Item("Show Cross-references (page.column of the other parts of a device)", null, "xref");
            item.Checked = Renderer.ShowXrefs;
            item.Click += delegate
            {
                ToggleXrefs();
                item.Checked = Renderer.ShowXrefs;
            };
            return item;
        }

        // =================================================================
        //  Generated list pages (contents, parts, devices, terminals, wires)
        // =================================================================
        private void GenerateLists()
        {
            if (project == null) return;
            using (ListsForm f = new ListsForm(project))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                MakeLists(f.Kinds, f.Remove);
            }
        }

        /// <summary>Makes the lists the project already has again (after the drawings changed).</summary>
        private void UpdateLists()
        {
            if (project == null) return;
            List<string> have = Reports.Existing(project);
            if (have.Count == 0) { GenerateLists(); return; }
            MakeLists(have, new List<string>());
        }

        private void MakeLists(List<string> kinds, List<string> remove)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                Page keep = canvas.Page != null && canvas.Page.Generated == "" ? canvas.Page : null;
                foreach (Page old in project.Pages.Where(x => remove.Contains(x.Generated)).ToList()) project.RemovePage(old);
                List<Page> made = Reports.Generate(project, App.Lib, kinds, App.Lang);
                project.Modified = true;
                RefreshPages(keep ?? made.FirstOrDefault(x => x.Generated != "contents") ?? made.FirstOrDefault() ?? project.Pages.FirstOrDefault());
                UpdateTitle();
                SetStatus(made.Count == 0 ? L.T("There was nothing to list.")
                    : string.Format(L.T("{0} list page(s) made: {1}. Use Tools > Update Lists after the drawings change."), made.Count, string.Join(", ", made.Select(x => x.Id))));
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
            finally { Cursor = Cursors.Default; }
        }

        /// <summary>Library > Import Components: adds parts from a JSON file (the program's format) or a CSV / text table.</summary>
        private void ImportComponents()
        {
            using (OpenFileDialog d = new OpenFileDialog { Filter = L.T("Component lists") + " (*.json;*.csv;*.txt)|*.json;*.csv;*.txt|" + L.T("All files") + "|*.*", Title = L.T("Import Components") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ComponentImport.Result r = ComponentImport.FromFile(App.Lib, d.FileName);
                    if (r.Added + r.Completed == 0)
                    {
                        Ui.Info(this, string.Format(L.T("Nothing new: all {0} parts of the file are already in the component database."), r.Total));
                        return;
                    }
                    App.Lib.SaveComponents();
                    Ui.Info(this, string.Format(L.T("{0} parts added, {1} existing parts completed (empty fields filled), {2} unchanged."), r.Added, r.Completed, r.Total - r.Added - r.Completed));
                    canvas.Invalidate();
                }
                catch (Exception ex) { Ui.Error(this, L.T("The file could not be imported:") + "\n" + ex.Message); }
            }
        }

        private ToolStripButton pinsButton;
        private ToolStripMenuItem pinsItem;

        private void TogglePins()
        {
            canvas.ShowPins = !canvas.ShowPins;
            SetChecked(pinsButton, canvas.ShowPins);
            App.Settings["showPins"] = canvas.ShowPins;
            App.SaveSettings();
            canvas.Invalidate();
        }

        /// <summary>The Symbol button: the components beside the drawing, ready to search; in full screen a second click puts them away.</summary>
        private void ShowComponents()
        {
            if (view != "drawing") ShowView("drawing");
            if (focusMode) dock.TogglePeek("symbols"); else dock.Activate("symbols");
            if (dock.IsShown("symbols")) symbolsPanel.FocusSearch(); else canvas.Focus();
        }

        private void ToggleOpenEnds()
        {
            canvas.ShowOpenEnds = !canvas.ShowOpenEnds;
            SetChecked(openEndsButton, canvas.ShowOpenEnds);
            App.Settings["showOpenEnds"] = canvas.ShowOpenEnds;
            App.SaveSettings();
            canvas.Invalidate();
        }

        // =================================================================
        //  Own symbols
        // =================================================================
        private void CreateSymbol()
        {
            if (project == null || canvas.Page == null) return;
            SymbolDraft draft = canvas.CreateSymbolDraft();
            if (draft == null)
            {
                Ui.Info(this, L.T("First select the parts the component is made of (lines, wires, texts, components) on the drawing."));
                return;
            }
            if (draft.FromExplode == null)
                draft.Category = canvas.Page.Type == "pneumatic" ? "Pneumatic/User" : "Electrical/User";
            using (CreateSymbolForm f = new CreateSymbolForm(draft))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                ReloadLibrary();
                if (f.ReplaceSelection) canvas.ReplaceSelectionWithSymbol(draft);
                canvas.Invalidate();
                dock.Activate("symbols");
            }
        }

        /// <summary>A component of the library opened on its own sheet, to be changed.</summary>
        private void EditComponent(string id)
        {
            SymbolDef d = App.Lib.FindSymbol(id);
            if (d == null || d.FilePath == "") return;
            if (d.Retired && d.ReplacedBy != null) d = App.Lib.FindSymbol(d.ReplacedBy.Symbol) ?? d;
            using (ComponentEditForm f = new ComponentEditForm(d, project))
            {
                if (f.ShowDialog(this) != DialogResult.OK) { canvas.Invalidate(); return; }
                symbolsPanel.Refill();
                if (f.ProjectChanged) { RefreshPages(canvas.Page); UpdateTitle(); }
                canvas.Invalidate();
                SetStatus(f.Message);
                canvas.ShowToast(f.Message);
            }
        }

        /// <summary>Puts the library's present components in the place of this drawing's old ones.</summary>
        private void UpdateComponents()
        {
            if (project == null) return;
            if (SymbolUpdate.Find(project).Count == 0) { Ui.Info(this, L.T("This drawing has no old components.")); return; }
            using (ComponentUpdateForm f = new ComponentUpdateForm(project))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                canvas.ClearSelection();
                symbolsPanel.Refill();
                RefreshPages(canvas.Page);
                UpdateTitle();
                canvas.Invalidate();
                int done = f.Done.Sum(u => u.At.Count - u.Left), left = f.Done.Sum(u => u.Left);
                string text = string.Format(L.T("{0} places updated. Ctrl+Z takes it back page by page."), done);
                if (left > 0) text += "\n" + string.Format(L.T("{0} places keep the old component, because their wires could not follow: page {1}."), left,
                    string.Join(", ", f.Done.SelectMany(u => u.At).Where(x => x.Value.Def != null && x.Value.Def.Retired).Select(x => Xref.Short(x.Key.Id)).Distinct()));
                if (left > 0) Ui.Info(this, text); else canvas.ShowToast(text);
            }
        }

        private void RetireComponent(string id, bool retire)
        {
            SymbolDef d = App.Lib.FindSymbol(id);
            if (d == null) return;
            if (retire && !Ui.Confirm(this, string.Format(L.T("Take {0} off the list? Drawings that have it keep it. It can be put back: right-click a group > Show those taken off the list too."), d.Name.Get(L.Lang)))) return;
            try { ComponentStore.Retire(App.Lib, d, retire); }
            catch (Exception ex) { Ui.Error(this, ex.Message); return; }
            ReloadLibrary();
            symbolsPanel.Refill();
        }

        private void ExplodeSymbol()
        {
            if (!canvas.ExplodeSelection())
                Ui.Info(this, L.T("Select a placed component first. It is turned into lines and texts; change them, select them and use Create Component to save it again."));
        }

        private void ToggleGrid()
        {
            canvas.ShowGrid = !canvas.ShowGrid;
            SetChecked(gridButton, canvas.ShowGrid);
            if (gridChip != null) gridChip.Checked = canvas.ShowGrid;
            canvas.Invalidate();
        }

        private void ToggleSnap()
        {
            canvas.SnapEnabled = !canvas.SnapEnabled;
            SetChecked(snapButton, canvas.SnapEnabled);
            if (snapChip != null) snapChip.Checked = canvas.SnapEnabled;
        }

        private void TogglePageNames()
        {
            showPageNames = !showPageNames;
            namesButton.Checked = showPageNames;
            App.Settings["showPageNames"] = showPageNames;
            App.SaveSettings();
            pageList.Invalidate();
            pageTabs.Invalidate();
        }

        private void UpdateToolButtons()
        {
            foreach (KeyValuePair<CadTool, ToolStripButton> kv in toolButtons) SetChecked(kv.Value, kv.Key == canvas.Tool);
            UpdateStatus();
        }

        /// <summary>The drawing language selector of the menu row (globe + EN): the languages of the active project.</summary>
        private void FillLanguages()
        {
            List<string> langs = project != null ? project.Languages : new List<string> { "en", "tr" };
            if (langs.Count == 0) langs = new List<string> { "en" };
            if (!langs.Contains(App.Lang)) App.Lang = langs[0];
            if (langPill == null) return;
            langPill.DropDownItems.Clear();
            foreach (string l in langs)
            {
                string lang = l;
                ToolStripMenuItem it = new ToolStripMenuItem(lang.ToUpperInvariant(), null, delegate { SetDrawingLanguage(lang); }) { Checked = lang == App.Lang };
                langPill.DropDownItems.Add(it);
            }
            langPill.DropDownItems.Add(new ToolStripSeparator());
            langPill.DropDownItems.Add(Item("Translations...", delegate { EditTranslations(null); }, "translate"));
            Theme.Roomy(langPill.DropDownItems);
            langPill.Text = App.Lang.ToUpperInvariant();
            UpdateStatus();
        }

        private void SetDrawingLanguage(string lang)
        {
            if (lang == App.Lang) return;
            App.Lang = lang;
            FillLanguages();
            RefreshPages(canvas.Page);
            optionsPanel.Reload();
            canvas.Invalidate();
            pageTabs.Invalidate();
            UpdateTitle();
        }

        private void SetUiLanguage(string lang)
        {
            L.Load(lang);
            App.Settings["uiLanguage"] = lang;
            if (manualForm != null && !manualForm.IsDisposed) { manualForm.Text = L.T("Manual") + " - AutomationCad"; manualForm.LoadManual(); }
            App.SaveSettings();
            BeginInvoke(new Action(BuildUi));     // rebuild after the menu click has finished
            canvas.Invalidate();
        }

        /// <summary>A message in the status bar (until the next hint).</summary>
        private void SetStatus(string text)
        {
            statusMessage = text;
            statusUntil = DateTime.Now.AddSeconds(10);
            statusHint.Text = text;
            canvas.ShowToast(text);             // also over the drawing, where the eyes are
        }
        private string statusMessage;
        private DateTime statusUntil;

        private void UpdateStatus()
        {
            string hint;
            switch (canvas.Tool)
            {
                case CadTool.Wire:
                case CadTool.Line:
                    hint = L.T("Click to add points. Right-click or Enter: finish. Esc: cancel."); break;
                case CadTool.Rect: hint = L.T("Click two opposite corners. Esc: cancel."); break;
                case CadTool.Circle: hint = L.T("Click the center, then a point on the circle. Esc: cancel."); break;
                case CadTool.Text: hint = canvas.PlacingKey ? L.T("Click to place the text (it shows the translation of the drawing language). Esc or right-click: stop.") : L.T("Click where the text should be placed."); break;
                case CadTool.Symbol: hint = L.T("Click to place the component (a wire under it is cut at its pins). R: rotate, M: mirror, Esc or right-click: stop."); break;
                case CadTool.Table: hint = L.T("Click where the table goes. Esc or right-click: cancel."); break;
                case CadTool.Trim: hint = L.T("Click the part of a line or wire to cut away (up to the next crossing on both sides). Esc or right-click: stop."); break;
                default: hint = L.T("Click: select. Drag: move (connected wires follow). Right/middle drag: pan. W: fit the width, Z: whole sheet and back, F11: full screen, PageUp / PageDown: other page."); break;
            }
            // a page's own line is here, not under its name
            if (view != "drawing") hint = project == null ? "" : view != "home" ? L.T(PageHint(view))
                : string.Join("  \u00b7  ", new[] { project.Customer, project.Revision != "" ? L.T("Revision") + " " + project.Revision : "", project.Folder }.Where(s => !string.IsNullOrEmpty(s)));
            statusHint.Text = statusMessage != null && DateTime.Now < statusUntil ? statusMessage : hint;
            // a page is duplicated only for option variants: the button is there when the project has options
            bool hasOptions = project != null && project.Options.Count > 0;
            if (duplicateButton != null) duplicateButton.Visible = hasOptions;
            if (duplicateMenuItem != null) duplicateMenuItem.Visible = hasOptions;
            statusOptions.Text = hasOptions ? L.T("Options:") + " " + OptionsText() : "";
            statusOptions.Visible = hasOptions && view == "drawing";
            statusText.Text = L.T("Text:") + " " + App.Lang.ToUpperInvariant();
            int n = canvas.Selection.Count;
            statusSel.Text = n == 0 ? "" : string.Format(L.T("{0} selected"), n);
            UpdateOptionsPill();
            UpdatePosition();
        }

        private void UpdatePosition()
        {
            statusPos.Text = canvas.Page == null ? "" :
                "X " + canvas.CursorPosition.X.ToString("0.0").PadLeft(6) + "  Y " + canvas.CursorPosition.Y.ToString("0.0").PadLeft(6) + " mm";
        }

        /// <summary>Title bar: project › drawing type › page — AutomationCad.</summary>
        private void UpdateTitle()
        {
            if (project == null) { Text = "AutomationCad"; return; }
            string name = ShortName(project) + (project.AnyModified ? " *" : "");
            Page pg = canvas.Page;
            string page = "";
            if (pg != null)
            {
                string type = pg.Type == "electrical" ? L.T("Electrical") : pg.Type == "pneumatic" ? L.T("Pneumatic") : "";
                string title = pg.Title.Get(App.Lang);
                page = (type != "" ? "  ›  " + type : "") + "  ›  " + pg.Id + (title != "" ? " - " + title : "");
            }
            Text = name + page + "  —  AutomationCad";
        }

        private void UpdateProperties()
        {
            props.SelectedObjects = canvas.Selection.Count > 0 ? canvas.Selection.Cast<object>().ToArray() : null;
            propsPanel.ShowSelection(project, canvas.Page, canvas.Selection);
            int n = canvas.Selection.Count;
            statusSel.Text = n == 0 ? "" : string.Format(L.T("{0} selected"), n);
        }

        /// <summary>Something about the options changed (active set, edit mode, definitions).</summary>
        private void OptionsChanged()
        {
            OptionView.Keep(project);
            pageList.Invalidate();
            pageTabs.Invalidate();
            canvas.Invalidate();
            UpdateProperties();
            UpdateStatus();
            UpdateTitle();
        }

        // =================================================================
        //  Page list (owner drawn: number, optional name, option marker)
        // =================================================================
        private Project ProjectOf(Page page)
        {
            return page == null ? null : projects.FirstOrDefault(p => p.Pages.Contains(page));
        }

        private static Rectangle CloseRect(Rectangle r) { return new Rectangle(r.Right - 28, r.Y + (r.Height - 22) / 2, 22, 22); }

        /// <summary>The "Options" line under a project in the project list: the options belong to that project.</summary>
        private class OptionsRow
        {
            public Project Owner;
        }

        private void DrawOptionsRow(Graphics g, Rectangle r, OptionsRow row, bool selected)
        {
            if (selected) Theme.FillRound(g, Theme.AccentSoft, new RectangleF(r.X + 3, r.Y + 2, r.Width - 6, r.Height - 4), 7);
            Image icon = Icons.Get("options", 16);
            if (icon != null) g.DrawImage(icon, r.X + 28, r.Y + (r.Height - 16) / 2, 16, 16);
            Project p = row.Owner;
            string active = string.Join(", ", p.Options.Where(o => p.ActiveOptions.Contains(o.Id)).Select(o => o.Id));
            string text = L.T("Options") + " (" + p.Options.Count + ")";
            int w = TextRenderer.MeasureText(text, Theme.Font).Width + 4;
            TextRenderer.DrawText(g, text, Theme.Font, new Rectangle(r.X + 50, r.Y, w, r.Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            string detail = p.Options.Count == 0 ? L.T("none - click to add machine variants") : active == "" ? L.T("none active") : active;
            TextRenderer.DrawText(g, detail, Theme.FontSmall, new Rectangle(r.X + 54 + w, r.Y, Math.Max(0, r.Width - 60 - w), r.Height), Theme.SubText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            using (Pen line = new Pen(Theme.Border)) g.DrawLine(line, r.X + 28, r.Bottom - 1, r.Right - 8, r.Bottom - 1);
        }

        private void DrawPageItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= pageList.Items.Count) return;
            object item = pageList.Items[e.Index];
            Graphics g = e.Graphics;
            Rectangle r = e.Bounds;
            using (SolidBrush back = new SolidBrush(Theme.Window)) g.FillRectangle(back, r);
            Project hp = item as Project;
            if (hp != null)
            {
                // project header: arrow (fold), name, close button
                bool activeProject = hp == project;
                if (activeProject) Theme.FillRound(g, Theme.Surface2, new RectangleF(r.X - 30, r.Y + 3, r.Width + 30 - 8, r.Height - 6), (r.Height - 6) / 2f);
                Glyphs.Draw(g, collapsed.Contains(hp) ? "right" : "down", new RectangleF(r.X + 8, r.Y + (r.Height - 14) / 2f, 14, 14), Theme.SubText);
                Image icon = Icons.Get("folder", 20);
                if (icon != null) g.DrawImage(icon, r.X + 24, r.Y + (r.Height - 20) / 2, 20, 20);
                string name = ShortName(hp) + (hp.AnyModified ? " *" : "");
                TextRenderer.DrawText(g, name, Theme.FontBold, new Rectangle(r.X + 50, r.Y, r.Width - 50 - 32, r.Height), activeProject ? Theme.AccentText : Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                Glyphs.Draw(g, "close", Rectangle.Inflate(CloseRect(r), -4, -4), Theme.SubText);
                return;
            }
            OptionsRow orow = item as OptionsRow;
            if (orow != null) { DrawOptionsRow(g, r, orow, (e.State & DrawItemState.Selected) != 0); return; }
            Page page = item as Page;
            Project owner = ProjectOf(page);
            if (page == null || owner == null) return;
            if ((e.State & DrawItemState.Selected) != 0)
                Theme.FillRound(g, Theme.AccentSoft, new RectangleF(r.X - 30, r.Y + 2, r.Width + 30 - 8, r.Height - 4), (r.Height - 4) / 2f);

            bool active = owner.PageActive(page);
            bool picked = (e.State & DrawItemState.Selected) != 0;
            Color textColor = picked ? (Theme.IsDark ? Theme.OnAccentSoft : Theme.AccentText) : active ? Theme.Text : Theme.Blend(Theme.SubText, Theme.Window, 0.45f);
            int indent = 28;
            int idWidth = Math.Max(40, TextRenderer.MeasureText(page.Id, Theme.FontBold).Width + 6);
            TextRenderer.DrawText(g, page.Id, Theme.FontBold, new Rectangle(r.X + indent, r.Y, idWidth, r.Height), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            int right = r.Right - 6;
            if (page.Opt != "")
            {
                // coloured dot + option name for pages that exist only with an option
                OptionDef o = owner.FindOption(OptionExpr.Primary(page.Opt));
                Color c = o != null ? Renderer.ParseColor(o.Color, Theme.SubText) : Theme.SubText;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, right - 12, r.Y + r.Height / 2 - 4, 8, 8);
                right -= 16;
                if (showPageNames)
                {
                    int w = Math.Min(90, TextRenderer.MeasureText(page.Opt, Theme.FontSmall).Width + 4);
                    TextRenderer.DrawText(g, page.Opt, Theme.FontSmall, new Rectangle(right - w, r.Y, w, r.Height), c,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                    right -= w + 4;
                }
            }
            if (showPageNames)
                TextRenderer.DrawText(g, page.Title.Get(App.Lang) + (page.Modified ? " *" : ""), Theme.Font,
                    new Rectangle(r.X + indent + idWidth, r.Y, Math.Max(0, right - (r.X + indent + idWidth)), r.Height), active && !picked ? Theme.SubText : textColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        private void PageListMouseDown(object sender, MouseEventArgs e)
        {
            int i = pageList.IndexFromPoint(e.Location);
            if (i < 0 || i >= pageList.Items.Count) return;
            Rectangle r = pageList.GetItemRectangle(i);
            Project hp = pageList.Items[i] as Project;
            if (e.Button == MouseButtons.Left && hp != null)
            {
                if (CloseRect(r).Contains(e.Location)) { BeginInvoke(new Action(delegate { CloseProject(hp); })); return; }
                if (e.X < r.X + 24) { BeginInvoke(new Action(delegate { ToggleCollapse(hp); })); return; }
            }
            if (pageList.Items[i] is OptionsRow)
            {
                // the options of that project: make it the active project and show its options
                Project op = ((OptionsRow)pageList.Items[i]).Owner;
                BeginInvoke(new Action(delegate
                {
                    if (op != project) Activate(op, null);
                    dock.Activate("options");
                }));
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                pageList.SelectedIndex = i;
                ContextMenuStrip m = new ContextMenuStrip { Renderer = new ModernRenderer() };
                if (hp != null)
                {
                    m.Items.Add(Item("Save", delegate { SaveProject(hp); }, "save"));
                    m.Items.Add(Item("Save As...", delegate { SaveAs(hp); }, "save_as"));
                    m.Items.Add(Item("Project Properties...", delegate { ProjectProperties(); }, "settings"));
                    m.Items.Add(Item("Version History...", delegate { ShowHistory(); }, "history"));
                    m.Items.Add(Item("Open Project Folder", delegate { OpenFolder(hp.Folder); }, "folder"));
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Item("Close Project", delegate { CloseProject(hp); }, "close"));
                }
                else
                {
                    m.Items.Add(Item("Page Properties...", delegate { PageProperties(); }, "settings"));
                    m.Items.Add(Item("Add Page...", delegate { AddPage(); }, "add"));
                    m.Items.Add(Item("Copy Page", delegate { CopyPage(); }, "copy_page"));
                    m.Items.Add(Item("Paste Page", delegate { PastePage(); }, "paste_page"));
                    if (project != null && project.Options.Count > 0)
                        m.Items.Add(Item("Duplicate Page for an Option...", delegate { DuplicatePage(); }, "duplicate_page"));
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Item("Move Up", delegate { MovePage(-1); }, "up"));
                    m.Items.Add(Item("Move Down", delegate { MovePage(1); }, "down"));
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(Item("Delete Page", delegate { DeletePage(); }, "delete"));
                }
                Theme.Roomy(m.Items);
                m.Show(pageList, e.Location);
            }
        }

        private void ToggleCollapse(Project p)
        {
            if (!collapsed.Remove(p)) collapsed.Add(p);
            RefreshPages(canvas.Page != null && ProjectOf(canvas.Page) == p && collapsed.Contains(p) ? null : canvas.Page);
        }

        private void PageListSelected()
        {
            object item = pageList.SelectedItem;
            if (item is OptionsRow) return;                 // handled by the mouse click
            ShowView("drawing");
            Page page = item as Page;
            Project owner = page != null ? ProjectOf(page) : item as Project;
            if (owner != null && owner != project) { Activate(owner, page); return; }
            ShowSelectedPage();
        }

        // =================================================================
        //  Symbol list
        // =================================================================
        private void LoadSymbolTree()
        {
            symbolsPanel.Fill();
        }

        /// <summary>Folders of the open and the recently used projects (searched for uses of keys and symbols).</summary>
        private IEnumerable<string> OtherProjectFolders()
        {
            return projects.Select(p => p.Folder).Concat(App.GetList("recentProjects")).ToList();
        }

        // =================================================================
        //  Project
        // =================================================================
        private static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>Asks to save the active project; false = cancelled.</summary>
        private bool ConfirmDiscard() { return ConfirmDiscard(project); }

        private bool ConfirmDiscard(Project p)
        {
            if (p == null || !p.AnyModified) return true;
            DialogResult r = AskForm.Save(this, "AutomationCad", string.Format(L.T("Save the changes to the project '{0}'?"), p.Name));
            if (r == DialogResult.Cancel) return false;
            return r == DialogResult.No || SaveProject(p);
        }

        private bool ConfirmCloseAll()
        {
            List<Project> dirty = projects.Where(p => p.AnyModified).ToList();
            if (dirty.Count == 0) return true;
            DialogResult r = AskForm.Save(this, "AutomationCad", L.T("Save the changes to these projects?") + "\n\n" + string.Join("\n", dirty.Select(p => "  " + p.Name)));
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.No) return true;
            return dirty.All(SaveProject);
        }

        private void SaveOpenList()
        {
            App.SetList("openProjects", projects.Select(p => p.Folder));
            App.Settings["lastProject"] = project != null ? project.Folder : "";
            App.SaveSettings();
        }

        private void AddRecent(string folder)
        {
            List<string> recent = App.GetList("recentProjects").Where(f => !SameFolder(f, folder)).ToList();
            recent.Insert(0, folder);
            App.SetList("recentProjects", recent.Take(20));
        }

        /// <summary>Makes a project the active one (its options, languages and pages are shown) and shows a page of it.</summary>
        private void Activate(Project p, Page page)
        {
            if (p != project)
            {
                project = p;
                App.Project = p;
                canvas.HighlightOption = "";
                FillLanguages();
                optionsPanel.Reload();
                if (verifyWindow != null && verifyWindow.IsOpen) verifyPanel.Run();     // the lists are for the active project
                if (wireWindow != null && wireWindow.IsOpen) wirePanel.SetProject(p);
                translationsPanel.SetProject(p);
                ProjectChanged();
                SaveOpenList();
            }
            if (p != null && page == null)
            {
                Page last;
                page = lastPage.TryGetValue(p, out last) && p.Pages.Contains(last) ? last : p.Pages.FirstOrDefault();
            }
            RefreshPages(page);
            UpdateTitle();
            UpdateStatus();
        }

        private Project LoadProject(string folder)
        {
            try
            {
                Project p = Project.Load(folder);
                p.SeenFile = p.NewestFile();
                ProjectLink.Ensure(p);
                OptionView.Restore(p);
                AddRecent(folder);
                if (p.Warnings.Count > 0)
                    Ui.Error(this, L.T("The project was opened with warnings:") + "\n\n" + string.Join("\n", p.Warnings.Take(15)));
                return p;
            }
            catch (Exception ex)
            {
                Ui.Error(this, L.T("The project could not be opened:") + "\n" + ex.Message);
                return null;
            }
        }

        private void SetProject(Project p)
        {
            if (p == null) return;
            projects.Add(p);
            Activate(p, null);
            canvas.ZoomFit();
        }

        /// <summary>What the program was started with (a project, a page, a part), shown once the window is there.</summary>
        internal OpenRequest StartRequest;

        private OpenRequest waiting;

        /// <summary>Shows what another program (the Automation Suite) asks for: the project, its page and the part on it.</summary>
        private void Open(OpenRequest r)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (Application.OpenForms.Cast<Form>().Any(f => f.Modal && f.Visible))
            {
                // a dialog is open: it is finished first (the newest request counts)
                bool already = waiting != null;
                waiting = r;
                if (already) return;
                SetStatus(L.T("The drawing is opened when this window is closed."));
                Timer t = new Timer { Interval = 300 };
                t.Tick += delegate
                {
                    if (Application.OpenForms.Cast<Form>().Any(f => f.Modal && f.Visible)) return;
                    t.Dispose();
                    OpenRequest w = waiting;
                    waiting = null;
                    if (!IsDisposed && w != null) Open(w);
                };
                t.Start();
                return;
            }
            if (!File.Exists(Path.Combine(r.Folder, "project.json")))
            {
                Ui.Error(this, L.T("There is no AutomationCad project in this folder:") + "\n" + r.Folder);
                return;
            }
            OpenProject(r.Folder);
            Project p = projects.FirstOrDefault(x => SameFolder(x.Folder, r.Folder));
            if (p == null) return;                      // it could not be read: LoadProject said why
            CheckDisk();
            if (string.Equals(r.Page, "problems", StringComparison.OrdinalIgnoreCase)) { ShowView("verify"); SaveOpenList(); return; }
            if (string.Equals(r.Page, "io", StringComparison.OrdinalIgnoreCase))
            {
                // an input or output of the machine: X24@1
                ShowView("io");
                string[] at = (r.Entity ?? "").Split('@');
                int plc;
                if (at[0] != "") ioPanel.Select(at.Length > 1 && int.TryParse(at[1], out plc) ? plc : 1, at[0].ToUpperInvariant());
                SaveOpenList();
                return;
            }
            if (!string.IsNullOrEmpty(r.Page))
            {
                Page pg = p.Pages.FirstOrDefault(x => string.Equals(x.Id, r.Page, StringComparison.OrdinalIgnoreCase));
                if (pg == null) SetStatus(string.Format(L.T("{0} has no page {1}."), p.Name, r.Page));
                else GoToIssue(new Issue { PageId = pg.Id, EntityId = r.Entity ?? "" });
            }
            SaveOpenList();
        }

        /// <summary>Opens a project next to the ones already open (or shows it, when it is open already).</summary>
        private void OpenProject(string folder)
        {
            Project open = projects.FirstOrDefault(x => SameFolder(x.Folder, folder));
            if (open != null) { collapsed.Remove(open); Activate(open, null); return; }
            Project p = LoadProject(folder);
            if (p != null) SetProject(p);
        }

        /// <summary>Where the Open / New Project dialogs start (the drawings folder, C:\Kaban Files\Şemalar by default).</summary>
        private void ChooseProjectsFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog { Description = L.T("The folder your drawings are kept in (the Open and New Project dialogs start there)"), SelectedPath = App.ProjectsDir })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                App.Settings["projectsFolder"] = d.SelectedPath;
                App.SaveSettings();
            }
        }

        private void OpenProjectDialog()
        {
            using (OpenFileDialog d = new OpenFileDialog
            {
                Title = L.T("Open Project"),
                Filter = L.T("AutomationCad project") + " (*" + ProjectLink.Ext + ", project.json)|*" + ProjectLink.Ext + ";project.json",
                InitialDirectory = App.ProjectsDir
            })
                if (d.ShowDialog(this) == DialogResult.OK) OpenProject(Path.GetDirectoryName(d.FileName));
        }

        private void NewProject()
        {
            string name = InputBox.Show(this, L.T("New Project"), L.T("Project name:"), "");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            string folderName = string.Concat(name.Split(Path.GetInvalidFileNameChars()));
            using (FolderBrowserDialog d = new FolderBrowserDialog
            {
                Description = L.T("Choose the folder in which the project folder is created"),
                SelectedPath = App.ProjectsDir
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string folder = Path.Combine(d.SelectedPath, folderName);
                if (File.Exists(Path.Combine(folder, "project.json")))
                {
                    Ui.Error(this, L.T("A project already exists in this folder:") + "\n" + folder);
                    return;
                }
                try
                {
                    Project p = Project.Create(folder, name);
                    AddRecent(folder);
                    SetProject(p);
                }
                catch (Exception ex) { Ui.Error(this, ex.Message); }
            }
        }

        /// <summary>Saves a project; every save is also stored as a version (see Version History).</summary>
        private bool SaveProject(Project p)
        {
            if (p == null) return true;
            try
            {
                p.Save();
                p.SeenFile = p.NewestFile();
                try { History.Save(p, "", true); }
                catch { /* the drawing is saved; only the version could not be stored */ }
                UpdateTitle();
                pageList.Invalidate();
                SetStatus(string.Format(L.T("{0} saved."), p.Name != "" ? p.Name : Path.GetFileName(p.Folder)));
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(this, L.T("The project could not be saved:") + "\n" + ex.Message);
                return false;
            }
        }

        private bool Save() { return SaveProject(project); }

        private static Image LineSample(LineStyle s)
        {
            Bitmap b = new Bitmap(22, 16);
            using (Graphics g = Graphics.FromImage(b))
            using (Pen p = new Pen(Theme.Text, 2f))
            {
                if (s == LineStyle.Dashed) p.DashPattern = new[] { 2.5f, 1.4f };
                else if (s == LineStyle.DashDot) p.DashPattern = new[] { 3.5f, 1.2f, 1f, 1.2f };
                else if (s == LineStyle.Dotted) p.DashPattern = new[] { 1f, 1.2f };
                g.DrawLine(p, 0, 8, 22, 8);
            }
            return b;
        }

        private void SaveAs(Project p = null)
        {
            p = p ?? project;
            if (p == null) return;
            if (p != project) Activate(p, null);
            CheckDisk();                                    // what another program wrote meanwhile belongs to the copy too
            p = project;
            if (p == null) return;
            using (SaveAsForm f = new SaveAsForm(p))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                string from = p.Folder, was = ShortName(p);
                bool unsaved = p.AnyModified;
                try { p.SaveAs(f.Target, f.ProjectName, f.Stay); }
                catch (Exception ex) { Ui.Error(this, L.T("The project could not be saved:") + "\n" + ex.Message); return; }
                AddRecent(f.Target);
                ProjectLink.Note(f.Target, from, f.Stay || (f.Machines.Count > 0 && !f.Follow));
                if (f.Stay)
                {
                    AddRecent(from);
                    App.SaveSettings();
                    SetStatus(string.Format(L.T("Copy saved: {0}. You are still working in {1}."), f.Target, was));
                    return;
                }
                p.SeenFile = p.NewestFile();
                try { History.Save(p, string.Format(L.T("Saved as a new project from {0}"), from), false); } catch (Exception) { }
                List<string> not = new List<string>();
                if (f.Follow)
                {
                    Cursor = Cursors.WaitCursor;
                    try { foreach (MachineLink m in f.Machines) if (!m.Follow(from, p.Folder)) not.Add(m.Name); }
                    finally { Cursor = Cursors.Default; }
                }
                Page pg = canvas.Page;
                project = null;                             // everything shown is read for the new project
                Activate(p, pg);
                SetStatus(string.Format(unsaved ? L.T("You are working in {0} now. {1} stays as it was saved last, without the latest changes.") : L.T("You are working in {0} now. {1} stays as it was."), p.Name, was) +
                    (f.Follow && not.Count == 0 ? "  " + string.Format(L.T("The machine {0} uses it too."), string.Join(", ", f.Machines.Select(m => m.Name))) : ""));
                if (not.Count > 0) Ui.Error(this, string.Format(L.T("The Automation Suite could not change the machine {0}. Choose the new drawing in its Machine Properties."), string.Join(", ", not)));
            }
        }

        private void SaveAll()
        {
            foreach (Project p in projects.Where(x => x.AnyModified).ToList())
                if (!SaveProject(p)) return;
        }

        private void CloseProject(Project p)
        {
            if (!ConfirmDiscard(p)) return;
            int index = projects.IndexOf(p);
            projects.Remove(p);
            collapsed.Remove(p);
            lastPage.Remove(p);
            if (p == project)
            {
                Project next = projects.Count == 0 ? null : projects[Math.Min(index, projects.Count - 1)];
                if (next == null)
                {
                    project = null;
                    App.Project = null;
                    optionsPanel.Reload();
                    translationsPanel.SetProject(null);
                    RefreshPages(null);
                    UpdateTitle();
                }
                else Activate(next, null);
            }
            else RefreshPages(canvas.Page);
            SaveOpenList();
        }

        /// <summary>Reads the active project again from the disk (it keeps its place in the list and its option combination).</summary>
        private void Reload(bool ask)
        {
            if (ask && !ConfirmDiscard()) return;
            ReloadLibrary();
            if (project == null) return;
            string pageId = canvas.Page != null ? canvas.Page.Id : "";
            HashSet<string> activeBefore = new HashSet<string>(project.ActiveOptions);
            Project old = project;
            Project fresh = LoadProject(old.Folder);
            if (fresh == null) return;
            int index = projects.IndexOf(old);
            projects[index] = fresh;
            if (collapsed.Remove(old)) collapsed.Add(fresh);
            lastPage.Remove(old);
            fresh.ActiveOptions.Clear();
            foreach (string id in activeBefore) if (fresh.FindOption(id) != null) fresh.ActiveOptions.Add(id);
            project = null;          // force Activate to switch
            Activate(fresh, fresh.Pages.FirstOrDefault(p => p.Id == pageId));
            OptionsChanged();
        }

        private bool checkingDisk;

        /// <summary>
        /// Another program (the Automation Suite, an AI, a text editor) wrote the open drawing's files: the drawing is read again
        /// at once, or asked about when it has changes that are not saved. Looked at when the window comes to the front.
        /// </summary>
        private void CheckDisk()
        {
            if (project == null || checkingDisk || Application.OpenForms.Cast<Form>().Any(f => f.Modal && f.Visible)) return;
            DateTime now = project.NewestFile();
            if (now <= project.SeenFile) return;
            checkingDisk = true;
            try
            {
                project.SeenFile = now;
                if (project.AnyModified && AskForm.Pick(this, "AutomationCad", string.Format(L.T("Another program changed the files of {0}, and you have changes that are not saved. Reading them again loses yours; keeping yours overwrites its pages when you save."), project.Name),
                    "!", L.T("Read again"), L.T("Keep mine")) != 0) return;
                Reload(false);
                SetStatus(L.T("The drawing was changed by another program and has been read again."));
            }
            finally { checkingDisk = false; }
        }

        private void ReloadLibrary()
        {
            App.ReloadLibrary();
            LoadSymbolTree();
            canvas.Invalidate();
            if (App.Lib.Warnings.Count > 0)
                Ui.Error(this, L.T("Some library files could not be read:") + "\n\n" + string.Join("\n", App.Lib.Warnings.Take(15)));
        }

        private void ProjectProperties()
        {
            if (project == null) return;
            PropertyDialog.Show(this, L.T("Project Properties"), project, false);
            project.Modified = true;
            FillLanguages();
            RefreshPages(canvas.Page);
            canvas.Invalidate();
            UpdateTitle();
        }

        private void OpenFolder(string folder)
        {
            try { if (Directory.Exists(folder)) Process.Start("explorer.exe", "\"" + folder + "\""); }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        // =================================================================
        //  Keyboard: the usual Windows shortcuts work wherever the focus is
        // =================================================================
        /// <summary>The control that has the keyboard focus (the innermost one).</summary>
        private Control FocusedControl()
        {
            Control c = ActiveControl;
            while (true)
            {
                ContainerControl cc = c as ContainerControl;
                if (cc == null || cc.ActiveControl == null) break;
                c = cc.ActiveControl;
            }
            return c;
        }

        private static bool Within(Control c, Control parent)
        {
            for (; c != null; c = c.Parent) if (c == parent) return true;
            return false;
        }

        /// <summary>Does the focused control use Ctrl+C, Del ... itself (a text box, a table, the property list)?</summary>
        private static bool EditsText(Control c)
        {
            for (Control x = c; x != null; x = x.Parent)
                if (x is TextBoxBase || x is DataGridView || x is ComboBox || x is UpDownBase || x is PropertyGrid || x is WebBrowser) return true;
            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Q) || keyData == (Keys.Control | Keys.G)) { FocusCommandSearch(); return true; }       // commands, pages, devices
            Control focus = FocusedControl();
            if (spotlight != null && spotlight.On && view == "drawing" && !EditsText(focus) && spotlight.KeyPressed(keyData)) return true;
            if (GeneralKey(keyData, focus)) return true;
            if (view == "drawing" && !EditsText(focus) && canvas.Page != null)
            {
                if (keyData == Keys.Escape && focusMode && canvas.Idle) { SetFocusMode(false); return true; }
                if ((keyData == Keys.PageUp || keyData == Keys.PageDown) && !Within(focus, pageList)) { StepPage(keyData == Keys.PageUp ? -1 : 1); return true; }
            }
            if (focus == null || EditsText(focus) || focus == canvas) return base.ProcessCmdKey(ref msg, keyData);   // the drawing handles its own keys

            // ----- the project list: the shortcuts work on pages
            if (Within(focus, pageList))
            {
                switch (keyData)
                {
                    case Keys.Control | Keys.C: CopyPage(); return true;
                    case Keys.Control | Keys.V: PasteAny(); return true;
                    case Keys.Delete: if (pageList.SelectedItem is Page) DeletePage(); return true;
                    case Keys.F2: if (pageList.SelectedItem is Page) PageProperties(); else if (pageList.SelectedItem is Project) ProjectProperties(); return true;
                    case Keys.Alt | Keys.Up: MovePage(-1); return true;
                    case Keys.Alt | Keys.Down: MovePage(1); return true;
                }
            }

            // ----- anywhere else (side panels, toolbars): the shortcuts work on the drawing
            if (keyData == (Keys.Alt | Keys.Left) || keyData == (Keys.Alt | Keys.Right)) { Travel(keyData == (Keys.Alt | Keys.Left) ? -1 : 1); return true; }
            if (canvas.Page == null || view != "drawing") return base.ProcessCmdKey(ref msg, keyData);
            switch (keyData)
            {
                case Keys.Control | Keys.C: canvas.CopySelection(); return true;
                case Keys.Control | Keys.X: canvas.CutSelection(); return true;
                case Keys.Control | Keys.V: PasteAny(); return true;
                case Keys.Control | Keys.Z: canvas.Undo(); return true;
                case Keys.Control | Keys.Y:
                case Keys.Control | Keys.Shift | Keys.Z: canvas.Redo(); return true;
                case Keys.Control | Keys.A: canvas.SelectAll(); canvas.Focus(); return true;
                case Keys.Delete:
                    if (focus is TreeView || focus is ListBox) break;       // lists have their own meaning for Del
                    canvas.DeleteSelection(); return true;
                case Keys.Escape: canvas.Focus(); break;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>The keys that mean the same in every place of the window, as in other programs: tabs, pages, search.</summary>
        private bool GeneralKey(Keys k, Control focus)
        {
            Keys code = k & Keys.KeyCode;
            bool typing = EditsText(focus), drawing = view == "drawing";
            if ((k & Keys.Modifiers) == Keys.Control && code >= Keys.D1 && code <= Keys.D9)
            {
                List<string> ids = navButtons.Keys.Where(x => x != "ai").ToList();
                if (code - Keys.D1 < ids.Count) ShowView(ids[code - Keys.D1]);
                return true;
            }
            switch (k)
            {
                case Keys.Control | Keys.Tab:
                case Keys.Control | Keys.Shift | Keys.Tab:
                    if (!drawing) { ShowView("drawing"); return true; }
                    int n = pageTabs.Tabs.Count, i = pageTabs.Tabs.IndexOf(pageTabs.Active);
                    if (n > 1) GoToTab(pageTabs.Tabs[((i < 0 ? 0 : i) + (k == (Keys.Control | Keys.Tab) ? 1 : n - 1)) % n]);
                    return true;
                case Keys.Control | Keys.W:
                case Keys.Control | Keys.F4:
                    if (!drawing) ShowView("drawing"); else if (pageTabs.Active != null) CloseTab(pageTabs.Active);
                    return true;
                case Keys.Control | Keys.F:
                    // on a page with a table: its filter first
                    SmartGrid table = drawing || view == "home" ? null : TableOf(views);
                    return table != null && table.FocusFilter();
                case Keys.Control | Keys.D: ShowDevices(); return true;          // beside the drawing
                case Keys.Alt | Keys.Home: ShowView("home"); return true;
                case Keys.Control | Keys.H: ShowFind(); if (findPanel != null) findPanel.StartReplace(); return true;
                case Keys.F3:
                case Keys.Shift | Keys.F3:
                    if (findPanel == null || !findPanel.Step(k == Keys.F3 ? 1 : -1)) ShowFind();
                    return true;
                case Keys.F4: if (!drawing || typing) return false; dock.Activate("properties"); return true;
                case Keys.Control | Keys.Home:
                case Keys.Control | Keys.End:
                    if (!drawing || typing || project == null || project.Pages.Count == 0) return false;
                    RefreshPages(k == (Keys.Control | Keys.Home) ? project.Pages[0] : project.Pages[project.Pages.Count - 1]);
                    return true;
                case Keys.Escape:
                    if (drawing || view == "home" || focus is TextBoxBase && focus.Text != "" || focus is ComboBox || focus is IDataGridViewEditingControl) return false;
                    DataGridView grid = focus as DataGridView;
                    if (grid != null && grid.IsCurrentCellInEditMode) return false;
                    ShowView("drawing");
                    return true;
            }
            return false;
        }

        private static SmartGrid TableOf(Control c)
        {
            foreach (Control x in c.Controls)
            {
                if (!x.Visible) continue;
                SmartGrid g = x as SmartGrid ?? TableOf(x);
                if (g != null) return g;
            }
            return null;
        }

        /// <summary>The digits choose the drawing tools in the order they stand in the row.</summary>
        private void ToolKey(object sender, KeyEventArgs e)
        {
            if (e.Modifiers != Keys.None || canvas.Page == null) return;
            int n = e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D7 ? e.KeyCode - Keys.D1 : e.KeyCode >= Keys.NumPad1 && e.KeyCode <= Keys.NumPad7 ? e.KeyCode - Keys.NumPad1 : -1;
            if (n < 0) return;
            if (n == 6) ShowComponents(); else canvas.SetTool(new[] { CadTool.Select, CadTool.Wire, CadTool.Line, CadTool.Rect, CadTool.Circle, CadTool.Text }[n]);
            e.Handled = true;
        }

        private void ShowKeys()
        {
            using (KeysForm f = new KeysForm(new[]
            {
                new[] { L.T("Everywhere"),
                    "Esc|" + L.T("Closes, cancels, back to the drawing"), "Ctrl+Q / Ctrl+G|" + L.T("Go to a page, device, command"),
                    "Ctrl+1 / Ctrl+7|" + L.T("The pages of the side list"), "Ctrl+F|" + L.T("Find; in a table: its filter"), "Ctrl+H|" + L.T("Find and replace"),
                    "F3 / Shift+F3|" + L.T("Next / previous place found"), "Ctrl+S / Ctrl+P|" + L.T("Save / print"), "F1|" + L.T("The manual"), "Ctrl+F1|" + L.T("This card") },
                new[] { L.T("Pages"),
                    "PageUp / PageDown|" + L.T("Page before / after"), "Ctrl+Home / Ctrl+End|" + L.T("First / last page"), "Ctrl+Tab|" + L.T("Next open tab (Shift: previous)"),
                    "Ctrl+W|" + L.T("Close the tab"), "Alt+Left / Alt+Right|" + L.T("Back / forward (mouse too)"), "F11|" + L.T("Full screen") },
                new[] { L.T("Looking"),
                    "Plus / Minus|" + L.T("Zoom at the mouse (the wheel too)"), "F / Ctrl+0|" + L.T("Whole sheet (double-click the wheel)"), "W|" + L.T("Fit the width"),
                    "Z|" + L.T("Whole sheet and back"), "G|" + L.T("Follow the wire over the pages"), "F4|" + L.T("Properties"), "Ctrl+B|" + L.T("Side list narrow / wide") },
                new[] { L.T("Drawing"),
                    "1 / 2 / 3|" + L.T("Select, wire, line"), "4 / 5 / 6|" + L.T("Rectangle, circle, text"), "7|" + L.T("Components"), "T|" + L.T("Trim"),
                    "Space|" + L.T("The last tool or component again"), "Backspace|" + L.T("Takes back the last point of a line"), "Enter|" + L.T("Finishes a line") },
                new[] { L.T("Changing"),
                    "Enter / F2|" + L.T("Window of the selected part"), "\"" + L.T("Ctrl + pull") + "\"|" + L.T("Copies the parts"), "\"" + L.T("Shift + pull") + "\"|" + L.T("Moves them straight"),
                    "Esc|" + L.T("While pulling: everything as it was"), "Left / Up|" + L.T("Moves by a grid step"), "Shift+Left|" + L.T("... by four steps"), "Ctrl+Left|" + L.T("... by 0.5 mm"),
                    "R / M|" + L.T("Rotate / mirror (Shift: the other way)"), "Ctrl+Z / Ctrl+Y|" + L.T("Undo / redo") },
                new[] { L.T("Lists and checks"),
                    "F8|" + L.T("Verify the project"), "Shift+F8|" + L.T("Problems one by one"), "Ctrl+D|" + L.T("Devices"), "Ctrl+T|" + L.T("Connection numbers"), "Ctrl+M|" + L.T("Insert a macro"),
                    "F9|" + L.T("Update the lists"), "Ctrl+R / Ctrl+I|" + L.T("AI request / its answer") },
            })) f.ShowDialog(this);
        }

        /// <summary>Ctrl+V: pastes what is on the clipboard - copied pages as new pages, copied parts into the drawing.</summary>
        private void PasteAny()
        {
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
            catch (Exception) { /* clipboard busy: handled below as "nothing" */ }
            if (PageClip.IsPages(text)) PastePage();
            else if (canvas.Page != null) canvas.Paste();
            else SetStatus(L.T("Nothing to paste."));
        }

        private ManualForm manualForm;

        /// <summary>The manual (F1): a window that stays open beside the program.</summary>
        private void ShowManual()
        {
            if (manualForm == null || manualForm.IsDisposed)
            {
                manualForm = new ManualForm { AskAi = AskAiForHelp };
                Rectangle area = Screen.FromControl(this).WorkingArea;
                Size size = new Size(Math.Min(manualForm.Width, area.Width - 40), Math.Min(manualForm.Height, area.Height - 40));
                manualForm.Bounds = new Rectangle(area.Right - size.Width - 20, area.Top + 20, size.Width, size.Height);
                manualForm.Show(this);
            }
            manualForm.Activate();
        }

        /// <summary>Makes a prompt (manual + open project) so an AI chat can explain how to do something in the program.</summary>
        private void AskAiForHelp()
        {
            using (AiHelpForm f = new AiHelpForm(project)) f.ShowDialog(manualForm != null && !manualForm.IsDisposed && manualForm.ContainsFocus ? (IWin32Window)manualForm : this);
        }

        private void OpenFile(string file)
        {
            try
            {
                if (File.Exists(file)) Process.Start("notepad.exe", "\"" + file + "\"");
                else Ui.Error(this, L.T("File not found:") + "\n" + file);
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        // =================================================================
        //  Pages
        // =================================================================
        /// <summary>Rebuilds the list of open projects and their pages and shows the given page (of the active project).</summary>
        private void RefreshPages(Page select)
        {
            updatingUi = true;
            if (select != null && project != null && !project.Pages.Contains(select)) select = null;
            if (select != null) collapsed.Remove(project);
            KeepRails();
            int top = pageList.TopIndex;
            pageList.BeginUpdate();
            pageList.Items.Clear();
            foreach (Project p in projects)
            {
                pageList.Items.Add(p);
                if (collapsed.Contains(p)) continue;
                pageList.Items.Add(new OptionsRow { Owner = p });
                foreach (Page pg in p.Pages) pageList.Items.Add(pg);
            }
            if (select == null && project != null && !collapsed.Contains(project) && project.Pages.Count > 0) select = project.Pages[0];
            int index = select != null ? pageList.Items.IndexOf(select) : project != null ? pageList.Items.IndexOf(project) : -1;
            pageList.SelectedIndex = index;
            if (top < pageList.Items.Count) pageList.TopIndex = top;
            pageList.EndUpdate();
            updatingUi = false;
            pageTabs.Prune(t => projects.Contains(t.Project) && t.Project.Pages.Contains(t.Page));
            ShowSelectedPage();
        }

        private ToolStripButton pageBefore, pageNext, pageCount;

        private void PageButtons()
        {
            if (pageCount == null) return;
            int i = project == null || canvas.Page == null ? -1 : project.Pages.IndexOf(canvas.Page);
            pageCount.Text = i < 0 ? "" : canvas.Page.Id + " / " + project.Pages.Count;
            pageCount.Visible = i >= 0;
            pageBefore.Enabled = i > 0;
            pageNext.Enabled = i >= 0 && i < project.Pages.Count - 1;
        }

        /// <summary>The page before / after the open one (PageUp, PageDown); the zoom and the place stay.</summary>
        private void StepPage(int by)
        {
            if (project == null || canvas.Page == null) return;
            int i = project.Pages.IndexOf(canvas.Page) + by;
            if (i < 0 || i >= project.Pages.Count) { SetStatus(L.T(by < 0 ? "This is the first page." : "This is the last page.")); return; }
            paging = true;
            try { RefreshPages(project.Pages[i]); } finally { paging = false; }
        }
        private bool paging;

        /// <summary>View > the wheel scrolls the page and Ctrl+wheel zooms, as in a PDF reader; off (as before): the other way round.</summary>
        private ToolStripMenuItem WheelItem()
        {
            canvas.WheelScrolls = App.Settings.Bool("wheelScrolls");
            ToolStripMenuItem m = Item("Wheel Scrolls the Page (Ctrl+wheel zooms)", null);
            m.Checked = canvas.WheelScrolls;
            m.Click += delegate
            {
                canvas.WheelScrolls = m.Checked = !m.Checked;
                App.Settings["wheelScrolls"] = m.Checked;
                App.SaveSettings();
            };
            return m;
        }

        private void ShowSelectedPage()
        {
            Page p = pageList.SelectedItem as Page;
            if (p == null && project != null && pageList.SelectedItem == project)
            {
                Page last;
                p = lastPage.TryGetValue(project, out last) && project.Pages.Contains(last) ? last : project.Pages.FirstOrDefault();
            }
            if (p != null && (project == null || !project.Pages.Contains(p))) p = null;
            if (p != null) lastPage[project] = p;
            if (p != canvas.Page) Remember();
            if (p != canvas.Page || p == null || p.Snapshot == null) canvas.SetPage(project, p);
            else canvas.Invalidate();
            pageTabs.Visit(project, p, paging);
            UpdateProperties();
            UpdateStatus();
            UpdateTitle();
            UpdateScreenPage();
        }

        private bool EditPageProps(PageProps pp, Page existing)
        {
            while (true)
            {
                if (!PropertyDialog.Show(this, L.T("Page Properties"), pp)) return false;
                pp.Id = (pp.Id ?? "").Trim();
                pp.Option = (pp.Option ?? "").Trim();
                if (pp.Id == "" || pp.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    Ui.Error(this, L.T("The page number is empty or contains characters that are not allowed in file names."));
                    continue;
                }
                if (project.Pages.Any(p => p != existing && string.Equals(p.Id, pp.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    Ui.Error(this, L.T("This page number is already used."));
                    continue;
                }
                return true;
            }
        }

        private void AddPage()
        {
            if (project == null) return;
            PageType type = canvas.Page != null ? Geo.ParseEnum(canvas.Page.Type, PageType.Electrical) : PageType.Electrical;
            PageProps pp = new PageProps { Id = project.NextPageId(), Title = "", Type = type, Option = "" };
            if (!EditPageProps(pp, null)) return;
            Page page = new Page { Id = pp.Id, Type = pp.Type.ToString().ToLowerInvariant(), Opt = pp.Option, Modified = true };
            page.Title.Set(App.Lang, pp.Title);
            int at = canvas.Page != null ? project.Pages.IndexOf(canvas.Page) + 1 : project.Pages.Count;
            project.Pages.Insert(at, page);
            project.Modified = true;
            RefreshPages(page);
            UpdateTitle();
        }

        /// <summary>
        /// Copies the page for an option variant: when an option changes a page so much that both versions cannot be shown
        /// on one sheet, the page is drawn twice (005A / 005B) and each copy gets its option in the page properties.
        /// </summary>
        private void DuplicatePage()
        {
            Page src = canvas.Page;
            if (project == null || src == null || src.LoadError != null) return;
            if (project.Options.Count == 0)
            {
                Ui.Info(this, L.T("A page is duplicated for an option variant. This project has no options yet; to make a plain copy of the page use Copy Page and Paste Page."));
                return;
            }
            using (DuplicatePageForm f = new DuplicatePageForm(project, src))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                Page page = new Page();
                page.LoadJson(src.ToJson(), true);
                page.Title = src.Title.Clone();
                page.Modified = true;
                page.Opt = f.CopyOption;
                if (f.SourceOption != null) { src.Opt = f.SourceOption; src.Modified = true; }
                project.InsertPageAfter(src, page, true);
                optionsPanel.Reload();
                RefreshPages(page);
                UpdateTitle();
            }
        }

        /// <summary>Copies the page to the clipboard (as text), so it can be pasted into this or another project.</summary>
        private void CopyPage()
        {
            Page src = canvas.Page;
            if (project == null || src == null || src.LoadError != null) return;
            try
            {
                Clipboard.SetText(PageClip.Export(project, new[] { src }));
                SetStatus(string.Format(L.T("Page {0} copied. Select a page (in this or another project) and press Ctrl+V or Paste Page."), src.Id));
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        /// <summary>Pastes copied pages after the selected page; they get the next page numbers.</summary>
        private void PastePage()
        {
            if (project == null) return;
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
            catch (Exception ex) { Ui.Error(this, ex.Message); return; }
            if (!PageClip.IsPages(text)) { Ui.Info(this, L.T("There is no copied page on the clipboard. Use Copy Page first.")); return; }
            try
            {
                PageClip.Result r = PageClip.Import(project, text, canvas.Page);
                if (r.Pages.Count == 0) return;
                if (r.AddedOptions.Count > 0) optionsPanel.Reload();
                RefreshPages(r.Pages[0]);
                UpdateTitle();
                List<string> notes = new List<string>();
                if (r.AddedOptions.Count > 0) notes.Add(string.Format(L.T("Options added to the project: {0}"), string.Join(", ", r.AddedOptions)));
                if (r.AddedKeys.Count > 0) notes.Add(string.Format(L.T("Project texts added: {0}"), r.AddedKeys.Count));
                if (r.DifferentKeys.Count > 0) notes.Add(string.Format(L.T("These texts already exist here with another text; this project's text is used: {0}"), string.Join(", ", r.DifferentKeys)));
                SetStatus(string.Format(L.T("Pasted as page {0}."), string.Join(", ", r.Pages.Select(x => x.Id))) + (notes.Count > 0 ? "  " + string.Join("  ", notes) : ""));
                if (r.DifferentKeys.Count > 0) Ui.Info(this, string.Join("\n\n", notes));
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        private void PageProperties()
        {
            Page page = canvas.Page;
            if (project == null || page == null) return;
            PageProps pp = new PageProps { Id = page.Id, Title = page.Title.Get(App.Lang), Type = Geo.ParseEnum(page.Type, PageType.Other), Option = page.Opt };
            if (!EditPageProps(pp, page)) return;
            if (pp.Id != page.Id) project.ChangePageIds(new Dictionary<Page, string> { { page, pp.Id } });
            page.Title.Set(App.Lang, pp.Title);
            page.Type = pp.Type.ToString().ToLowerInvariant();
            page.Opt = pp.Option;
            project.Modified = true;
            page.Modified = true;
            canvas.SetPage(project, page);
            canvas.CommitChange();
            RefreshPages(page);
            UpdateTitle();
        }

        private void DeletePage()
        {
            Page page = canvas.Page;
            if (project == null || page == null) return;
            if (!Ui.Confirm(this, string.Format(L.T("Delete page {0}? The page file is removed when the project is saved."), page.Id))) return;
            int index = project.Pages.IndexOf(page);
            project.RemovePage(page);
            RefreshPages(project.Pages.Count > 0 ? project.Pages[Math.Min(index, project.Pages.Count - 1)] : null);
            UpdateTitle();
        }

        /// <summary>Moves the page; the two pages exchange their numbers, and page references in texts follow.</summary>
        private void MovePage(int delta)
        {
            Page page = canvas.Page;
            if (project == null || page == null || !project.MovePage(page, delta)) return;
            RefreshPages(page);
            canvas.SetPage(project, page);
            UpdateTitle();
        }

        private void RenumberPages()
        {
            if (project == null) return;
            if (!Ui.Confirm(this, L.T("Number all pages 001, 002, ... in their current order? Page references in texts and descriptions are updated too."))) return;
            Page page = canvas.Page;
            project.RenumberPages();
            RefreshPages(page);
            if (page != null) canvas.SetPage(project, page);
            UpdateTitle();
        }

        // =================================================================
        //  Options: verification and export
        // =================================================================
        private void ShowVerify()
        {
            if (project == null) return;
            MakeVerify();
            verifyPanel.Run();
            if (view != "drawing") { ShowView("verify"); return; }
            verifyWindow.Show();
            if (verifyWindow.DockedAt == DockSpot.Bottom) dock.EnsureBottomHeight(320);
        }

        private void MakeVerify()
        {
            if (verifyWindow == null)
            {
                verifyPanel = new VerifyPanel();
                verifyPanel.Check = delegate { return project != null ? Verifier.Run(project, App.Lib) : new List<Issue>(); };
                verifyPanel.GoTo = GoToIssue;
                verifyPanel.OneByOne = ShowOneByOne;
                verifyPanel.GetProject = delegate { return project; };
                verifyPanel.Changed = delegate
                {
                    canvas.ClearSelection();
                    optionsPanel.Reload();
                    RefreshPages(canvas.Page);
                    UpdateTitle();
                    canvas.Invalidate();
                };
                verifyPanel.RunCommand = delegate(string cmd) { if (cmd == "wire-numbers") ShowWireNumbers(); else if (cmd == "tidy") { TidyWires(); verifyPanel.Run(); } };
                verifyWindow = new ToolWindow(dock, this, "verify", "Problems", "verify", verifyPanel) { FloatSize = new Size(980, 460), DefaultSpot = DockSpot.Bottom };
                verifyPanel.CloseRequested = verifyWindow.Close;
                verifyPanel.Ran = delegate(int count) { verifyWindow.SetBadge(count > 0 ? count.ToString() : null); SetBadge("verify", count, true); };
            }
        }

        // ----- the problems one after the other on their sheets
        private Spotlight spotlight;

        private void ShowOneByOne(Issue first)
        {
            if (project == null) return;
            MakeVerify();
            if (spotlight == null)
            {
                spotlight = new Spotlight(canvas)
                {
                    GetProject = delegate { return project; },
                    Check = delegate { return Verifier.Run(project, App.Lib); },
                    Open = delegate(Page p) { bool was = paging; paging = true; try { RefreshPages(p); } finally { paging = was; } },       // one tab for all of them
                    AsList = ShowVerify,
                    Unhide = delegate(Entity e) { ShowHidden(e); },
                    RunCommand = delegate(string cmd) { verifyPanel.RunCommand(cmd); },
                    Changed = delegate { optionsPanel.Reload(); RefreshPages(canvas.Page); UpdateTitle(); }
                };
            }
            bool beside = view == "drawing" && verifyWindow.IsOpen;
            ShowView("drawing");
            if (beside) verifyWindow.Close();                    // the list is one key away (F8)
            Cursor = Cursors.WaitCursor;
            try { spotlight.Start(first); }
            finally { Cursor = Cursors.Default; }
        }

        /// <summary>A part hidden in the options shown now: everything is shown.</summary>
        private void ShowHidden(Entity e)
        {
            if (project.Visible(e.Opt) || project.EditOption != "") return;
            project.ShowAllOptions = true;
            optionsPanel.Reload();
            OptionsChanged();
        }

        private void GoToIssue(Issue issue)
        {
            if (project == null || issue.PageId == "") return;
            Page page = project.Pages.FirstOrDefault(p => p.Id == issue.PageId);
            if (page == null) return;
            ShowView("drawing");
            if (page != canvas.Page) RefreshPages(page);
            if (issue.EntityId != "")
            {
                // make sure the part is visible: show everything if it is hidden in the current combination
                Entity e = page.Entities.FirstOrDefault(x => x.Id == issue.EntityId);
                if (e != null) ShowHidden(e);
                canvas.SelectById(issue.EntityId);
            }
            canvas.Focus();
        }

        private void ExportCombination()
        {
            if (project == null) return;
            if (project.AnyModified && !Save()) return;
            string combo = project.ActiveOptions.Count == 0 ? "base" : string.Join("_", project.ActiveOptions.OrderBy(x => x));
            using (FolderBrowserDialog d = new FolderBrowserDialog
            {
                Description = L.T("Choose the folder in which the exported project folder is created"),
                SelectedPath = Path.GetDirectoryName(project.Folder.TrimEnd('\\', '/')) ?? App.ProjectsDir
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string folder = Path.Combine(d.SelectedPath, Path.GetFileName(project.Folder.TrimEnd('\\', '/')) + " - " + combo);
                if (File.Exists(Path.Combine(folder, "project.json")) &&
                    !Ui.Confirm(this, L.T("This folder already contains a project. Overwrite it?") + "\n" + folder)) return;
                try
                {
                    project.ExportCombination(folder);
                    Ui.Info(this, L.T("The combination was exported as a project without options:") + "\n" + folder);
                }
                catch (Exception ex) { Ui.Error(this, ex.Message); }
            }
        }

        // =================================================================
        //  Library editors
        // =================================================================
        private List<string> EditorLanguages()
        {
            List<string> langs = new List<string>(project != null ? project.Languages : new List<string> { "en", "tr" });
            if (!langs.Contains("en")) langs.Insert(0, "en");
            return langs;
        }

        private void EditComponents()
        {
            List<string> langs = EditorLanguages();
            List<string> headers = new List<string> { "Part No", "Manufacturer", "Category" };
            headers.AddRange(langs.Select(l => "Description (" + l + ")"));
            headers.Add("Specs");
            headers.Add("Symbol id");
            List<string[]> rows = new List<string[]>();
            foreach (Component c in App.Lib.Components)
            {
                List<string> r = new List<string> { c.PartNo, c.Manufacturer, c.Category };
                r.AddRange(langs.Select(l => c.Description.GetExact(l)));
                r.Add(c.Specs);
                r.Add(c.Symbol);
                rows.Add(r.ToArray());
            }
            using (TableEditorForm f = new TableEditorForm(L.T("Component Database"), headers.ToArray(), rows))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                Dictionary<string, Component> old = new Dictionary<string, Component>(StringComparer.OrdinalIgnoreCase);
                foreach (Component c in App.Lib.Components) old[c.PartNo] = c;
                App.Lib.Components.Clear();
                foreach (string[] r in f.Rows)
                {
                    if (r[0] == "") continue;
                    Component c = new Component { PartNo = r[0], Manufacturer = r[1], Category = r[2] };
                    Component prev;
                    if (old.TryGetValue(r[0], out prev)) c.Description = prev.Description.Clone();   // keeps languages that are not shown
                    for (int i = 0; i < langs.Count; i++) c.Description.Set(langs[i], r[3 + i]);
                    c.Specs = r[3 + langs.Count];
                    c.Symbol = r[4 + langs.Count];
                    App.Lib.Components.Add(c);
                }
                try { App.Lib.SaveComponents(); }
                catch (Exception ex) { Ui.Error(this, ex.Message); }
            }
        }

        /// <summary>Translation manager (shared and project keys, a side panel); focusKey selects a key.</summary>
        private void EditTranslations(string focusKey)
        {
            if (view != "drawing") ShowView("translations");
            else { translationsWindow.Show(); translationsPanel.Refill(); }
            if (!string.IsNullOrEmpty(focusKey))
            {
                translationsPanel.FocusKey(focusKey);
            }
        }

        /// <summary>Opens (if needed) a project, shows a page and selects a part on it.</summary>
        private void GoToUsage(string folder, string pageId, string entityId)
        {
            Project p = projects.FirstOrDefault(x => SameFolder(x.Folder, folder));
            if (p == null) { OpenProject(folder); p = projects.FirstOrDefault(x => SameFolder(x.Folder, folder)); }
            if (p == null) return;
            Page pg = p.Pages.FirstOrDefault(x => x.Id == pageId);
            ShowView("drawing");
            int before = back.Count;
            if (pg == canvas.Page) Remember();
            Activate(p, pg);
            if (!string.IsNullOrEmpty(entityId)) canvas.SelectById(entityId);
            if (back.Count > 0 && (back.Count > before || pg == canvas.Page)) canvas.BackText = "\u2190  " + string.Format(L.T("Back to page {0}"), Xref.Short(back[back.Count - 1].PageId));
        }

        // =================================================================
        //  Back and forward: the places that were shown before
        // =================================================================
        private class Spot { public Project Project; public string PageId, EntityId; public float[] View; }
        private readonly List<Spot> back = new List<Spot>(), forward = new List<Spot>();
        private ToolStripButton backButton, forwardButton;
        private bool travelling;

        private Spot Here()
        {
            return canvas.Page == null || canvas.ShownProject == null ? null : new Spot { Project = canvas.ShownProject, PageId = canvas.Page.Id, View = canvas.View, EntityId = canvas.Selection.Count == 1 ? canvas.Selection[0].Id : "" };
        }

        /// <summary>Keeps the place shown now, to come back to it (called before another one is shown).</summary>
        private void Remember()
        {
            if (travelling) return;
            canvas.BackText = "";
            Spot s = Here();
            if (s == null) return;
            back.Add(s);
            if (back.Count > 60) back.RemoveAt(0);
            forward.Clear();
            TravelButtons();
        }

        private void TravelButtons()
        {
            if (backButton != null) backButton.Enabled = back.Count > 0;
            if (forwardButton != null) forwardButton.Enabled = forward.Count > 0;
        }

        private void Travel(int way)
        {
            List<Spot> from = way < 0 ? back : forward, to = way < 0 ? forward : back;
            while (from.Count > 0)
            {
                Spot s = from[from.Count - 1];
                from.RemoveAt(from.Count - 1);
                Page pg = projects.Contains(s.Project) ? s.Project.Pages.FirstOrDefault(x => x.Id == s.PageId) : null;
                if (pg == null) continue;                       // closed or deleted since
                Spot here = Here();
                if (here != null) to.Add(here);
                travelling = true;
                try
                {
                    ShowView("drawing");
                    Activate(s.Project, pg);
                    if (s.EntityId != "") canvas.SelectById(s.EntityId);
                    canvas.View = s.View;
                }
                finally { travelling = false; }
                break;
            }
            canvas.BackText = "";
            TravelButtons();
            canvas.Focus();
        }

        /// <summary>All places of a device or terminal, when there are more than its label lists.</summary>
        private void ShowAllLinks(SymbolLabel label, Point screen)
        {
            ContextMenuStrip m = new ContextMenuStrip { Renderer = new ModernRenderer(), MaximumSize = new Size(0, 700) };
            foreach (var page in label.Places.GroupBy(x => x.Page))
                foreach (Xref.Place o in page)
                {
                    Xref.Place place = o;
                    string name = place.Symbol.Def != null ? place.Symbol.Def.Name.Get(L.Lang) : place.Symbol.Symbol, title = place.Page.Title.Get(App.Lang);
                    m.Items.Add(new ToolStripMenuItem(place.Label + "     " + name + (title != "" ? "     " + title : ""), null, delegate { GoToUsage(project.Folder, place.Page.Id, place.Symbol.Id); }));
                }
            Theme.Roomy(m.Items);
            m.Show(screen);
        }

        // ---------------------------------------------------------------- parameter tables
        private void NewTable()
        {
            if (project == null || canvas.Page == null) return;
            SymbolEntity s = canvas.Selection.OfType<SymbolEntity>().FirstOrDefault(x => x.Tag != "");
            ParamTableEntity t = new ParamTableEntity { Device = s != null ? s.Tag : "", Columns = 2 };
            using (ParamTableForm f = new ParamTableForm(project, t))
                if (f.ShowDialog(this) != DialogResult.OK) return;
            canvas.StartPlace(t);
        }

        private void EditTable(ParamTableEntity t)
        {
            if (project == null) return;
            using (ParamTableForm f = new ParamTableForm(project, t))
                if (f.ShowDialog(this) != DialogResult.OK) return;
            canvas.CommitChange();
            translationsPanel.ReloadIfClean();
            UpdateProperties();
        }

        /// <summary>The texts of a component (a PLC card's functions, a drive's model) in a table.</summary>
        // ------------------------------------------------------------ supply lines, connection numbers, earlier projects
        private bool keepingRails;

        /// <summary>The arrows of the supply lines follow the pages: made and taken away by themselves.</summary>
        private void KeepRails()
        {
            if (project == null || keepingRails) return;
            keepingRails = true;
            try
            {
                List<Page> changed = Rails.Update(project);
                foreach (Page g in changed) g.Snapshot = Json.WriteCompact(g.ToJson());        // no step of its own to undo
                if (changed.Contains(canvas.Page)) canvas.Prune();
            }
            finally { keepingRails = false; }
        }

        private void PlaceRail(PointF at)
        {
            if (project == null || canvas.Page == null) return;
            using (RailForm f = new RailForm(project, canvas.Page, "", 25, project.SheetWidth - 25))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                float y = at.Y;
                foreach (string n in f.Names) { Rails.Make(canvas.Page, n, f.From, f.To, y, project.EditOption); y += 5; }
            }
            canvas.CommitChange();
            symbolsPanel.NoteRecent(Rails.SymbolId);
        }

        private void EditRail(WireEntity w)
        {
            PointF a = Rails.Left(w), b = Rails.Right(w);
            string was = w.Rail != "" ? w.Rail : canvas.Page.Entities.OfType<SymbolEntity>().Where(s => Xref.IsReference(s) && s.Tag != "" && s.PinPositions().Any(q => Geo.Dist(q, a) < 0.1f || Geo.Dist(q, b) < 0.1f)).Select(s => s.Tag).FirstOrDefault() ?? w.Label;
            using (RailForm f = new RailForm(project, canvas.Page, was, a.X, b.X))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Names.Count == 0) return;
                List<SymbolEntity> arrows = w.Rail != "" ? Rails.ArrowsOf(canvas.Page, w) : new List<SymbolEntity>();
                foreach (SymbolEntity s in arrows) canvas.Page.Entities.Remove(s);
                string old = w.Rail;
                foreach (WireEntity piece in canvas.Page.Entities.OfType<WireEntity>().Where(x => x == w || old != "" && x.Rail == old && Math.Abs(x.Points[0].Y - a.Y) < 0.05f)) piece.Rail = f.Names[0];
                if (w.Points.Count == 2) { w.Points.Clear(); w.Points.Add(new PointF(f.From, a.Y)); w.Points.Add(new PointF(f.To, a.Y)); }
                w.NoNumber = true;
            }
            canvas.CommitChange();
        }

        private NumbersForm numbersForm;

        /// <summary>Used, free and double connection numbers: a window that stays beside the drawing.</summary>
        private void ShowNumbers()
        {
            if (project == null) return;
            if (numbersForm == null || numbersForm.IsDisposed)
            {
                numbersForm = new NumbersForm();
                numbersForm.ShowParts = (g, parts) => ShowParts(g, parts);
                numbersForm.SelectedTerminal = delegate { SymbolEntity s = canvas.Selection.Count == 1 ? canvas.Selection[0] as SymbolEntity : null; return s != null && Numbers.IsTerminal(s) ? s : null; };
                numbersForm.Give = delegate(SymbolEntity s, string tag) { s.Tag = tag; canvas.CommitChange(); UpdateProperties(); numbersForm.SetProject(project); };
                numbersForm.NumberMissing = delegate { NumberTerminals(Numbers.Unnumbered(project)); numbersForm.SetProject(project); };
                numbersForm.SetProject(project);
                numbersForm.Show(this);
                return;
            }
            numbersForm.SetProject(project);
            numbersForm.Activate();
        }

        private void NumberTerminals(List<KeyValuePair<Page, SymbolEntity>> terminals)
        {
            if (project == null || terminals.Count == 0) return;
            using (NumberTerminalsForm f = new NumberTerminalsForm(project, terminals))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                AfterToolChange();
                canvas.ShowToast(string.Format(L.T("{0} terminals numbered."), f.Done));
            }
        }

        private UseViewForm useView;

        private void LookAtUse(KeyUsage u, string symbol)
        {
            if (useView == null || useView.IsDisposed)
            {
                useView = new UseViewForm { Open = delegate(string folder, string pg, string id) { useView.Hide(); GoToUsage(folder, pg, id); }, Say = t => canvas.ShowToast(t) };
                Rectangle area = Screen.FromControl(this).WorkingArea;
                useView.Location = new Point(Math.Max(area.Left + 10, Math.Min(area.Right - useView.Width - 420, Left + 300)), area.Top + 90);
            }
            Project open = projects.FirstOrDefault(p => SameFolder(p.Folder, u.ProjectFolder));
            if (!useView.Visible) useView.Show(this);
            if (!useView.ShowUse(u, symbol, open)) { useView.Hide(); Ui.Info(this, L.T("This page cannot be read.")); }
        }

        /// <summary>The lists of other places beside the terminals of all pages: hidden or shown.</summary>
        private void PlacesOfTerminals(bool hide)
        {
            project.BeginChanges();
            foreach (Page g in project.Pages.Where(x => x.Generated == ""))
                foreach (SymbolEntity s in g.Entities.OfType<SymbolEntity>().Where(x => Numbers.IsTerminal(x) && x.HidePlaces != hide)) s.HidePlaces = hide;
            project.EndChanges();
            RefreshPages(canvas.Page);
            UpdateTitle();
            canvas.Invalidate();
            UpdateProperties();
        }

        /// <summary>A wire's window: number, description, cable. Several wires: what they have in common.</summary>
        private void EditWires(List<WireEntity> wires)
        {
            project.BeginChanges();
            using (WireForm f = new WireForm(project, wires))
                if (f.ShowDialog(this) != DialogResult.OK) { canvas.Focus(); return; }
            project.EndChanges();
            canvas.CommitChange();
            translationsPanel.ReloadIfClean();
            UpdateProperties();
            canvas.Focus();
        }

        /// <summary>A text's window: what it says in every language, its size, option ...</summary>
        private void EditText(TextEntity t)
        {
            if (project == null || t == null || canvas.Page == null) return;
            project.BeginChanges();
            using (TextForm f = new TextForm(project, canvas.Page, t))
                if (f.ShowDialog(this) != DialogResult.OK) { canvas.Focus(); return; }
            project.EndChanges();
            RefreshPages(canvas.Page);
            translationsPanel.ReloadIfClean();
            canvas.Invalidate();                        // the same text elsewhere on the page
            UpdateProperties();
            UpdateTitle();
            canvas.Focus();
        }

        private void EditFields(SymbolEntity s)
        {
            if (project == null || s == null || canvas.Page == null) return;
            project.BeginChanges();
            using (FieldsForm f = new FieldsForm(project, canvas.Page, s))
                if (f.ShowDialog(this) != DialogResult.OK) { canvas.Focus(); return; }
            project.EndChanges();                       // its tag may have changed on other pages too
            RefreshPages(canvas.Page);
            UpdateTitle();
            canvas.Invalidate();
            canvas.Focus();
            translationsPanel.ReloadIfClean();
            UpdateProperties();
        }

        /// <summary>Gives a text a translation key: an existing key with the same text is offered first, so texts are not translated twice.</summary>
        private void MakeKey(TextEntity t)
        {
            MakeKeyCore(t);
            translationsPanel.ReloadIfClean();
        }

        private void MakeKeyCore(TextEntity t)
        {
            string text = (t.Text ?? "").Trim();
            if (text == "" || project == null) return;
            string found = null;
            bool foundShared = false;
            foreach (KeyValuePair<string, LocText> kv in project.Translations)
                if (string.Equals(kv.Value.Get(App.Lang), text, StringComparison.CurrentCultureIgnoreCase)) { found = kv.Key; break; }
            if (found == null)
                foreach (KeyValuePair<string, LocText> kv in App.Lib.Translations)
                    if (string.Equals(kv.Value.Get(App.Lang), text, StringComparison.CurrentCultureIgnoreCase)) { found = kv.Key; foundShared = true; break; }
            if (found != null)
            {
                int r = AskForm.Pick(this, "AutomationCad", string.Format(foundShared ? L.T("The shared key '{0}' already has this text. Use it instead of making a new key?")
                    : L.T("The project key '{0}' already has this text. Use it instead of making a new key?"), found), "?", L.T("Use it"), L.T("New key"), L.T("Cancel"));
                if (r < 0 || r == 2) return;
                if (r == 0) { t.Key = found; canvas.CommitChange(); return; }
            }
            string key = TranslationsPanel.CleanKey(InputBox.Show(this, L.T("Make a translation key"), L.T("Key (letters, digits and _):"), TranslationsPanel.CleanKey(text)));
            if (key == "") return;
            LocText existing = App.FindTranslation(key);
            if (existing != null)
            {
                if (!Ui.Confirm(this, string.Format(L.T("The key '{0}' exists already with the text '{1}'. Use it?"), key, existing.Get(App.Lang)))) return;
                t.Key = key;
                canvas.CommitChange();
                return;
            }
            int scope = AskForm.Pick(this, "AutomationCad", L.T("Which projects use this text?"), "?", L.T("All projects"), L.T("Only this project"), L.T("Cancel"));
            if (scope < 0 || scope == 2) return;
            LocText lt = new LocText();
            lt.Set(App.Lang, text);
            if (scope == 0)
            {
                App.Lib.Translations[key] = lt;
                try { App.Lib.SaveTranslations(); } catch (Exception ex) { Ui.Error(this, ex.Message); }
            }
            else
            {
                project.Translations[key] = lt;
                project.TranslationsModified = true;
            }
            t.Key = key;
            canvas.CommitChange();
        }

        // =================================================================
        //  Wire numbers, history, right-click menu
        // =================================================================
        /// <summary>The wires of converted drawings: corner pieces become part of their wires, number texts belong to them.</summary>
        private void TidyWires()
        {
            if (project == null) return;
            WireClean.Result all = new WireClean.Result();
            int own = 0, left = 0, tables = 0, rails = 0;
            Dictionary<string, LocText> words = project.Translations.ToDictionary(x => x.Key, x => x.Value);
            bool wordsModified = project.TranslationsModified;
            List<KeyValuePair<Page, string>> before = new List<KeyValuePair<Page, string>>();
            Dictionary<Page, string> first = project.Pages.Where(p => p.LoadError == null && p.Generated == "").ToDictionary(p => p, p => Json.WriteCompact(p.ToJson()));
            int coils = Contacts.Tidy(project);
            foreach (Page pg in project.Pages.Where(p => p.LoadError == null && p.Generated == "" && p.Type != "pneumatic"))
            {
                string was = first[pg];
                WireClean.Result r = WireClean.Run(pg, true);
                foreach (Entity e in LooseTexts.Leftovers(pg)) { pg.Entities.Remove(e); left++; }
                foreach (LooseTexts.Match x in LooseTexts.Find(pg)) { LooseTexts.Attach(x); own++; }
                own += LooseTexts.Descriptions(pg, true);
                rails += Rails.Convert(pg);
                foreach (LooseTexts.Notes x in LooseTexts.FindNotes(pg)) { LooseTexts.MakeTable(project, pg, x); tables++; }
                if (Json.WriteCompact(pg.ToJson()) != was) before.Add(new KeyValuePair<Page, string>(pg, was));
                all.Add(r);
            }
            if (before.Count == 0) { Ui.Info(this, L.T("The drawing is tidy already.")); return; }
            List<string> did = new List<string>();
            if (own > 0) did.Add(string.Format(L.T("{0} texts (cable colours, functions, ratings) now belong to their component and move with it"), own));
            if (tables > 0) did.Add(string.Format(L.T("{0} notes (cable colours, settings) are now tables"), tables));
            if (rails > 0) did.Add(string.Format(L.T("{0} lines across a page are supply lines now: their arrows keep themselves"), rails));
            if (coils > 0) did.Add(string.Format(L.T("{0} contactor coils drawn beside their contacts or part numbers at contacts are gone: they stand at the coil"), coils));
            if (left > 0) did.Add(string.Format(L.T("{0} leftover lines and texts are gone"), left));
            if (all.WiresAfter != all.WiresBefore || all.LinesToWires > 0) did.Add(string.Format(L.T("{0} pieces of wire are now {1} whole wires"), all.WiresBefore, all.WiresAfter));
            if (all.Numbers > 0) did.Add(string.Format(L.T("{0} wire numbers now belong to their wire"), all.Numbers));
            if (all.Steps > 0) did.Add(string.Format(L.T("{0} small steps in wires are straight"), all.Steps));
            if (all.Ends > 0) did.Add(string.Format(L.T("{0} wire ends now reach their connection point"), all.Ends));
            string text = string.Format(L.T("{0} page(s) tidied:"), before.Count) + "\n\n" + string.Join("\n", did.Select(x => "\u2022  " + x));
            if (all.Doubts.Count > 0) text += "\n\n" + L.T("Left as texts, because the wire has another number already (page: text (number)):") + "\n" + string.Join("\n", all.Doubts.Take(12));
            bool keep = Ui.Confirm(this, text + "\n\n" + L.T("Keep it? (Ctrl+Z on a page takes it back there.)"));
            foreach (KeyValuePair<Page, string> b in before)
            {
                if (!keep) { b.Key.LoadJson(Json.ParseObject(b.Value), true); continue; }
                b.Key.PushUndo(b.Value);
                b.Key.Redo.Clear();
                b.Key.Snapshot = Json.WriteCompact(b.Key.ToJson());
                b.Key.Modified = true;
            }
            if (!keep && tables > 0)
            {
                project.Translations.Clear();
                foreach (KeyValuePair<string, LocText> x in words) project.Translations[x.Key] = x.Value;
                project.TranslationsModified = wordsModified;
            }
            if (tables > 0) translationsPanel.ReloadIfClean();
            RefreshPages(canvas.Page);
            UpdateTitle();
            canvas.Invalidate();
        }

        private void ShowWireNumbers()
        {
            if (project == null) return;
            MakeWires();
            wirePanel.SetProject(project);
            if (view != "drawing") { ShowView("wirenumbers"); return; }
            wireWindow.Show();
        }

        private void MakeWires()
        {
            if (wireWindow == null)
            {
                wirePanel = new WireNumbersPanel();
                wirePanel.ShowWires = delegate(Page pg, List<Entity> parts)
                {
                    ShowView("drawing");
                    if (pg != canvas.Page) RefreshPages(pg);
                    canvas.SelectEntities(parts);
                };
                wirePanel.Changed = delegate
                {
                    RefreshPages(canvas.Page);
                    UpdateTitle();
                    canvas.Invalidate();
                    if (verifyWindow != null && verifyWindow.IsOpen) verifyPanel.Run();
                };
                wireWindow = new ToolWindow(dock, this, "wirenumbers", "Wire Numbers", "wire_numbers", wirePanel) { FloatSize = new Size(980, 520) };
                wirePanel.CloseRequested = wireWindow.Close;
            }
        }

        private void ShowHistory()
        {
            if (project == null) return;
            using (HistoryForm f = new HistoryForm(project))
            {
                f.SaveProject = delegate { return !project.AnyModified || Save(); };
                f.Reload = delegate { Reload(false); };
                f.RestorePage = RestorePage;
                f.OpenCopy = delegate(string folder) { OpenProject(folder); };
                f.ShowDialog(this);
            }
        }

        /// <summary>Puts the content of an old page into the project (replaces the current page, or adds it again if it was deleted).</summary>
        private void RestorePage(Page oldPage, Page current)
        {
            if (project == null || oldPage == null) return;
            Page target = current != null && project.Pages.Contains(current) ? current : project.Pages.FirstOrDefault(p => p.Id == oldPage.Id);
            if (target != null)
            {
                string id = target.Id;
                target.BeginChange();                       // the restore can be undone with Ctrl+Z
                target.LoadJson(oldPage.ToJson(), true);
                target.Id = id;
                target.EndChange();
            }
            else
            {
                target = new Page();
                target.LoadJson(oldPage.ToJson(), false);
                if (project.Pages.Any(p => string.Equals(p.Id, target.Id, StringComparison.OrdinalIgnoreCase))) target.Id = project.NextPageId();
                target.Modified = true;
                project.Pages.Add(target);
                project.Modified = true;
            }
            RefreshPages(target);
            UpdateTitle();
        }

        private ToolStripMenuItem AutoBreakItem()
        {
            ToolStripMenuItem item = Item("Cut Wires under Placed Components", null, "trim");
            item.Checked = canvas.AutoBreakWires;
            item.Click += delegate
            {
                canvas.AutoBreakWires = !canvas.AutoBreakWires;
                item.Checked = canvas.AutoBreakWires;
                App.Settings["autoBreakWires"] = canvas.AutoBreakWires;
                App.SaveSettings();
            };
            return item;
        }

        private static Image ColorDot(string color)
        {
            Bitmap b = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(b))
            using (SolidBrush brush = new SolidBrush(Renderer.ParseColor(color, Color.Gray)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(brush, 3, 3, 10, 10);
            }
            return b;
        }

        /// <summary>Right-click menu of the drawing.</summary>
        private void ShowCanvasMenu(Point screen, Entity hit)
        {
            if (project == null || canvas.Page == null) return;
            List<Entity> sel = canvas.Selection.ToList();
            bool any = sel.Count > 0;
            ContextMenuStrip m = new ContextMenuStrip { Renderer = new ModernRenderer() };
            Func<ToolStripItem, bool, ToolStripItem> en = (it, on) => { it.Enabled = on; return it; };
            m.Items.Add(en(Item("Cut", delegate { canvas.CutSelection(); }, null, Keys.None, "Ctrl+X"), any));
            m.Items.Add(en(Item("Copy", delegate { canvas.CopySelection(); }, null, Keys.None, "Ctrl+C"), any));
            m.Items.Add(Item("Paste", delegate { canvas.Paste(); }, null, Keys.None, "Ctrl+V"));
            m.Items.Add(en(Item("Delete", delegate { canvas.DeleteSelection(); }, "delete", Keys.None, "Del"), any));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(en(Item("Rotate Clockwise", delegate { canvas.RotateSelection(true); }, "rotate_cw", Keys.None, "R"), any));
            m.Items.Add(en(Item("Mirror Left / Right", delegate { canvas.MirrorSelection(); }, "mirror", Keys.None, "M"), any));
            m.Items.Add(new ToolStripSeparator());

            // option of the selected parts: this is how a part of a page belongs to an option (no second page needed)
            ToolStripMenuItem opt = Sub("Option");
            opt.Image = Icons.Get("options", 16);
            if (project.Options.Count == 0)
                opt.DropDownItems.Add(Item("No options yet - open the Options panel to add one", delegate { dock.Activate("options"); }, "add"));
            foreach (OptionDef o in project.Options)
            {
                OptionDef od = o;
                string name = o.Name.Get(App.Lang);
                ToolStripMenuItem sub = new ToolStripMenuItem(o.Id + (name != "" ? "  -  " + name : ""), ColorDot(o.Color));
                int state = sel.Count > 0 && sel.All(e => Usage.Mentions(e.Opt, od.Id) > 0) ? 1 : sel.Count > 0 && sel.All(e => Usage.Mentions(e.Opt, od.Id) < 0) ? -1 : 0;
                ToolStripMenuItem with = Item("Only with this option (the option adds these parts)", delegate { canvas.SetSelectionOption(od.Id, true); canvas.ClearSelection(); OptionsChanged(); });
                ToolStripMenuItem without = Item("Only without this option (the option removes these parts)", delegate { canvas.SetSelectionOption(od.Id, false); canvas.ClearSelection(); OptionsChanged(); });
                ToolStripMenuItem none = Item("Not depending on this option", delegate { canvas.SetSelectionOption(od.Id, null); OptionsChanged(); });
                with.Checked = state > 0;
                without.Checked = state < 0;
                sub.DropDownItems.AddRange(new ToolStripItem[] { with, without, none });
                opt.DropDownItems.Add(sub);
            }
            opt.DropDownItems.Add(new ToolStripSeparator());
            opt.DropDownItems.Add(Item("Common part (remove all options)", delegate
            {
                foreach (Entity e in canvas.Selection) e.Opt = "";
                canvas.CommitChange();
                OptionsChanged();
            }, "make_common"));
            opt.Enabled = any;
            m.Items.Add(opt);

            // solid, dashed ...: each as it looks, for wires, lines and frames
            List<StrokeEntity> strokes = sel.OfType<StrokeEntity>().ToList();
            if (strokes.Count > 0)
            {
                ToolStripMenuItem kind = Sub("Line Style");
                kind.Image = Icons.Get("line", 16);
                foreach (LineStyle ls in new[] { LineStyle.Solid, LineStyle.Dashed, LineStyle.DashDot, LineStyle.Dotted })
                {
                    LineStyle to = ls;
                    kind.DropDownItems.Add(new ToolStripMenuItem(L.T(ls == LineStyle.Solid ? "Solid line" : ls == LineStyle.Dashed ? "Dashed line" : ls == LineStyle.DashDot ? "Dash-dot line (earth wires)" : "Dotted line"), LineSample(ls),
                        delegate { foreach (StrokeEntity x in strokes) x.Style = to; canvas.CommitChange(); UpdateProperties(); })
                        { ImageScaling = ToolStripItemImageScaling.None, Font = strokes.All(x => x.Style == ls) ? Theme.FontBold : Theme.Font });
                }
                m.Items.Add(kind);
            }

            // a component: its tag, part number, texts
            SymbolEntity one = sel.Count == 1 ? sel[0] as SymbolEntity : null;
            if (one != null) m.Items.Add(Item("Tag, texts, cable colours...", delegate { EditFields(one); }, "edit", Keys.None, L.T("Double-click")));

            ParamTableEntity table = sel.Count == 1 ? sel[0] as ParamTableEntity : null;
            if (table != null) m.Items.Add(Item("Parameters of this table...", delegate { EditTable(table); }, "table", Keys.None, L.T("Double-click")));
            List<SymbolEntity> moved = sel.OfType<SymbolEntity>().Where(x => x.TagAt != null).ToList();
            if (moved.Count > 0) m.Items.Add(Item("Put the tag back beside the component", delegate { foreach (SymbolEntity x in moved) x.TagAt = null; canvas.CommitChange(); }, "tag"));

            // texts: translation keys
            TextEntity text = sel.Count == 1 ? sel[0] as TextEntity : null;
            if (text != null)
            {
                LooseTexts.Match to = LooseTexts.For(canvas.Page, text);
                if (to != null)
                    m.Items.Add(Item(string.Format(L.T("Make it part of {0}"), to.Symbol.Tag != "" ? to.Symbol.Tag : to.Symbol.Def.Name.Get(L.Lang)), delegate
                    {
                        LooseTexts.Attach(to);
                        canvas.SelectById(to.Symbol.Id);
                        canvas.CommitChange();
                    }, "make_symbol"));
                LooseTexts.Notes notes = LooseTexts.FindNotes(canvas.Page).FirstOrDefault(x => x.Texts.Contains(text));
                if (notes != null) m.Items.Add(Item("Make a table of these notes", delegate { ParamTableEntity made = LooseTexts.MakeTable(project, canvas.Page, notes); canvas.CommitChange(); canvas.SelectById(made.Id); translationsPanel.ReloadIfClean(); }, "table"));
                m.Items.Add(Item("Edit this text...", delegate { EditText(text); }, "edit", Keys.None, L.T("Double-click")));
                if (text.Key != "")
                {
                    m.Items.Add(Item(string.Format(L.T("Open the translation of {0}..."), text.Key), delegate { EditTranslations(text.Key); }, "translate"));
                    m.Items.Add(Item("Remove the translation key (keep the text)", delegate { text.Key = ""; canvas.CommitChange(); }));
                }
                else m.Items.Add(Item("Make a translation key from this text...", delegate { MakeKey(text); }, "translate"));
            }

            // wires: numbers
            List<WireEntity> wires = sel.OfType<WireEntity>().ToList();
            if (wires.Count > 0)
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Item("Number, description, cable...", delegate { EditWires(wires); }, "wire_numbers", Keys.None, wires.Count == 1 ? L.T("Double-click") : null));
                ToolStripMenuItem nonum = Item("No Number Needed", delegate
                {
                    bool set = !wires.All(w => w.NoNumber);
                    foreach (WireEntity w in wires) w.NoNumber = set;
                    canvas.CommitChange();
                });
                nonum.Checked = wires.All(w => w.NoNumber);
                m.Items.Add(nonum);
                if (wires.Any(w => !string.IsNullOrEmpty(w.Label)))
                {
                    ToolStripMenuItem along = Item("Number along the Wire", delegate
                    {
                        bool set = wires.All(w => !w.LevelNumber);
                        foreach (WireEntity w in wires) w.LevelNumber = set;
                        canvas.CommitChange();
                    });
                    along.Checked = wires.All(w => !w.LevelNumber);
                    m.Items.Add(along);
                }
                m.Items.Add(Item("Wire Numbers...", delegate { ShowWireNumbers(); }));
                WireEntity flat = wires.Count == 1 && wires[0].Points.Count >= 2 && Math.Abs(wires[0].Points[0].Y - wires[0].Points[wires[0].Points.Count - 1].Y) < 0.05f ? wires[0] : null;
                if (flat != null) m.Items.Add(Item(flat.Rail != "" ? "Supply line: name and length..." : "Make it a supply line (arrows by themselves)...", delegate { EditRail(flat); }, "xref"));
                m.Items.Add(Item("Put Wires in a Cable...", delegate { PutInCable(wires); }, "cable"));
                WireEntity tw = hit as WireEntity ?? wires[0];
                m.Items.Add(Item("Follow the Wire", delegate { FollowWire(); }, "xref", Keys.None, "G"));
                m.Items.Add(Item("Select the Whole Potential", delegate { TracePotential(tw); }, "potential", Keys.None, "Ctrl+Shift+P"));
                PotentialTrace trace = Potential.Trace(project, canvas.Page, tw, e => project.Visible(e.Opt));
                if (trace.Elsewhere.Count > 0)
                {
                    ToolStripMenuItem go = Item(string.Format(L.T("Go to potential {0} on another page"), trace.Name), null, "xref");
                    foreach (KeyValuePair<Page, List<Entity>> kv in trace.Elsewhere.Take(25))
                    {
                        KeyValuePair<Page, List<Entity>> place = kv;
                        go.DropDownItems.Add(new ToolStripMenuItem(place.Key.DisplayName, null, delegate { ShowParts(place.Key, place.Value); }));
                    }
                    m.Items.Add(go);
                }
            }

            // terminals: numbers
            List<SymbolEntity> terms = sel.OfType<SymbolEntity>().Where(Numbers.IsTerminal).ToList();
            if (terms.Count > 0)
            {
                Page here = canvas.Page;
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Item(terms.Count == 1 ? "Number this terminal..." : "Number these terminals...", delegate { NumberTerminals(terms.Select(s => new KeyValuePair<Page, SymbolEntity>(here, s)).ToList()); }, "wire_numbers"));
                m.Items.Add(Item("Connection numbers (used, free, twice)...", delegate { ShowNumbers(); }, "table"));
            }

            // terminals of one component that have no wire: red, or open on purpose
            SymbolEntity part = sel.Count == 1 ? sel[0] as SymbolEntity : null;
            if (part != null && part.Def != null)
            {
                List<PinPoint> points = Connections.Of(canvas.Page, x => true).Where(x => x.Symbol == part).ToList();
                List<PinPoint> missing = Connections.Missing(points), free = points.Where(x => missing.Contains(x) || !x.Held && part.IsLeftOpen(x.Index)).ToList();
                if (free.Count > 0)
                {
                    m.Items.Add(new ToolStripSeparator());
                    ToolStripMenuItem open = Item("Open on Purpose", null);
                    if (free.Count > 1) open.DropDownItems.Add(Item("All of Them", delegate { foreach (PinPoint x in free) part.SetLeftOpen(x.Index, true); canvas.CommitChange(); }));
                    foreach (PinPoint x in free)
                    {
                        int pin = x.Index;
                        string name = part.PinName(pin);
                        ToolStripMenuItem entry = new ToolStripMenuItem(string.IsNullOrEmpty(name) ? (pin + 1).ToString() : name) { Checked = part.IsLeftOpen(pin) };
                        entry.Click += delegate { part.SetLeftOpen(pin, !part.IsLeftOpen(pin)); canvas.CommitChange(); };
                        open.DropDownItems.Add(entry);
                    }
                    m.Items.Add(open);
                }
            }

            // the blue list of the other places beside them: on or off, for all that are selected
            Dictionary<string, List<Xref.Place>> index = Xref.Build(project);
            List<SymbolEntity> listed = sel.OfType<SymbolEntity>().Where(s => s.HidePlaces || !Xref.IsReference(s) && Xref.Others(index, s).Count > 0).ToList();
            if (listed.Count > 0)
            {
                m.Items.Add(new ToolStripSeparator());
                bool shownNow = listed.All(s => !s.HidePlaces);
                ToolStripMenuItem beside = Item("Write the Other Places beside It", delegate { foreach (SymbolEntity s in listed) s.HidePlaces = shownNow; canvas.CommitChange(); }, "xref");
                beside.Checked = shownNow;
                m.Items.Add(beside);
                if (listed.Any(Numbers.IsTerminal)) m.Items.Add(Item(shownNow ? "Hide Them at All Terminals of the Project" : "Show Them at All Terminals of the Project", delegate { PlacesOfTerminals(shownNow); }));
            }

            // the other parts of the same device (coil / contacts, reference arrows): jump to them
            SymbolEntity hs = hit as SymbolEntity ?? (sel.Count == 1 ? sel[0] as SymbolEntity : null);
            if (hs != null && !string.IsNullOrEmpty(hs.Tag))
            {
                List<Xref.Place> others = Xref.Others(Xref.Build(project), hs);
                if (others.Count > 0)
                {
                    ToolStripMenuItem go = Item(string.Format(L.T("Go to the other parts of {0}"), hs.Tag), null, "xref");
                    Project owner = project;
                    foreach (Xref.Place o in others.Take(25))
                    {
                        Xref.Place place = o;
                        string name = place.Symbol.Def != null ? place.Symbol.Def.Name.Get(L.Lang) : place.Symbol.Symbol;
                        go.DropDownItems.Add(new ToolStripMenuItem(place.Label + "   " + name, null, delegate { GoToUsage(owner.Folder, place.Page.Id, place.Symbol.Id); }));
                    }
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(go);
                }
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(en(Item("Create Component from Selection...", delegate { CreateSymbol(); }, "make_symbol"), any));
            m.Items.Add(en(Item("Save Selection as Macro...", delegate { SaveMacro(); }, "macro_save"), any));
            if (sel.Count == 1 && sel[0] is SymbolEntity && ((SymbolEntity)sel[0]).Def != null)
            {
                string component = ((SymbolEntity)sel[0]).Symbol, row = Usage.RowOf(component, ((SymbolEntity)sel[0]).Rot, ((SymbolEntity)sel[0]).Mirror);
                m.Items.Add(Item("Change its drawing in the library...", delegate { EditComponent(component); }, "edit"));
                m.Items.Add(Item("Where else is it used?", delegate { dock.Activate("symbols"); symbolsPanel.Mark(sel[0] as SymbolEntity); symbolsPanel.ShowUses(row); }, "find"));
            }
            if (sel.OfType<SymbolEntity>().Any()) m.Items.Add(Item("Explode Component (to change it)", delegate { ExplodeSymbol(); }, "explode"));
            m.Items.Add(Item("Trim (cut away parts of lines and wires)", delegate { canvas.SetTool(CadTool.Trim); canvas.Focus(); }, "trim", Keys.None, "T"));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(en(Item("Properties", delegate { dock.Activate("properties"); }, "properties", Keys.None, "F4"), any));
            Theme.Roomy(m.Items);
            m.Show(screen);
        }

        // =================================================================
        //  AI
        // =================================================================
        private void AiRequest()
        {
            if (project != null && project.AnyModified)
            {
                // The prompt is built from the files on disk, so they must be up to date.
                if (!Ui.Confirm(this, L.T("The project has unsaved changes. Save now so the AI gets the current state?"))) return;
                if (!Save()) return;
            }
            using (AiRequestForm f = new AiRequestForm(project)) f.ShowDialog(this);
        }

        private void AiImport()
        {
            if (!ConfirmDiscard()) return;
            // the state before the import is stored as a named version, so the changes of the AI can be compared and undone
            VersionInfo before = null;
            if (project != null)
                try { before = History.Save(project, L.T("Before AI import"), false); }
                catch { /* versions are not essential */ }
            using (AiImportForm f = new AiImportForm(project))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.ImportedFolder == null) return;
                ReloadLibrary();
                if (!File.Exists(Path.Combine(f.ImportedFolder, "project.json"))) return;
                bool same = project != null && SameFolder(project.Folder, f.ImportedFolder);
                if (same) Reload(false);
                else OpenProject(f.ImportedFolder);
                if (project == null) return;
                try { History.Save(project, L.T("After AI import"), false); }
                catch { /* versions are not essential */ }
                if (same && before != null && Ui.Confirm(this, L.T("The files of the AI were written. Show what changed in the drawing?")))
                {
                    try
                    {
                        using (CompareForm cf = new CompareForm(History.Load(before), project, before.Label, L.T("Current drawing"), true))
                        {
                            cf.RestorePage = RestorePage;
                            cf.ShowDialog(this);
                        }
                    }
                    catch (Exception ex) { Ui.Error(this, ex.Message); }
                }
            }
        }

        // =================================================================
        //  Output: printing and bill of materials (always the shown option combination)
        // =================================================================
        private void Print(bool pdf)
        {
            if (project == null) return;
            List<Page> pages = PrintJob.PrintablePages(project);
            if (pages.Count == 0) { Ui.Info(this, L.T("There is no page to print in the shown option combination.")); return; }
            if (pdf)
            {
                string file = new PrintJob(project, pages).SavePdf(this, false, App.Settings.Bool("pdfOpen", true));
                if (file != "") SetStatus(string.Format(L.T("{0} pages written:"), pages.Count) + " " + file);
            }
            else using (PrintPreviewForm f = new PrintPreviewForm(project, canvas.Page)) f.ShowDialog(this);
        }

        // =================================================================
        //  Tools of the big CAD programs: find / replace, devices, macros, PLC I/O, potentials, DXF
        // =================================================================
        /// <summary>Shows a page with the given parts selected (from a tool window).</summary>
        private void ShowParts(Page pg, List<Entity> parts)
        {
            if (project == null || pg == null || !project.Pages.Contains(pg)) return;
            if (parts.Any(e => !project.Visible(e.Opt)) && project.EditOption == "")
            {
                project.ShowAllOptions = true;
                optionsPanel.Reload();
                OptionsChanged();
            }
            ShowView("drawing");
            if (pg != canvas.Page) RefreshPages(pg);
            canvas.SelectEntities(parts);
        }

        // the tables beside the drawing follow it, as soon as it is left alone for a moment
        private readonly Timer besideTimer = new Timer { Interval = 700 };

        private void FollowBeside()
        {
            if (project == null || view != "drawing" || IsDisposed) return;
            if (MouseButtons != MouseButtons.None) { besideTimer.Start(); return; }
            Func<ToolWindow, Control, bool> seen = (w, c) => w != null && w.IsOpen && !w.IsPage && c.Visible;
            if (seen(devicesWindow, devicesPanel)) devicesPanel.Fill();
            if (seen(ioWindow, ioPanel)) ioPanel.Fill();
            if (seen(wireWindow, wirePanel)) wirePanel.Follow();
            if (seen(verifyWindow, verifyPanel)) verifyPanel.Run();
        }

        private void AfterToolChange()
        {
            canvas.ClearSelection();
            RefreshPages(canvas.Page);
            UpdateTitle();
            canvas.Invalidate();
            if (verifyWindow != null && verifyWindow.IsOpen) verifyPanel.Run();
            if (devicesWindow != null && devicesWindow.IsOpen) devicesPanel.Fill();
            if (ioWindow != null && (ioWindow.IsOpen || view == "io")) ioPanel.Fill();
        }

        private void ShowFind()
        {
            if (project == null) return;
            if (findWindow == null)
            {
                findPanel = new FindPanel();
                findPanel.GetProject = delegate { return project; };
                findPanel.GetPage = delegate { return canvas.Page; };
                findPanel.ShowParts = ShowParts;
                findPanel.Changed = AfterToolChange;
                findWindow = new ToolWindow(dock, this, "find", "Find and Replace", "find", findPanel) { FloatSize = new Size(900, 460) };
                findPanel.CloseRequested = findWindow.Close;
            }
            findWindow.Show();
            SymbolEntity s = canvas.Selection.Count == 1 ? canvas.Selection[0] as SymbolEntity : null;
            findPanel.Start(s != null ? s.Tag : null);
        }

        private void ShowDevices()
        {
            if (project == null) return;
            MakeDevices();
            if (view != "drawing") { ShowView("devices"); return; }
            devicesWindow.Show();
            devicesPanel.Fill();
        }

        private void MakeDevices()
        {
            if (devicesWindow == null)
            {
                devicesPanel = new DevicesPanel();
                devicesPanel.GetProject = delegate { return project; };
                devicesPanel.ShowParts = ShowParts;
                devicesPanel.Changed = delegate { RefreshPages(canvas.Page); UpdateTitle(); canvas.Invalidate(); };
                devicesPanel.Renumber = RenumberDevices;
                devicesWindow = new ToolWindow(dock, this, "devices", "Devices", "devices", devicesPanel) { FloatSize = new Size(1000, 520) };
                devicesPanel.CloseRequested = devicesWindow.Close;
            }
        }

        private IoPanel ioPanel;
        private ToolWindow ioWindow;

        private void MakeIo()
        {
            if (ioWindow != null) return;
            ioPanel = new IoPanel();
            ioPanel.GetProject = delegate { return project; };
            ioPanel.ShowParts = ShowParts;
            ioPanel.Changed = delegate { canvas.ClearSelection(); RefreshPages(canvas.Page); UpdateTitle(); canvas.Invalidate(); };
            ioPanel.Counted = delegate(int n) { SetBadge("io", n); };
            ioWindow = new ToolWindow(dock, this, "io", "Inputs / Outputs", "plc", ioPanel) { FloatSize = new Size(1200, 520), DefaultSpot = DockSpot.Bottom };
            ioPanel.CloseRequested = ioWindow.Close;
        }

        /// <summary>Counts what changed in the machine's PLC program and HMI since the drawing was compared with them.</summary>
        private void CompareMachine(bool always)
        {
            if (project == null) { SetBadge("io", 0); return; }
            MakeIo();
            try
            {
                if (!always && !ioPanel.Stale(project)) return;
                if (view == "io") ioPanel.Fill(); else ioPanel.Compare(project);
            }
            catch (Exception) { /* a drawing in the middle of being written: the next look counts */ }
        }

        private void RenumberDevices()
        {
            if (project == null) return;
            using (RenumberForm f = new RenumberForm(project))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Plan.Count == 0) return;
                project.BeginChanges();
                int n;
                try { n = DeviceTools.Apply(project, f.Plan); }
                finally { project.EndChanges(); }
                AfterToolChange();
                SetStatus(string.Format(L.T("{0} devices got new tags ({1} components). Ctrl+Z on a page undoes it there."), f.Plan.Count, n));
            }
        }

        private void SaveMacro()
        {
            List<Entity> sel = canvas.Selection.ToList();
            if (sel.Count == 0) { canvas.ShowToast(L.T("Select the parts of the circuit first, then save them as a macro."), true); return; }
            using (MacroSaveForm f = new MacroSaveForm(sel.Count, App.Lib.Macros.Values.Select(m => m.Category)))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                string id = MacroTools.SafeId(f.MacroName);
                if (App.Lib.Macros.ContainsKey(id))
                {
                    if (!Ui.Confirm(this, string.Format(L.T("A macro named {0} exists. Replace it?"), f.MacroName))) return;
                }
                MacroDef m = MacroTools.Create(id, f.MacroName, App.Lang, f.Category, sel);
                if (f.Description != "") m.Description.Set(App.Lang, f.Description);
                MacroDef old;
                if (App.Lib.Macros.TryGetValue(id, out old)) m.FilePath = old.FilePath;
                try { MacroTools.Save(App.Lib, m); }
                catch (Exception ex) { Ui.Error(this, ex.Message); return; }
                SetStatus(string.Format(L.T("Macro \"{0}\" saved. Tools > Insert Macro (Ctrl+M) puts it on any page."), f.MacroName));
            }
        }

        private void InsertMacro()
        {
            if (project == null || canvas.Page == null) return;
            if (canvas.Page.Generated != "") { canvas.ShowToast(L.T("This is a generated list page; insert the macro on a drawing page."), true); return; }
            using (MacroPickerForm f = new MacroPickerForm())
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Selected == null) return;
                List<Entity> parts = MacroTools.Instantiate(f.Selected);
                List<string> missing = parts.OfType<SymbolEntity>().Where(x => x.Def == null).Select(x => x.Symbol).Distinct().ToList();
                canvas.InsertParts(parts, L.T("Macro inserted ({0} parts) at the mouse position with new tags. Drag it to its place."));
                if (missing.Count > 0) SetStatus(L.T("Components missing in the library: ") + string.Join(", ", missing));
                canvas.Focus();
            }
        }

        private void PlcIoPages()
        {
            if (project == null) return;
            using (PlcIoForm f = new PlcIoForm(project))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                List<Page> pages;
                try { pages = PlcIo.Generate(project, App.Lib, f.Rows(), f.Settings()); }
                catch (Exception ex) { Ui.Error(this, ex.Message); return; }
                Page after = canvas.Page ?? project.Pages.LastOrDefault();
                foreach (Page pg in pages)
                {
                    if (after != null && project.Pages.Contains(after)) project.InsertPageAfter(after, pg, false);
                    else { pg.Id = project.NextPageId(); project.Pages.Add(pg); }
                    after = pg;
                }
                project.Modified = true;
                RefreshPages(pages.FirstOrDefault() ?? canvas.Page);
                UpdateTitle();
                SetStatus(string.Format(L.T("{0} PLC page(s) drawn after the current page."), pages.Count));
            }
        }

        private void EditCables()
        {
            if (project == null) return;
            using (CablesForm f = new CablesForm(project))
                if (f.ShowDialog(this) == DialogResult.OK) { UpdateTitle(); UpdateProperties(); }
        }

        /// <summary>Puts the selected wires into a cable and numbers their cores.</summary>
        private void PutInCable(List<WireEntity> wires)
        {
            if (project == null || wires.Count == 0) return;
            string suggestion = wires.Select(w => w.Cable).FirstOrDefault(c => c != "") ?? (project.Cables.Count > 0 ? project.Cables[project.Cables.Count - 1].Tag : "-W1");
            string cable = InputBox.Show(this, L.T("Put Wires in a Cable..."),
                string.Format(L.T("Cable tag for the {0} selected wire(s). Defined cables: {1}"), wires.Count, project.Cables.Count == 0 ? "-" : string.Join(", ", project.Cables.Select(c => c.Tag))), suggestion);
            if (string.IsNullOrWhiteSpace(cable)) return;
            cable = cable.Trim();
            string core = InputBox.Show(this, L.T("Put Wires in a Cable..."),
                L.T("Cores, given from left to right: a number counts up (1, 2, 3 ...), a list such as BN,BU,BK is used in turn, empty = no core."), wires.Count > 1 ? "1" : "");
            if (core == null) return;
            CableTools.AssignCores(wires, cable, core);
            if (!project.Cables.Any(c => string.Equals(c.Tag, cable, StringComparison.OrdinalIgnoreCase)))
            {
                project.Cables.Add(new CableDef { Tag = cable });
                project.Modified = true;
            }
            canvas.CommitChange();
            UpdateProperties();
            SetStatus(string.Format(L.T("{0} wire(s) put in cable {1}. Tools > Cables sets its type and number of cores."), wires.Count, cable));
        }

        private FollowForm follow;

        /// <summary>The window with every place of the picked wire (or component's wires), beside the drawing; it follows what is picked. G again closes it.</summary>
        private void FollowWire()
        {
            if (project == null || canvas.Page == null) return;
            if (follow != null && follow.Visible) { follow.Hide(); canvas.Focus(); return; }
            if (follow == null || follow.IsDisposed)
            {
                follow = new FollowForm { Go = delegate(Page g, List<Entity> parts) { ShowParts(g, parts); canvas.Focus(); } };
                Rectangle area = Screen.FromControl(this).WorkingArea;
                Rectangle at = RectangleToScreen(ClientRectangle);
                follow.Height = Math.Min(area.Height - 40, Math.Max(420, at.Height - 200));
                follow.Location = new Point(Math.Max(area.Left, Math.Min(area.Right, at.Right) - follow.Width - 16), Math.Max(area.Top, at.Top + 110));
            }
            FollowNow();
            follow.Show(this);
            canvas.Focus();
        }

        private void FollowNow()
        {
            follow.ShowWires(project, Followed.Of(project, canvas.Page, canvas.Selection.ToList(), e => project.Visible(e.Opt)));
        }

        private void TraceSelectedWire()
        {
            WireEntity w = canvas.Selection.OfType<WireEntity>().FirstOrDefault();
            if (w == null) { canvas.ShowToast(L.T("Select a wire first: the whole potential it belongs to is then selected."), true); return; }
            TracePotential(w);
        }

        /// <summary>Selects every wire connected directly to this one and tells where the same potential continues.</summary>
        private void TracePotential(WireEntity w)
        {
            if (project == null || canvas.Page == null) return;
            PotentialTrace t = Potential.Trace(project, canvas.Page, w, e => project.Visible(e.Opt));
            canvas.SelectEntities(t.Wires.Cast<Entity>());
            string name = t.Name != "" ? t.Name : L.T("without a number");
            string ends = t.Ends.Count == 0 ? "-" : string.Join("  ", t.Ends.Take(10)) + (t.Ends.Count > 10 ? " ..." : "");
            string more = t.Elsewhere.Count == 0 ? L.T("only on this page") : L.T("also on page") + " " + string.Join(", ", t.Elsewhere.Select(k => k.Key.Id));
            canvas.ShowToast(string.Format(L.T("Potential {0}: {1} wire(s), {2}. Connects {3}"), name, t.Wires.Count, more, ends));
        }

        private void ExportDxf(bool all)
        {
            if (project == null || canvas.Page == null) return;
            string safe = string.Concat(project.Name.Split(Path.GetInvalidFileNameChars()));
            try
            {
                if (!all)
                {
                    using (SaveFileDialog d = new SaveFileDialog { Filter = "AutoCAD DXF (*.dxf)|*.dxf", FileName = safe + " " + canvas.Page.Id + ".dxf", InitialDirectory = project.Folder })
                    {
                        if (d.ShowDialog(this) != DialogResult.OK) return;
                        DxfWriter.Save(project, canvas.Page, d.FileName);
                        SetStatus(L.T("DXF written: ") + d.FileName);
                    }
                    return;
                }
                using (FolderBrowserDialog d = new FolderBrowserDialog { Description = L.T("Folder for the DXF files (one file per page)"), SelectedPath = project.Folder })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    int n = 0;
                    foreach (Page pg in project.Pages.Where(x => x.LoadError == null && project.PageActive(x)))
                    {
                        DxfWriter.Save(project, pg, Path.Combine(d.SelectedPath, safe + " " + pg.Id + ".dxf"));
                        n++;
                    }
                    SetStatus(string.Format(L.T("{0} DXF file(s) written to {1}"), n, d.SelectedPath));
                }
            }
            catch (Exception ex) { Ui.Error(this, ex.Message); }
        }

        private void ExportBom()
        {
            if (project == null) return;
            Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (Page p in project.Pages.Where(pg => project.PageActive(pg)))
                foreach (SymbolEntity s in p.Entities.OfType<SymbolEntity>().Where(x => project.Visible(x.Opt)))
                {
                    if (string.IsNullOrEmpty(s.Component)) continue;
                    List<string> tags;
                    if (!groups.TryGetValue(s.Component, out tags)) groups[s.Component] = tags = new List<string>();
                    if (string.IsNullOrEmpty(s.Tag) || !tags.Contains(s.Tag)) tags.Add(s.Tag ?? "");     // one device drawn as several symbols counts once
                }
            if (groups.Count == 0)
            {
                Ui.Info(this, L.T("No component has a part number yet."));
                return;
            }
            using (SaveFileDialog d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = project.Name + " BOM.csv", InitialDirectory = project.Folder })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Part No;Manufacturer;Description;Specs;Quantity;Tags");
                foreach (string partNo in groups.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
                {
                    Component c = App.Lib.FindComponent(partNo);
                    List<string> tags = groups[partNo];
                    sb.AppendLine(string.Join(";", new[]
                    {
                        Csv(partNo), Csv(c != null ? c.Manufacturer : ""), Csv(c != null ? c.Description.Get(App.Lang) : "?"),
                        Csv(c != null ? c.Specs : ""), tags.Count.ToString(), Csv(string.Join(", ", tags.Where(t => t != "")))
                    }));
                }
                try { File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true)); }
                catch (Exception ex) { Ui.Error(this, ex.Message); }
            }
        }

        private static string Csv(string s)
        {
            s = s ?? "";
            return s.IndexOfAny(new[] { ';', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}
