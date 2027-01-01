using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;
using AutomationCad.Forms;

namespace AutomationCad.Drawing
{
    public enum CadTool { Select, Wire, Line, Rect, Circle, Text, Symbol, Trim, Table }

    /// <summary>The drawing area: shows one page and handles zoom/pan, selection and the drawing tools.</summary>
    public partial class CadCanvas : Control
    {
        private const string ClipboardPrefix = "AUTOMATIONCAD-ENTITIES:";

        private Project project;
        private Page page;
        private float zoom = 3f;                       // pixels per mm
        private PointF origin = new PointF(-5, -5);    // page coordinate shown at the top-left corner of the control

        private readonly List<Entity> selection = new List<Entity>();
        private readonly List<PointF> draft = new List<PointF>();
        private PointF cursor;                         // snapped cursor position (page mm)

        private enum Drag { None, Move, Grip, Segment, Box, Pan, Label, Own, Link, WireText }
        private bool railDrag;
        private WireEntity dragWire;                   // its number is pulled along it, or to its other side
        private WireText.Keeper texts;                 // the wires as they were before the drag: their numbers go along
        private TextEntity dragOwn;                    // a component's own text that is pulled to another place
        private SymbolEntity dragOwnOf;
        private Drag drag = Drag.None;
        private PointF dragLast, boxStart, boxEnd;
        private Point panStart;
        private bool dragMoved, panMoved;
        private int gripIndex;

        // a wire being edited: original points, which ends are held by other parts, the dragged segment
        private class WireHold
        {
            public WireEntity Wire;
            public List<PointF> Orig;
            public bool Start, End;
        }
        private List<WireHold> holds = new List<WireHold>();
        private List<PointF> gripOrig;
        private PointF lastGrip;
        private int segIndex;

        /// <summary>Remembers the selected wires and whether their ends sit on parts that do not move with them.</summary>
        private List<WireHold> HoldsOf(IEnumerable<WireEntity> wires)
        {
            List<WireHold> list = new List<WireHold>();
            foreach (WireEntity w in wires)
            {
                if (w.Points.Count < 2) continue;
                list.Add(new WireHold
                {
                    Wire = w, Orig = new List<PointF>(w.Points),
                    Start = WireEdit.Anchored(page, w, w.Points[0], selection, Shown),
                    End = WireEdit.Anchored(page, w, w.Points[w.Points.Count - 1], selection, Shown)
                });
            }
            return list;
        }

        /// <summary>After a wire was drawn or moved: tidy its corners and join it with wires that continue it end to end.</summary>
        private void TidyWires(IEnumerable<WireEntity> wires)
        {
            foreach (WireEntity w in wires.Distinct().ToList())
            {
                if (!page.Entities.Contains(w) || w.Points.Count < 2) continue;
                List<PointF> n = WireStretch.Normalize(w.Points);
                w.Points.Clear();
                w.Points.AddRange(n);
                foreach (WireEntity gone in WireEdit.Join(page, w, Shown)) selection.Remove(gone);
            }
        }

        private bool autoFit = true, autoWidth;        // the sheet as wide as the window; keep the sheet fitted to the window until the user zooms or pans

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetFocus();

        // wires that follow the moved / rotated parts ("rubber band")
        private List<WireStretch.Attachment> rubber = new List<WireStretch.Attachment>();
        private PointF dragStart;

        private readonly SlimScrollBar hbar = new SlimScrollBar(false), vbar = new SlimScrollBar(true);
        private ExplodeInfo lastExplode;               // the symbol exploded last, so it can be saved again with the same origin

        private string placeSymbol = "";
        private string placeKey = "", placeKeyText = "";            // a translation text placed with clicks

        /// <summary>Drag and drop formats: a translation key ("KEY\ntext") and a symbol id.</summary>
        public const string DragKey = "AutomationCad.Key", DragSymbol = "AutomationCad.Symbol";
        private PointF? dropAt;                                       // where a dragged symbol or text would land
        private int placeRot;
        private bool placeMirror;

        public CadTool Tool { get; private set; }
        public bool ShowGrid { get; set; }
        public bool SnapEnabled { get; set; }
        public float SnapStep { get; set; }
        public float GridStep { get; set; }

        /// <summary>Marks wire ends that are not connected to anything (on screen only, never printed).</summary>
        public bool ShowOpenEnds { get; set; }

        /// <summary>Marks the connection points of the components (on screen only, never printed).</summary>
        public bool ShowPins { get; set; }

        /// <summary>The Text tool: fills in a new text; false when cancelled.</summary>
        public Func<TextEntity, bool> NewText;

        /// <summary>Asks the numbers of wires that were separated (original label, the pieces). The pieces' labels may be changed.</summary>
        public Action<string, List<WireEntity>> AskSplitNumbers;

        /// <summary>Right click in the Select tool: screen position and the part under the mouse (or null).</summary>
        public event Action<Point, Entity> ContextMenuRequested;

        /// <summary>Double click on a text: its window, with every language.</summary>
        public Action<TextEntity> EditText;
        /// <summary>A double-click on the title block: what stands in it.</summary>
        public Action EditSheet;
        /// <summary>Only the paper, without frame and title block (the component editor).</summary>
        public bool Bare { get; set; }

        /// <summary>Only to look at and to copy from (a page of another project).</summary>
        public bool ReadOnly { get; set; }
        /// <summary>A double-click on a line, rectangle or circle: its properties.</summary>
        public Action<Entity> EditOther;
        /// <summary>A symbol was double-clicked: its window with tag, part number and texts.</summary>
        public Action<SymbolEntity> EditFields;
        public Action<ParamTableEntity> EditTable;
        /// <summary>A wire was double-clicked: its number.</summary>
        public Action<WireEntity> EditWire;
        /// <summary>Asked first on Ctrl+V: returns true when the clipboard held something else than drawing parts and it was pasted (a page).</summary>
        public Func<bool> PasteOther;

        /// <summary>Cut wires automatically where a symbol is placed on them.</summary>
        public bool AutoBreakWires { get; set; }

        /// <summary>Option whose parts are highlighted (others pale), or "".</summary>
        public string HighlightOption { get; set; }

        public event EventHandler SelectionChanged;
        /// <summary>G: where the picked wire goes (Forms\FollowForm).</summary>
        public Action FollowWire;
        public event EventHandler PageChanged;      // content was modified
        public event EventHandler ToolChanged;
        public event EventHandler CursorMoved;
        /// <summary>The zoom or the shown part of the sheet changed.</summary>
        public event EventHandler ViewMoved;
        /// <summary>A library symbol was placed on the page (its id).</summary>
        public event Action<string> SymbolPlaced;

        // ---------------------------------------------------------------- short messages over the drawing
        private string toast;
        private bool toastWarning;
        private Timer toastTimer;

        /// <summary>
        /// Shows a short message at the bottom of the drawing for a few seconds: feedback for actions that change nothing
        /// visible (copied, saved, nothing to paste ...).
        /// </summary>
        public void ShowToast(string text, bool warning = false)
        {
            toast = string.IsNullOrEmpty(text) ? null : text;
            toastWarning = warning;
            if (toastTimer == null)
            {
                toastTimer = new Timer();
                toastTimer.Tick += delegate { toastTimer.Stop(); toast = null; Invalidate(); };
                Disposed += delegate { toastTimer.Dispose(); };
            }
            toastTimer.Stop();
            if (toast != null)
            {
                toastTimer.Interval = Math.Min(9000, 2200 + toast.Length * 45);       // longer texts stay longer
                toastTimer.Start();
            }
            Invalidate();
        }

        private void DrawToast(Graphics g)
        {
            if (toast == null) return;
            using (Font f = new Font("Segoe UI", 9.5f))
            {
                int max = Math.Max(120, ViewW - 60);
                Size size = TextRenderer.MeasureText(g, toast, f, new Size(max, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                int w = Math.Min(max, size.Width) + 28, h = size.Height + 16;
                Rectangle r = new Rectangle((ViewW - w) / 2, ViewH - h - 18, w, h);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = new GraphicsPath())
                {
                    int d = Math.Min(h, 18);
                    path.AddArc(r.X, r.Y, d, d, 180, 90);
                    path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                    path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                    path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                    path.CloseFigure();
                    using (SolidBrush b = new SolidBrush(toastWarning ? Color.FromArgb(240, 150, 70, 0) : Color.FromArgb(235, 40, 44, 52))) g.FillPath(b, path);
                }
                TextRenderer.DrawText(g, toast, f, Rectangle.Inflate(r, -14, -8), Color.White,
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        public CadCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.AroundSheet;
            ShowGrid = true;
            Disposed += delegate { if (gridPicture != null) { gridPicture.Dispose(); gridPicture = null; } };
            SnapEnabled = true;
            SnapStep = 2.5f;
            GridStep = 5f;
            ShowOpenEnds = true;
            ShowPins = true;
            AutoBreakWires = true;
            HighlightOption = "";
            TabStop = true;
            AllowDrop = true;
            Controls.Add(hbar);
            Controls.Add(vbar);
            hbar.Scrolled += delegate { origin = new PointF((float)hbar.Value, origin.Y); autoFit = false; Invalidate(); };
            vbar.Scrolled += delegate { origin = new PointF(origin.X, (float)vbar.Value); autoFit = false; Invalidate(); };
        }

        // drawing area without the scroll bars
        private int ViewW { get { return Math.Max(1, Width - SlimScrollBar.BarSize); } }
        private int ViewH { get { return Math.Max(1, Height - SlimScrollBar.BarSize); } }

        private void UpdateBars()
        {
            int b = SlimScrollBar.BarSize;
            vbar.SetBounds(Width - b, 0, b, Math.Max(0, Height - b));
            hbar.SetBounds(0, Height - b, Math.Max(0, Width - b), b);
            float vw = ViewW / zoom, vh = ViewH / zoom;
            if (project == null) { hbar.SetRange(0, 1, 1, 0); vbar.SetRange(0, 1, 1, 0); return; }
            // the sheet with some room around it, and always the part that is shown now
            RectangleF content = RectangleF.Union(new RectangleF(-25, -25, project.SheetWidth + 50, project.SheetHeight + 50),
                new RectangleF(origin.X, origin.Y, vw, vh));
            hbar.SetRange(content.Left, content.Right, vw, origin.X);
            vbar.SetRange(content.Top, content.Bottom, vh, origin.Y);
        }

        /// <summary>Call after zoom or scroll position changed.</summary>
        private void ViewChanged()
        {
            UpdateBars();
            Invalidate();
            if (ViewMoved != null) ViewMoved(this, EventArgs.Empty);
        }

        /// <summary>Zoom in percent: 100 % shows the drawing in its real size (at 96 dpi).</summary>
        public float ZoomPercent { get { return zoom * 25.4f / 96f * 100f; } }

        /// <summary>Sets the zoom in percent; the middle of the view stays where it is.</summary>
        public void SetZoomPercent(float percent)
        {
            if (project == null) return;
            autoWidth = false;
            PointF middle = new PointF(origin.X + ViewW / 2f / zoom, origin.Y + ViewH / 2f / zoom);
            zoom = Math.Max(0.2f, Math.Min(80f, percent / 100f * 96f / 25.4f));
            origin = new PointF(middle.X - ViewW / 2f / zoom, middle.Y - ViewH / 2f / zoom);
            autoFit = false;
            ViewChanged();
        }

        public Page Page { get { return page; } }
        public Project ShownProject { get { return project; } }
        public IList<Entity> Selection { get { return selection; } }
        public PointF CursorPosition { get { return cursor; } }
        public bool CanUndo { get { return page != null && page.Undo.Count > 0; } }
        public bool CanRedo { get { return page != null && page.Redo.Count > 0; } }

        // ---------------------------------------------------------------- page / view
        public void SetPage(Project prj, Page pg)
        {
            if (spotOn && !spotSetting && (pg != page || prj != project)) LeaveSpot(false);
            together = null;
            project = prj;
            page = pg;
            selection.Clear();
            draft.Clear();
            drag = Drag.None;
            if (page != null && page.Snapshot == null) page.Snapshot = Json.WriteCompact(page.ToJson());
            rubber.Clear();
            lastExplode = null;
            OnSelectionChanged();
            ViewChanged();
        }

        public void ZoomFit()
        {
            if (project == null || ViewW < 20 || ViewH < 20) { UpdateBars(); return; }
            float zx = (ViewW - 20) / project.SheetWidth, zy = (ViewH - 20) / project.SheetHeight;
            zoom = Math.Max(0.2f, Math.Min(zx, zy));
            origin = new PointF(-(ViewW / zoom - project.SheetWidth) / 2, -(ViewH / zoom - project.SheetHeight) / 2);
            autoFit = true;
            autoWidth = false;
            ViewChanged();
        }

        /// <summary>The sheet as wide as the window (it stays so when the window changes its size); the height where it was.</summary>
        public void ZoomWidth()
        {
            if (project == null || ViewW < 20 || ViewH < 20) { UpdateBars(); return; }
            float middle = autoFit ? 0 : origin.Y + ViewH / 2f / zoom;
            zoom = Math.Max(0.2f, (ViewW - 12) / project.SheetWidth);
            float h = ViewH / zoom, m = 6 / zoom, y = middle - h / 2;
            y = Math.Max(-m, Math.Min(y, project.SheetHeight + m - h));
            if (h > project.SheetHeight) y = -(h - project.SheetHeight) / 2;
            origin = new PointF(-(ViewW / zoom - project.SheetWidth) / 2, y);
            autoFit = false;
            autoWidth = true;
            ViewChanged();
        }

        private float workZoom;                        // the zoom worked with before the whole sheet was shown

        /// <summary>Z: from the whole sheet to the zoom worked with last, at the mouse, and back to the whole sheet.</summary>
        public void ToggleZoom()
        {
            if (project == null) return;
            if (!autoFit) { workZoom = zoom; ZoomFit(); return; }
            Point at = PointToClient(MousePosition);
            if (!ClientRectangle.Contains(at)) at = new Point(ViewW / 2, ViewH / 2);
            PointF p = ToPage(at);
            zoom = Math.Min(80f, Math.Max(workZoom, zoom * 1.6f));
            origin = new PointF(p.X - at.X / zoom, p.Y - at.Y / zoom);
            autoFit = false;
            ViewChanged();
        }

        /// <summary>Nothing is being drawn, placed or selected: Esc has nothing to do on the drawing.</summary>
        public bool Idle { get { return Tool == CadTool.Select && draft.Count == 0 && selection.Count == 0 && drag == Drag.None; } }

        /// <summary>The wheel scrolls and Ctrl+wheel zooms (else the wheel zooms and Ctrl+wheel scrolls).</summary>
        public bool WheelScrolls { get; set; }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (autoFit) ZoomFit(); else if (autoWidth) ZoomWidth(); else ViewChanged();
        }

        private PointF ToPage(Point screen) { return new PointF(screen.X / zoom + origin.X, screen.Y / zoom + origin.Y); }

        private PointF Snap(PointF p)
        {
            if (!SnapEnabled || SnapStep <= 0) return new PointF((float)Math.Round(p.X, 1), (float)Math.Round(p.Y, 1));
            return new PointF((float)Math.Round(p.X / SnapStep) * SnapStep, (float)Math.Round(p.Y / SnapStep) * SnapStep);
        }

        private float Tolerance { get { return Math.Max(0.6f, 5f / zoom); } }

        /// <summary>Wire ends are pulled onto a nearby pin, even when the pin is not on the grid.</summary>
        private PointF SnapToPin(PointF raw, PointF snapped)
        {
            if (page == null) return snapped;
            float best = Math.Max(1.5f, 9f / zoom);
            PointF? found = null;
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>().Where(Shown))
                foreach (PointF pin in s.PinPositions())
                {
                    float d = Geo.Dist(pin, raw);
                    if (d < best) { best = d; found = pin; }
                }
            return found ?? snapped;
        }

        private bool GripIsWireEnd
        {
            get
            {
                WireEntity w = selection.Count == 1 ? selection[0] as WireEntity : null;
                int count = gripOrig != null ? gripOrig.Count : w == null ? 0 : w.Points.Count;
                return w != null && (gripIndex == 0 || gripIndex == count - 1);
            }
        }

        private List<WireStretch.Attachment> AttachedWires() { return WireStretch.FindAttached(page, selection, Shown); }

        /// <summary>What hangs on the moved parts alone goes with them: an arrow on a short wire, a wire that leads nowhere yet. Their wires are taken off the list.</summary>
        private List<Entity> Along(List<WireStretch.Attachment> list)
        {
            List<Entity> along = new List<Entity>();
            if (!selection.Any(e => e is SymbolEntity)) return along;
            foreach (WireStretch.Attachment r in list.ToList())
            {
                if (r.Start && r.End || WireTools.Length(r.Orig) > 13) continue;
                PointF far = r.Start ? r.Orig[r.Orig.Count - 1] : r.Orig[0];
                if (page.Entities.OfType<WireEntity>().Any(w => w != r.Wire && w.Points.Count >= 2 && w.Hit(far, 0.05f))) continue;
                List<SymbolEntity> there = page.Entities.OfType<SymbolEntity>().Where(s => !selection.Contains(s) && s.PinPositions().Any(q => Geo.Dist(q, far) < 0.05f)).ToList();
                if (there.Count > 1 || there.Any(s => !Xref.IsReference(s))) continue;
                along.Add(r.Wire);
                along.AddRange(there);
                list.Remove(r);
            }
            return along;
        }

        private List<Entity> along = new List<Entity>();

        private void ApplyRubber(List<WireStretch.Attachment> list, Func<PointF, PointF> f)
        {
            // a wire shaped by hand: only what hangs on it is stretched; moved, turned or mirrored parts: their wires find the best way
            if (drag == Drag.Grip || drag == Drag.Segment || selection.All(e => e is WireEntity)) WireStretch.Apply(list, f, page.Entities.OfType<WireEntity>().Where(Shown));
            else WireRoute.Apply(list, page, selection, f, Shown, together ?? (together = project == null ? null : project.Together()));
            if (texts != null) texts.Apply(turning ? selection : null);
        }

        private Func<string, string, bool> together;

        /// <summary>A wire pulled by hand would lie on another one, or touch it with a corner.</summary>
        private bool Lands(IList<PointF> was, IList<PointF> now, WireEntity wire)
        {
            if (together == null && project != null) together = project.Together();
            return WireRoute.Lands(was, now, wire, page.Entities.OfType<WireEntity>().Where(w => Shown(w) && rubber.All(r => r.Wire != w) && (together == null || together(w.Opt, wire.Opt))));
        }

        private bool copying;
        private PointF gripTip;

        /// <summary>Ctrl while the parts are pulled: they stay, copies go along with the mouse (they get new tags when they are put down).</summary>
        private void CopyUnderMouse()
        {
            List<Entity> made = selection.Where(e => !(e is RawEntity)).Select(e => e.Clone()).ToList();
            if (made.Count == 0) return;
            selection.Clear();
            heldCard = made.Count == 1 && PlcLine.IsCard(made[0] as SymbolEntity) ? (SymbolEntity)made[0] : null;
            foreach (Entity e in made)
            {
                e.Id = page.NewId();
                page.Entities.Add(e);
                selection.Add(e);
            }
            rubber = new List<WireStretch.Attachment>();
            along = new List<Entity>();
            holds = new List<WireHold>();
            texts = null;
            copying = true;
            OnSelectionChanged();
        }

        /// <summary>Esc while something is pulled: everything is where it was.</summary>
        private bool CancelDrag()
        {
            if (drag == Drag.Box) { drag = Drag.None; Invalidate(); return true; }
            if (drag != Drag.Move && drag != Drag.Grip && drag != Drag.Segment && drag != Drag.Label && drag != Drag.Own && drag != Drag.WireText || page.Snapshot == null) return false;
            List<string> ids = selection.Select(e => e.Id).ToList();
            drag = Drag.None;
            copying = dragMoved = false;
            rubber = new List<WireStretch.Attachment>();
            holds = new List<WireHold>();
            along = new List<Entity>();
            texts = null;
            dragWire = null;
            dragOwn = null;
            dragLabel = null;
            Capture = false;
            page.LoadJson(Json.ParseObject(page.Snapshot), true);
            selection.Clear();
            selection.AddRange(page.Entities.Where(e => ids.Contains(e.Id)));
            OnSelectionChanged();
            Invalidate();
            return true;
        }

        private CadTool lastTool = CadTool.Wire;
        private string lastSymbol = "";

        /// <summary>Space: the tool or the component used last, again.</summary>
        public void Repeat()
        {
            if (!Editable || Tool != CadTool.Select || drag != Drag.None) return;
            if (lastTool == CadTool.Symbol && lastSymbol != "") StartPlaceSymbol(lastSymbol);
            else if (lastTool != CadTool.Symbol) SetTool(lastTool);
        }

        /// <summary>Enter, F2: the window of the selected part, as with a double-click. False: nothing with a window is selected.</summary>
        public bool EditSelected()
        {
            if (Tool != CadTool.Select || draft.Count > 0 || selection.Count != 1 || !Editable || ReadOnly) return false;
            Entity one = selection[0];
            SymbolEntity s = one as SymbolEntity;
            TextEntity t = one as TextEntity;
            WireEntity w = one as WireEntity;
            ParamTableEntity table = one as ParamTableEntity;
            if (s != null && EditFields != null) EditFields(s);
            else if (t != null && EditText != null) EditText(t);
            else if (w != null && EditWire != null) EditWire(w);
            else if (table != null && EditTable != null) EditTable(table);
            else if (EditOther != null) EditOther(one);
            else return false;
            return true;
        }

        /// <summary>Larger or smaller; the place under the mouse stays, or the middle when the mouse is elsewhere.</summary>
        public void ZoomBy(float factor)
        {
            if (project == null) return;
            Point m = PointToClient(MousePosition);
            if (!ClientRectangle.Contains(m)) m = new Point((int)(ViewW / 2), (int)(ViewH / 2));
            autoFit = autoWidth = false;
            PointF before = ToPage(m);
            zoom = Math.Max(0.2f, Math.Min(80f, zoom * factor));
            origin = new PointF(before.X - m.X / zoom, before.Y - m.Y / zoom);
            ViewChanged();
        }

        private bool turning;

        /// <summary>The wire whose number or description stands there.</summary>
        private WireEntity NumberAt(PointF p)
        {
            return page.Entities.OfType<WireEntity>().Where(Pickable).LastOrDefault(w =>
            {
                TextEntity a = WireText.Number(w), b = WireText.Note(w);
                return a != null && Labels.TextBox(a).Contains(p) || b != null && Labels.TextBox(b).Contains(p);
            });
        }

        // ---------------------------------------------------------------- tools
        public void SetTool(CadTool tool)
        {
            draft.Clear();
            trimPreview = null;
            if (tool != CadTool.Select && tool != CadTool.Table && !(tool == CadTool.Text && placeKey != "")) lastTool = tool;
            Tool = tool;
            if (tool != CadTool.Symbol) placeSymbol = "";
            hotLink = null;
            if (tool != CadTool.Text) placeKey = placeKeyText = "";
            if (tool != CadTool.Select) ClearSelection();
            Cursor = tool == CadTool.Select ? Cursors.Default : tool == CadTool.Trim ? Cursors.Hand : Cursors.Cross;
            if (ToolChanged != null) ToolChanged(this, EventArgs.Empty);
            Invalidate();
        }

        /// <summary>Places a text with a translation key with each click (Esc or right-click: stop).</summary>
        public void StartPlaceKey(string key, string text)
        {
            SetTool(CadTool.Text);
            placeKey = key ?? "";
            placeKeyText = text ?? "";
            Focus();
            Invalidate();
        }

        public bool PlacingKey { get { return Tool == CadTool.Text && placeKey != ""; } }

        // ------------------------------------------------------------ drag and drop from the side panels
        private static string DropKind(DragEventArgs e)
        {
            if (e.Data == null) return null;
            if (e.Data.GetDataPresent(DragSymbol)) return DragSymbol;
            if (e.Data.GetDataPresent(DragKey)) return DragKey;
            return null;
        }

        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); OnDragOver(e); }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            string kind = DropKind(e);
            if (kind == null || !Editable) { e.Effect = DragDropEffects.None; if (dropAt != null) { dropAt = null; Invalidate(); } return; }
            e.Effect = DragDropEffects.Copy;
            PointF p = Snap(ToPage(PointToClient(new Point(e.X, e.Y))));
            if (dropAt == null || dropAt.Value != p) { dropAt = p; dropKind = kind; dropData = Convert.ToString(e.Data.GetData(kind)); Invalidate(); }
        }

        private string dropKind, dropData;

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            dropAt = null;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            dropAt = null;
            string kind = DropKind(e);
            if (kind == null || !Editable) { Invalidate(); return; }
            PointF p = Snap(ToPage(PointToClient(new Point(e.X, e.Y))));
            string data = Convert.ToString(e.Data.GetData(kind));
            if (kind == DragSymbol) PlaceSymbolAt(data, p);
            else
            {
                string[] parts = data.Split(new[] { '\n' }, 2);
                AddEntity(new TextEntity { X = p.X, Y = p.Y, Key = parts[0], Text = parts.Length > 1 ? parts[1] : "" });
            }
            Focus();
            Invalidate();
        }

        private void PlaceSymbolAt(string symbolId, PointF p)
        {
            int rot;
            bool mirror;
            SymbolDef def = App.Lib.FindSymbol(Placing.Split(symbolId, out rot, out mirror));
            if (Tool == CadTool.Symbol) { rot = placeRot; mirror = placeMirror; }
            if (def == null) return;
            if (def.Id == Rails.SymbolId)
            {
                SetTool(CadTool.Select);
                if (PlaceRail != null) PlaceRail(p);
                return;
            }
            SymbolEntity placed = new SymbolEntity
            {
                Symbol = def.Id, X = p.X, Y = p.Y, Rot = rot, Mirror = mirror,
                Tag = def.Card != "" ? PlcLine.TagFor(project, def) : project.NextTag(def.TagPrefix)
            };
            if (def.Card != "") placed.Component = def.Card;
            PlcLine.Slot slot = PlcLine.Find(page, def, p);
            for (int i = 0; i < def.Pins.Count; i++) if (def.Pins[i].Color != "") placed.SetColor(i, def.Pins[i].Color);
            AddEntityNoCommit(placed);
            if (slot != null) PlcLine.Insert(page, placed, slot, LineEnds.X, LineEnds.Y);
            AfterSplits(BreakUnder(new[] { placed }));      // a symbol put on a wire cuts it at its pins
            if (placed.Tag == "" && Numbers.IsTerminal(placed))
                placed.Tag = Numbers.Propose(project, new List<KeyValuePair<Page, SymbolEntity>> { new KeyValuePair<Page, SymbolEntity>(page, placed) }, Numbers.MainStrip(project), (lastTerminal > 0 ? lastTerminal : Numbers.Of(project)[0].Highest) + 1)[0].Tag;
            NoteTerminal(placed);
            CommitChange();
            if (SymbolPlaced != null) SymbolPlaced(def.Placings.Any(x => x.Rot == rot && x.Mirror == mirror) ? Placing.Key(def.Id, rot, mirror) : def.Id);
        }

        private PointF LineEnds { get { RectangleF a = Renderer.DrawingArea(project); return new PointF(a.Left + 2.5f, a.Right - 2.5f); } }

        /// <summary>Where a held card would snap in: its frame, and a bar where the others open.</summary>
        private void DrawSlot(Graphics g, SymbolDef def, PointF at, SymbolEntity self)
        {
            PlcLine.Slot slot = PlcLine.Find(page, def, at, self);
            if (slot == null) return;
            RectangleF b = slot.Box;
            if (slot.Left != null && slot.Right != null)
            {
                g.DrawLine(Renderer.GetPen(Renderer.SelectColor, 1.2f, LineStyle.Solid), slot.Edge, b.Top - 3, slot.Edge, b.Bottom + 3);
                using (SolidBrush fill = new SolidBrush(Renderer.SelectColor))
                    foreach (int d in new[] { -1, 1 }) foreach (float y in new[] { b.Top - 3, b.Bottom + 3 })
                        g.FillPolygon(fill, new[] { new PointF(slot.Edge + d * 1.5f, y - 1.6f), new PointF(slot.Edge + d * 4.3f, y), new PointF(slot.Edge + d * 1.5f, y + 1.6f) });
            }
            else g.DrawRectangle(Renderer.GetPen(Renderer.SelectColor, 0.5f, LineStyle.Dashed), b.X, b.Y, b.Width, b.Height);
        }

        private SymbolEntity heldCard;           // the only selected part is a PLC card
        private PointF heldFrom;

        /// <summary>A card was pulled somewhere else: its old line closes, the new one opens.</summary>
        private void DropCard(bool wasCopied)
        {
            SymbolEntity c = heldCard;
            if (c == null || !page.Entities.Contains(c)) return;
            PlcLine.Slot slot = PlcLine.Find(page, c.Def, new PointF(c.X, c.Y), c);
            if (!wasCopied)
            {
                RectangleF gap = PlcLine.BoxOf(c.Def, heldFrom);
                PlcLine.Close(page, gap, heldFrom.Y, c);
                slot = PlcLine.Again(page, c, slot);
            }
            if (slot != null) PlcLine.Insert(page, c, slot, LineEnds.X, LineEnds.Y);
        }

        /// <summary>A supply line was dropped at this height: the window asks its name.</summary>
        public Action<PointF> PlaceRail;

        /// <summary>The number given last: the next new terminal goes on from it.</summary>
        private int lastTerminal;
        private void NoteTerminal(SymbolEntity s)
        {
            string strip, no;
            int n;
            Numbers.Split(s.Tag, out strip, out no);
            if (Numbers.IsTerminal(s) && int.TryParse(no, out n) && n > 0 && Numbers.PotentialAt(page, s.PinPositions(), WireTools.Nets(page.Entities.OfType<WireEntity>().Where(w => w.Points.Count >= 2).ToList()), s, strip) == "") lastTerminal = n;
        }

        /// <summary>Parts that are gone from the page (arrows of a supply line) leave the selection.</summary>
        public void Prune()
        {
            if (page != null && selection.RemoveAll(e => !page.Entities.Contains(e)) > 0) OnSelectionChanged();
            Invalidate();
        }

        private void GhostRail(Graphics g, float y)
        {
            float right = project.SheetWidth - 25;
            g.DrawLine(Renderer.GetPen(Renderer.SelectColor, 0.35f, LineStyle.Solid), 25, y, right, y);
            foreach (float x in new[] { 25f, right }) Renderer.DrawSymbol(g, new SymbolEntity { Symbol = "ref_continue", X = x, Y = y }, Renderer.SelectColor);
        }

        private static void DrawGhostText(Graphics g, string key, string fallback, PointF at)
        {
            TextEntity t = new TextEntity { Key = key, Text = fallback, X = at.X, Y = at.Y };
            string shown = t.DisplayText;
            Renderer.DrawText(g, shown == "" ? key : shown, at.X, at.Y, t.Size, t.Align, t.VAlign, 0, false, Renderer.SelectColor);
        }

        public void StartPlaceSymbol(string symbolId)
        {
            SetTool(CadTool.Symbol);
            placeSymbol = Placing.Split(symbolId, out placeRot, out placeMirror);
            lastSymbol = symbolId;
            Focus();
            Invalidate();
        }

        private bool Editable { get { return page != null && page.LoadError == null; } }

        /// <summary>True while an option is being edited: new parts belong to it, parts hidden by it are shown pale.</summary>
        private bool EditMode { get { return project != null && project.EditOption != ""; } }
        private bool Shown(Entity e) { return project.Visible(e.Opt); }
        private bool Pickable(Entity e) { return !(e is RawEntity) && (Shown(e) || EditMode); }

        /// <summary>Call after every modification of the page: records the undo step and marks the page as modified.</summary>
        public void CommitChange()
        {
            if (page == null) return;
            string now = Json.WriteCompact(page.ToJson());
            if (now == page.Snapshot) { Invalidate(); return; }
            if (page.Snapshot != null) page.PushUndo(page.Snapshot);
            page.Redo.Clear();
            page.Snapshot = now;
            page.Modified = true;
            if (PageChanged != null) PageChanged(this, EventArgs.Empty);
            Invalidate();
        }

        public void Undo() { Restore(true); }
        public void Redo() { Restore(false); }

        private void Restore(bool undo)
        {
            if (!Editable) return;
            Stack<string> from = undo ? page.Undo : page.Redo, to = undo ? page.Redo : page.Undo;
            if (from.Count == 0) return;
            if (page.Snapshot == null) page.Snapshot = Json.WriteCompact(page.ToJson());
            to.Push(page.Snapshot);
            page.Snapshot = from.Pop();
            page.LoadJson(Json.ParseObject(page.Snapshot), true);
            page.Modified = true;
            selection.Clear();
            draft.Clear();
            OnSelectionChanged();
            if (PageChanged != null) PageChanged(this, EventArgs.Empty);
            Invalidate();
        }

        private void OnSelectionChanged()
        {
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        public void ClearSelection()
        {
            if (selection.Count == 0) return;
            selection.Clear();
            OnSelectionChanged();
            Invalidate();
        }

        public void SelectAll()
        {
            if (!Editable) return;
            if (Tool != CadTool.Select) SetTool(CadTool.Select);
            selection.Clear();
            selection.AddRange(page.Entities.Where(e => !(e is RawEntity) && Shown(e)));
            OnSelectionChanged();
            Invalidate();
        }

        public void DeleteSelection()
        {
            if (!Editable || selection.Count == 0) return;
            foreach (Entity e in selection)
            {
                // While an option is edited, common parts are not deleted: they are only switched off for that option.
                bool ownPart = !EditMode || string.Equals(OptionExpr.Primary(e.Opt), project.EditOption, StringComparison.OrdinalIgnoreCase);
                if (ownPart) page.Entities.Remove(e);
                else e.Opt = OptionExpr.With(e.Opt, project.EditOption, false);
            }
            foreach (SymbolEntity c in selection.OfType<SymbolEntity>().Where(x => PlcLine.IsCard(x) && !page.Entities.Contains(x)).OrderByDescending(x => x.X)) PlcLine.Close(page, PlcLine.BoxOf(c.Def, new PointF(c.X, c.Y)), c.Y);
            selection.Clear();
            OnSelectionChanged();
            CommitChange();
        }

        /// <summary>Point the selection is rotated / mirrored around: a single symbol turns around its own origin.</summary>
        private PointF SelectionPivot()
        {
            if (selection.Count == 1 && selection[0] is SymbolEntity)
                return new PointF(((SymbolEntity)selection[0]).X, ((SymbolEntity)selection[0]).Y);
            RectangleF b = RectangleF.Empty;
            bool valid = false;
            foreach (Entity e in selection)
            {
                // Texts are left out so a long label does not shift the centre of the group.
                if (e is TextEntity && selection.Count > 1) continue;
                b = Geo.Union(b, e.Bounds(), valid);
                valid = true;
            }
            if (!valid) b = selection[0].Bounds();
            float step = SnapStep > 0 ? SnapStep * 2 : 5f;      // 5 mm, so pins stay on the grid
            return new PointF((float)Math.Round((b.Left + b.Right) / 2 / step) * step, (float)Math.Round((b.Top + b.Bottom) / 2 / step) * step);
        }

        /// <summary>Rotates everything that is selected by 90 degrees; wires that end on it are stretched along.</summary>
        public void RotateSelection(bool clockwise)
        {
            if (Tool == CadTool.Symbol) { placeRot = (placeRot + (clockwise ? 90 : 270)) % 360; Invalidate(); return; }
            if (!Editable || selection.Count == 0) return;
            PointF c = SelectionPivot();
            int turns = clockwise ? 1 : 3;
            List<WireStretch.Attachment> attached = AttachedWires();
            texts = new WireText.Keeper(page);
            turning = true;
            foreach (Entity e in selection)
                for (int k = 0; k < turns; k++) e.RotateAround(c.X, c.Y);
            ApplyRubber(attached, q => { for (int k = 0; k < turns; k++) q = Geo.Rot90(q, c.X, c.Y); return q; });
            turning = false;
            OnSelectionChanged();
            CommitChange();
        }

        /// <summary>Mirrors left / right.</summary>
        public void MirrorSelection()
        {
            if (Tool == CadTool.Symbol) { placeMirror = !placeMirror; Invalidate(); return; }
            if (!Editable || selection.Count == 0) return;
            PointF c = SelectionPivot();
            List<WireStretch.Attachment> attached = AttachedWires();
            texts = new WireText.Keeper(page);
            turning = true;
            foreach (Entity e in selection) e.MirrorAround(c.X);
            ApplyRubber(attached, q => new PointF(2 * c.X - q.X, q.Y));
            turning = false;
            OnSelectionChanged();
            CommitChange();
        }

        /// <summary>Flips upside down.</summary>
        public void FlipSelection()
        {
            if (Tool == CadTool.Symbol) { placeMirror = !placeMirror; placeRot = (placeRot + 180) % 360; Invalidate(); return; }
            if (!Editable || selection.Count == 0) return;
            PointF c = SelectionPivot();
            List<WireStretch.Attachment> attached = AttachedWires();
            texts = new WireText.Keeper(page);
            turning = true;
            foreach (Entity e in selection) e.FlipAround(c.X, c.Y);
            ApplyRubber(attached, q => new PointF(q.X, 2 * c.Y - q.Y));
            turning = false;
            OnSelectionChanged();
            CommitChange();
        }

        // ---------------------------------------------------------------- own symbols
        /// <summary>Turns the selected symbols back into lines and texts.</summary>
        public bool ExplodeSelection()
        {
            if (!Editable) return false;
            List<SymbolEntity> syms = selection.OfType<SymbolEntity>().ToList();
            if (syms.Count == 0) return false;
            selection.Clear();
            lastExplode = null;
            foreach (SymbolEntity s in syms)
            {
                ExplodeInfo info;
                selection.AddRange(SymbolBuilder.Explode(page, s, out info));
                if (syms.Count == 1) lastExplode = info;
            }
            OnSelectionChanged();
            CommitChange();
            return true;
        }

        /// <summary>Symbol made of the selected parts (graphics, proposed connection points), or null without a selection.</summary>
        public SymbolDraft CreateSymbolDraft()
        {
            if (!Editable || selection.Count == 0) return null;
            return SymbolBuilder.FromSelection(page, selection, lastExplode, Shown);
        }

        /// <summary>Replaces the selected parts by one instance of the (just saved) symbol.</summary>
        public void ReplaceSelectionWithSymbol(SymbolDraft d)
        {
            if (!Editable || selection.Count == 0) return;
            foreach (Entity e in selection) page.Entities.Remove(e);
            SymbolEntity s = new SymbolEntity { Symbol = d.Id, X = d.Origin.X, Y = d.Origin.Y, Rot = d.Rot, Mirror = d.Mirror, Opt = d.Opt };
            if (d.FromExplode != null)
            {
                s.Tag = d.FromExplode.Tag;
                s.Component = d.FromExplode.Component;
                s.Description = d.FromExplode.Description;
            }
            else s.Tag = project.NextTag(d.TagPrefix);
            s.Id = page.NewId();
            page.Entities.Add(s);
            selection.Clear();
            selection.Add(s);
            lastExplode = null;
            OnSelectionChanged();
            CommitChange();
        }

        /// <summary>Puts the selection into an option (true), switches it off for that option (false) or removes the option from it (null).</summary>
        public void SetSelectionOption(string optionId, bool? state)
        {
            if (!Editable || selection.Count == 0 || string.IsNullOrEmpty(optionId)) return;
            foreach (Entity e in selection) e.Opt = OptionExpr.With(e.Opt, optionId, state);
            OnSelectionChanged();
            CommitChange();
        }

        /// <summary>Selects an entity by id (used by the verification list).</summary>
        public void SelectById(string id)
        {
            if (page == null) return;
            Entity e = page.Entities.FirstOrDefault(x => x.Id == id);
            if (Tool != CadTool.Select) SetTool(CadTool.Select);
            selection.Clear();
            if (e != null)
            {
                selection.Add(e);
                RectangleF b = e.Bounds();
                // already in sight: the page stays as it is, so one keeps one's bearings
                RectangleF view = new RectangleF(origin.X, origin.Y, ViewW / zoom, ViewH / zoom);
                if (!RectangleF.Inflate(view, -view.Width * 0.04f, -view.Height * 0.04f).Contains(b))
                {
                    origin = new PointF((b.Left + b.Right) / 2 - ViewW / zoom / 2, (b.Top + b.Bottom) / 2 - ViewH / zoom / 2);
                    autoFit = false;
                }
                Point(b);
            }
            OnSelectionChanged();
            ViewChanged();
        }

        public void CopySelection()
        {
            if (selection.Count == 0) { ShowToast(L.T("Nothing is selected: select the parts to copy first."), true); return; }
            List<object> arr = new List<object>();
            foreach (Entity e in selection) arr.Add(e.ToJson());
            // the project's own texts of the parts, so they arrive in another project in all languages
            JsonObject keys = new JsonObject();
            foreach (string k in selection.SelectMany(e => e.OwnTexts).Select(t => t.Key).Where(k => !string.IsNullOrEmpty(k)).Distinct())
                if (project.Translations.ContainsKey(k)) keys[k] = project.Translations[k].ToJson();
            if (keys.Keys.Any())
            {
                JsonObject o = new JsonObject();
                o["type"] = "translations";
                o["keys"] = keys;
                arr.Add(o);
            }
            try
            {
                Clipboard.SetText(ClipboardPrefix + Json.WriteCompact(arr));
                ShowToast(string.Format(L.T("{0} part(s) copied. Ctrl+V pastes them at the mouse position, on any page."), selection.Count));
            }
            catch (Exception) { ShowToast(L.T("The clipboard is in use by another program. Try again."), true); }
        }

        /// <summary>Are copied drawing parts on the clipboard?</summary>
        public static bool ClipboardHasParts()
        {
            try { return Clipboard.ContainsText() && Clipboard.GetText().StartsWith(ClipboardPrefix, StringComparison.Ordinal); }
            catch (Exception) { return false; }
        }

        public void CutSelection()
        {
            CopySelection();
            DeleteSelection();
        }

        public void Paste()
        {
            if (!Editable) return;
            string text;
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch { return; }
            if (!text.StartsWith(ClipboardPrefix, StringComparison.Ordinal))
            {
                ShowToast(L.T("Nothing to paste: copy parts of a drawing first (Ctrl+C)."), true);
                return;
            }
            List<object> arr;
            try { arr = Json.Parse(text.Substring(ClipboardPrefix.Length)) as List<object>; }
            catch { return; }
            if (arr == null || arr.Count == 0) return;

            List<Entity> items = new List<Entity>();
            foreach (object x in arr)
            {
                JsonObject o = x as JsonObject;
                if (o != null && o.Str("type") == "translations")
                {
                    JsonObject keys = o.Obj("keys");
                    if (keys != null)
                        foreach (string k in keys.Keys)
                            if (App.FindTranslationIn(project, App.Lib, k) == null) { project.Translations[k] = LocText.FromJson(keys[k]); project.TranslationsModified = true; }
                    continue;
                }
                if (o != null) items.Add(Entity.FromJson(o));
            }
            InsertParts(items, L.T("{0} part(s) pasted. Drag them to their place."));
        }

        /// <summary>
        /// Puts copies of parts on the page at the mouse position (pasted parts, a circuit macro). Symbols get new tags; parts of
        /// one device (same tag) keep belonging together. The parts are selected so they can be dragged to their place.
        /// </summary>
        public void InsertParts(List<Entity> items, string toast)
        {
            if (!Editable || items == null || items.Count == 0) return;
            RectangleF b = RectangleF.Empty;
            bool valid = false;
            foreach (Entity e in items) { b = Geo.Union(b, e.Bounds(), valid); valid = true; }
            PointF target = Snap(cursor);
            PointF delta = Snap(new PointF(target.X - b.Left, target.Y - b.Top));

            if (Tool != CadTool.Select) SetTool(CadTool.Select);
            selection.Clear();
            foreach (Entity e in items)
            {
                e.Move(delta.X, delta.Y);
                e.Id = page.NewId();
                if (EditMode && e.Opt == "") e.Opt = project.EditOption;
                page.Entities.Add(e);
                selection.Add(e);
            }
            Retagger.Apply(project, items);
            OnSelectionChanged();
            CommitChange();
            if (!string.IsNullOrEmpty(toast)) ShowToast(string.Format(toast, items.Count));
        }

        private Entity HitTest(PointF p)
        {
            if (page == null) return null;
            float tol = Tolerance;
            // Lines and texts first (they are small targets), then symbols.
            for (int i = page.Entities.Count - 1; i >= 0; i--)
                if (!(page.Entities[i] is SymbolEntity) && Pickable(page.Entities[i]) && page.Entities[i].Hit(p, tol)) return page.Entities[i];
            for (int i = page.Entities.Count - 1; i >= 0; i--)
                if (page.Entities[i] is SymbolEntity && Pickable(page.Entities[i]) && page.Entities[i].Hit(p, 0.5f)) return page.Entities[i];
            return NumberAt(p);
        }

        private bool IsPin(PointF p)
        {
            foreach (SymbolEntity s in page.Entities.OfType<SymbolEntity>().Where(Shown))
                foreach (PointF pin in s.PinPositions())
                    if (Geo.Dist(pin, p) < 0.05f) return true;
            return false;
        }

        private void AddEntity(Entity e)
        {
            AddEntityNoCommit(e);
            CommitChange();
        }

        private void AddEntityNoCommit(Entity e)
        {
            e.Id = page.NewId();
            if (EditMode && e.Opt == "") e.Opt = project.EditOption;     // drawn while an option is edited = part of that option
            page.Entities.Add(e);
        }

        /// <summary>After wires were separated: ask the numbers of the new pieces when the wire had a number.</summary>
        private void AfterSplits(List<WireTools.Split> splits)
        {
            foreach (WireTools.Split sp in splits)
                if (sp.Pieces.Count >= 2 && sp.OriginalLabel != "" && AskSplitNumbers != null)
                    AskSplitNumbers(sp.OriginalLabel, sp.Pieces);
        }

        /// <summary>Wires that run through the given symbols are cut at their pins (only wires that can exist together with the symbol).</summary>
        private List<WireTools.Split> BreakUnder(IEnumerable<SymbolEntity> symbols)
        {
            List<WireTools.Split> all = new List<WireTools.Split>();
            if (!AutoBreakWires) return all;
            foreach (SymbolEntity s in symbols.ToList())
                all.AddRange(WireTools.BreakUnderSymbol(page, s, w => Shown(w) && project.Consistent(OptionExpr.Parse(OptionExpr.And(w.Opt, s.Opt)))));
            return all;
        }

        /// <summary>Selects the given parts (used by the wire numbering and verification windows).</summary>
        public void SelectEntities(IEnumerable<Entity> parts)
        {
            if (page == null) return;
            if (Tool != CadTool.Select) SetTool(CadTool.Select);
            selection.Clear();
            selection.AddRange(parts.Where(page.Entities.Contains));
            OnSelectionChanged();
            ShowArea(selection);
            Invalidate();
        }

        /// <summary>Moves the view (same zoom) so the given parts can be seen, when they are outside of it now.</summary>
        public void ShowArea(IEnumerable<Entity> parts)
        {
            if (page == null || ViewW < 20 || ViewH < 20) return;
            RectangleF b = RectangleF.Empty;
            bool valid = false;
            foreach (Entity e in parts) { b = Geo.Union(b, e.Bounds(), valid); valid = true; }
            if (!valid) return;
            RectangleF view = new RectangleF(origin.X, origin.Y, ViewW / zoom, ViewH / zoom);
            if (view.Contains(b)) return;
            if (b.Width > view.Width * 0.9f || b.Height > view.Height * 0.9f) { ZoomFit(); return; }
            origin = new PointF(b.X + b.Width / 2 - view.Width / 2, b.Y + b.Height / 2 - view.Height / 2);
            autoFit = false;
            ViewChanged();
        }

        /// <summary>An area as large as the window shows it (the component editor).</summary>
        public void ZoomTo(RectangleF b)
        {
            if (project == null || ViewW < 20 || ViewH < 20) return;
            zoom = Math.Max(0.5f, Math.Min(16f, Math.Min((ViewW - 60) / Math.Max(b.Width, 1), (ViewH - 60) / Math.Max(b.Height, 1))));
            origin = new PointF(b.X + b.Width / 2 - ViewW / 2f / zoom, b.Y + b.Height / 2 - ViewH / 2f / zoom);
            autoFit = autoWidth = false;
            ViewChanged();
        }

        /// <summary>Trim tool: removes the clicked part of a wire or line up to the nearest crossing on both sides.</summary>
        private List<PointF> trimPreview;

        private Entity TrimTarget(PointF raw)
        {
            float tol = Tolerance;
            for (int i = page.Entities.Count - 1; i >= 0; i--)
            {
                Entity e = page.Entities[i];
                if ((e is PolyEntity || e is RectEntity) && Pickable(e) && e.Hit(raw, tol)) return e;
            }
            return null;
        }

        /// <summary>Shows in red what a click of the trim tool would cut away.</summary>
        private void UpdateTrimPreview(PointF raw)
        {
            Entity hit = Editable ? TrimTarget(raw) : null;
            List<PointF> pv = hit == null ? null : WireTools.TrimPreview(page, hit as PolyEntity, hit as RectEntity, raw, Shown);
            bool had = trimPreview != null;
            trimPreview = pv != null && pv.Count >= 2 ? pv : null;
            if (had || trimPreview != null) Invalidate();
        }

        private void TrimAt(PointF raw)
        {
            Entity hit = TrimTarget(raw);
            trimPreview = null;
            if (hit == null) return;
            PolyEntity poly = hit as PolyEntity ?? WireTools.RectToLine(page, (RectEntity)hit);
            WireTools.TrimResult r = WireTools.Trim(page, poly, raw, Shown);
            WireTools.Split split = WireTools.ApplyTrim(page, r);
            selection.Clear();
            OnSelectionChanged();
            AfterSplits(new List<WireTools.Split> { split });
            CommitChange();
        }

        private void FinishDraft()
        {
            if (Editable && draft.Count >= 2 && (Tool == CadTool.Wire || Tool == CadTool.Line))
            {
                PolyEntity e = Tool == CadTool.Wire ? (PolyEntity)new WireEntity() : new LineEntity();
                e.Points.AddRange(draft);
                draft.Clear();
                AddEntityNoCommit(e);
                if (e is WireEntity) TidyWires(new[] { (WireEntity)e });   // a wire drawn on from the end of another becomes one wire
                CommitChange();
            }
            draft.Clear();
            Invalidate();
        }

        /// <summary>Points the next click would add (wires get an automatic corner: horizontal first, then vertical).</summary>
        private List<PointF> NextPoints(PointF p)
        {
            List<PointF> list = new List<PointF>();
            if (draft.Count > 0)
            {
                PointF last = draft[draft.Count - 1];
                if (Geo.Dist(last, p) < 0.01f) return list;
                if (Tool == CadTool.Wire && Math.Abs(last.X - p.X) > 0.01f && Math.Abs(last.Y - p.Y) > 0.01f)
                    list.Add(new PointF(p.X, last.Y));
            }
            list.Add(p);
            return list;
        }

        // ---------------------------------------------------------------- mouse
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if ((e.Button == MouseButtons.XButton1 || e.Button == MouseButtons.XButton2) && Travel != null) { Travel(e.Button == MouseButtons.XButton1 ? -1 : 1); return; }
            if (project == null || page == null) return;
            if (spotOn && e.Button == MouseButtons.Left) { LeaveSpot(true); return; }
            if (e.Button == MouseButtons.Left && backBox.Contains(e.Location) && Travel != null) { Travel(-1); return; }
            PointF raw = ToPage(e.Location);
            PointF p = Snap(raw);
            if (e.Button == MouseButtons.Left && Tool == CadTool.Select && (ModifierKeys & (Keys.Shift | Keys.Control)) == 0)
            {
                hotLink = LinkAt(raw, out hotLabel);
                if (hotLink != null) { drag = Drag.Link; return; }        // followed when the button is released on it
            }

            if (e.Button == MouseButtons.Middle && e.Clicks == 2) { ZoomFit(); return; }        // as in every CAD program
            if (e.Button == MouseButtons.Middle || e.Button == MouseButtons.Right)
            {
                drag = Drag.Pan;
                panStart = e.Location;
                panMoved = false;
                return;
            }
            if (e.Button != MouseButtons.Left || !Editable) return;

            switch (Tool)
            {
                case CadTool.Select:
                    MouseDownSelect(raw, p);
                    break;

                case CadTool.Wire:
                case CadTool.Line:
                    if (e.Clicks > 1) { FinishDraft(); break; }
                    if (Tool == CadTool.Wire) p = SnapToPin(raw, p);
                    bool first = draft.Count == 0;
                    draft.AddRange(NextPoints(p));
                    if (Tool == CadTool.Wire && !first && draft.Count >= 2 && IsPin(p)) FinishDraft();
                    Invalidate();
                    break;

                case CadTool.Rect:
                case CadTool.Circle:
                    if (draft.Count == 0) { draft.Add(p); break; }
                    PointF a = draft[0];
                    draft.Clear();
                    if (Geo.Dist(a, p) < 0.01f) break;
                    if (Tool == CadTool.Rect)
                        AddEntity(new RectEntity { X = Math.Min(a.X, p.X), Y = Math.Min(a.Y, p.Y), W = Math.Abs(p.X - a.X), H = Math.Abs(p.Y - a.Y) });
                    else
                        AddEntity(new CircleEntity { X = a.X, Y = a.Y, R = (float)Math.Round(Geo.Dist(a, p), 2) });
                    break;

                case CadTool.Text:
                    if (placeKey != "") { AddEntity(new TextEntity { X = p.X, Y = p.Y, Key = placeKey, Text = placeKeyText }); break; }
                    TextEntity fresh = new TextEntity { X = p.X, Y = p.Y };
                    if (NewText != null && NewText(fresh)) AddEntity(fresh);
                    break;

                case CadTool.Symbol:
                    PlaceSymbolAt(placeSymbol, p);
                    break;

                case CadTool.Trim:
                    TrimAt(raw);
                    break;

                case CadTool.Table:
                    ParamTableEntity table = placeTable;
                    SetTool(CadTool.Select);
                    if (table == null) break;
                    table.X = p.X;
                    table.Y = p.Y;
                    AddEntity(table);
                    break;
            }
        }

        private void MouseDownSelect(PointF raw, PointF snapped)
        {
            bool shift = (ModifierKeys & Keys.Shift) != 0;

            // Drag a corner point of the selected wire/line.
            if (!ReadOnly && selection.Count == 1 && selection[0] is PolyEntity)
            {
                PolyEntity poly = (PolyEntity)selection[0];
                for (int i = 0; i < poly.Points.Count; i++)
                    if (Geo.Dist(poly.Points[i], raw) <= Tolerance * 1.3f)
                    {
                        drag = Drag.Grip;
                        gripIndex = i;
                        dragMoved = false;
                        holds = poly is WireEntity ? HoldsOf(new[] { (WireEntity)poly }) : new List<WireHold>();
                        gripOrig = new List<PointF>(poly.Points);
                        together = null;
                        rubber = AttachedWires();
                        dragStart = poly.Points[i];
                        along = new List<Entity>();
                        // an arrow at the end of a wire comes along with the end
                        WireEntity pulled = poly as WireEntity;
                        PointF tip = dragStart;
                        if (pulled != null && pulled.Rail == "" && (i == 0 || i == poly.Points.Count - 1) && !page.Entities.OfType<WireEntity>().Any(w => w != pulled && w.Points.Count >= 2 && w.Hit(tip, 0.05f)))
                        {
                            along.AddRange(page.Entities.OfType<SymbolEntity>().Where(s => Xref.IsReference(s) && s.PinPositions().Any(q => Geo.Dist(q, tip) < 0.05f)));
                            if (along.Count > 0) holds.Clear();
                            gripTip = tip;
                        }
                        return;
                    }
            }

            Entity hit = HitTest(raw);
            // a text of a component (its function, its rating): the first click takes the component, pulled it goes to another place alone
            SymbolEntity owner = hit as SymbolEntity;
            TextEntity own = ReadOnly || owner == null || shift || selection.Count > 1 ? null : owner.PageTexts().FirstOrDefault(t => t.Field != "" && t.DisplayText != "" && Labels.TextBox(t).Contains(raw));
            if (own != null && !RectangleF.Inflate(owner.Bounds(), -0.5f, -0.5f).Contains(raw))
            {
                if (owner.FieldText(own.Field) == null) owner.SetField(own.Field, own.Text, own.Key);
                selection.Clear();
                selection.Add(owner);
                OnSelectionChanged();
                drag = Drag.Own;
                dragOwn = owner.FieldText(own.Field);
                dragOwnOf = owner;
                dragMoved = false;
                dragStart = raw;
                dragLabelFrom = new PointF(dragOwn.X, dragOwn.Y);
                Invalidate();
                return;
            }
            SymbolLabel tag = hit == null || hit is SymbolEntity ? TagAt(raw) : null;
            if (tag != null && !shift && !ReadOnly && !Labels.IsTerminal(tag.Symbol) && Pickable(tag.Symbol))
            {
                // the tag itself: it can be dragged to another place beside its symbol
                selection.Clear();
                selection.Add(tag.Symbol);
                OnSelectionChanged();
                drag = Drag.Label;
                dragLabel = tag;
                dragMoved = false;
                dragStart = raw;
                dragLabelFrom = tag.Anchor;
                Invalidate();
                return;
            }
            WireEntity numbered = hit == null || hit is WireEntity || hit is SymbolEntity ? NumberAt(raw) : null;
            if (numbered != null && !shift && !ReadOnly && Editable)
            {
                // a wire's number: it slides along its wire and to the other side, it does not leave it
                selection.Clear();
                selection.Add(numbered);
                OnSelectionChanged();
                drag = Drag.WireText;
                dragWire = numbered;
                dragMoved = false;
                dragStart = raw;
                TextEntity now = WireText.Number(numbered);
                dragLabelFrom = new PointF(now.X, now.Y);
                Invalidate();
                return;
            }
            if (hit != null)
            {
                if (shift)
                {
                    if (selection.Contains(hit)) selection.Remove(hit); else selection.Add(hit);
                }
                else if (!selection.Contains(hit))
                {
                    selection.Clear();
                    selection.Add(hit);
                }
                OnSelectionChanged();
                if (ReadOnly) { Invalidate(); return; }
                dragLast = dragStart = snapped;
                dragMoved = false;
                heldCard = selection.Count == 1 && PlcLine.IsCard(selection[0] as SymbolEntity) ? (SymbolEntity)selection[0] : null;
                if (heldCard != null) heldFrom = new PointF(heldCard.X, heldCard.Y);
                WireEntity hw = hit as WireEntity;
                railDrag = hw != null && hw.Rail != "" && !shift && selection.Count == 1 && selection[0] == hw;
                if (!railDrag && hw != null && !shift && selection.Count == 1 && selection[0] == hw && (segIndex = WireEdit.SegmentAt(hw.Points, raw, Tolerance)) >= 0)
                {
                    // a wire alone: only the segment under the mouse moves, the rest stretches (connections stay)
                    drag = Drag.Segment;
                    holds = HoldsOf(new[] { hw });
                }
                else
                {
                    drag = Drag.Move;
                    holds = HoldsOf(selection.OfType<WireEntity>());
                }
                together = null;
                rubber = AttachedWires();
                texts = new WireText.Keeper(page);
                along = drag == Drag.Move ? Along(rubber) : new List<Entity>();
                if (railDrag)
                {
                    // a supply line goes up and down as a whole, its arrows and the wires that hang on it with it
                    holds = new List<WireHold>();
                    along.AddRange(Rails.ArrowsOf(page, hw));
                }
                if (drag == Drag.Segment && holds.Count == 1)
                {
                    // only the wires that end on the dragged segment follow; the others are left exactly as they are
                    WireHold h = holds[0];
                    PointF a = h.Orig[segIndex], b = h.Orig[segIndex + 1];
                    Func<PointF, bool> follows = q => Geo.DistToSegment(q, a, b) < 0.05f
                        && !(h.Start && Geo.Dist(q, h.Orig[0]) < 0.05f) && !(h.End && Geo.Dist(q, h.Orig[h.Orig.Count - 1]) < 0.05f);
                    rubber = rubber.Where(r => (r.Start && follows(r.Orig[0])) || (r.End && follows(r.Orig[r.Orig.Count - 1]))).ToList();
                }
            }
            else
            {
                if (!shift && selection.Count > 0) { selection.Clear(); OnSelectionChanged(); }
                drag = Drag.Box;
                boxStart = boxEnd = raw;
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (project == null || page == null) return;
            if (spotOn && drag != Drag.Pan) return;
            PointF raw = ToPage(e.Location);
            PointF p = Snap(raw);
            if (Tool == CadTool.Wire || (drag == Drag.Grip && GripIsWireEnd)) p = SnapToPin(raw, p);
            bool cursorChanged = p != cursor;
            cursor = p;

            switch (drag)
            {
                case Drag.Pan:
                    int dx = e.X - panStart.X, dy = e.Y - panStart.Y;
                    if (!panMoved && Math.Abs(dx) + Math.Abs(dy) < 4) break;
                    panMoved = true;
                    autoFit = false;
                    origin = new PointF(origin.X - dx / zoom, origin.Y - dy / zoom);
                    panStart = e.Location;
                    ViewChanged();
                    break;

                case Drag.Move:
                    if (railDrag) p.X = dragLast.X;
                    // Shift: only straight up / down or sideways
                    else if ((ModifierKeys & Keys.Shift) != 0) { if (Math.Abs(p.X - dragStart.X) >= Math.Abs(p.Y - dragStart.Y)) p.Y = dragStart.Y; else p.X = dragStart.X; }
                    float mx = p.X - dragLast.X, my = p.Y - dragLast.Y;
                    if (mx == 0 && my == 0) break;
                    if (!dragMoved && !railDrag && (ModifierKeys & Keys.Control) != 0) CopyUnderMouse();
                    float tx = p.X - dragStart.X, ty = p.Y - dragStart.Y;
                    foreach (Entity ent in selection)
                    {
                        WireHold h = holds.FirstOrDefault(x => x.Wire == ent);
                        if (h != null && (h.Start || h.End))
                        {
                            // an end on a part that stays: the wire stretches instead of tearing off
                            List<PointF> pts = WireEdit.MoveAnchored(h.Orig, tx, ty, h.Start, h.End);
                            h.Wire.Points.Clear();
                            h.Wire.Points.AddRange(pts);
                        }
                        else ent.Move(mx, my);
                    }
                    foreach (Entity ent in along) ent.Move(mx, my);
                    dragLast = p;
                    dragMoved = true;
                    // wires that meet a held wire end on its pin stay there too
                    ApplyRubber(rubber, q => holds.Any(h => (h.Start && Geo.Dist(q, h.Orig[0]) < 0.05f) || (h.End && Geo.Dist(q, h.Orig[h.Orig.Count - 1]) < 0.05f))
                                             ? q : new PointF(q.X + tx, q.Y + ty));
                    Invalidate();
                    break;

                case Drag.Segment:
                    if (holds.Count == 0) break;
                    WireHold sh = holds[0];
                    PointF delta = WireEdit.SegmentDelta(sh.Orig, segIndex, p.X - dragStart.X, p.Y - dragStart.Y);
                    List<PointF> moved = WireEdit.MoveSegment(sh.Orig, segIndex, delta, sh.Start, sh.End);
                    if (moved.SequenceEqual(sh.Wire.Points)) break;
                    if (Lands(sh.Orig, moved, sh.Wire)) break;                     // not onto another line: it goes on behind it
                    sh.Wire.Points.Clear();
                    sh.Wire.Points.AddRange(moved);
                    PointF sa = sh.Orig[segIndex], sb = sh.Orig[segIndex + 1];
                    ApplyRubber(rubber, q =>
                    {
                        bool onHeldEnd = (sh.Start && Geo.Dist(q, sh.Orig[0]) < 0.05f) || (sh.End && Geo.Dist(q, sh.Orig[sh.Orig.Count - 1]) < 0.05f);
                        return !onHeldEnd && Geo.DistToSegment(q, sa, sb) < 0.05f ? new PointF(q.X + delta.X, q.Y + delta.Y) : q;
                    });
                    dragMoved = true;
                    Invalidate();
                    break;

                case Drag.Grip:
                    PolyEntity poly = (PolyEntity)selection[0];
                    if (poly is WireEntity && ((WireEntity)poly).Rail != "") p.Y = dragStart.Y;           // only its length
                    if (dragMoved && p == lastGrip) break;
                    lastGrip = p;
                    List<PointF> gp;
                    if ((ModifierKeys & Keys.Control) != 0 || !(poly is WireEntity))
                    {
                        gp = new List<PointF>(gripOrig);                // Ctrl: the point moves freely
                        gp[gripIndex] = p;
                    }
                    else gp = WireEdit.MoveCorner(gripOrig, gripIndex, p);   // wires keep horizontal / vertical segments
                    if (poly is WireEntity && !GripIsWireEnd && (ModifierKeys & Keys.Control) == 0 && Lands(gripOrig, gp, (WireEntity)poly)) break;
                    poly.Points.Clear();
                    poly.Points.AddRange(gp);
                    foreach (Entity arrow in along) arrow.Move(p.X - gripTip.X, p.Y - gripTip.Y);
                    gripTip = p;
                    PointF g0 = dragStart;
                    ApplyRubber(rubber, q => Geo.Dist(q, g0) < 0.05f ? p : q);
                    dragMoved = true;
                    Invalidate();
                    break;

                case Drag.Box:
                    boxEnd = raw;
                    Invalidate();
                    break;

                case Drag.Label:
                    if (!dragMoved && Geo.Dist(raw, dragStart) * zoom < 4) break;
                    dragMoved = true;
                    dragLabel.Symbol.TagAt = new PointF((float)Math.Round(dragLabelFrom.X + raw.X - dragStart.X, 1), (float)Math.Round(dragLabelFrom.Y + raw.Y - dragStart.Y, 1));
                    Invalidate();
                    break;

                case Drag.Own:
                    if (!dragMoved && Geo.Dist(raw, dragStart) * zoom < 4) break;
                    dragMoved = true;
                    PointF from = dragOwnOf.FromPage(dragStart), to = dragOwnOf.FromPage(raw);
                    dragOwn.X = (float)Math.Round((dragLabelFrom.X + to.X - from.X) * 2) / 2;
                    dragOwn.Y = (float)Math.Round((dragLabelFrom.Y + to.Y - from.Y) * 2) / 2;
                    Invalidate();
                    break;

                case Drag.WireText:
                    if (!dragMoved && Geo.Dist(raw, dragStart) * zoom < 4) break;
                    dragMoved = true;
                    TextEntity at = WireText.Number(dragWire);
                    at.X = dragLabelFrom.X + raw.X - dragStart.X;
                    at.Y = dragLabelFrom.Y + raw.Y - dragStart.Y;
                    at.Text = "";
                    dragWire.LabelAt = at;
                    Invalidate();
                    break;

                case Drag.Link:
                    break;

                default:
                    HoverLink(raw);
                    if (Tool == CadTool.Trim) UpdateTrimPreview(raw);
                    else if (cursorChanged && (Tool != CadTool.Select)) Invalidate();
                    break;
            }
            if (cursorChanged && CursorMoved != null) CursorMoved(this, EventArgs.Empty);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Drag ended = drag;
            drag = Drag.None;
            if (page == null || spotOn) return;

            switch (ended)
            {
                case Drag.Link:
                    LabelText link = hotLink;
                    SymbolLabel from, owner = hotLabel;
                    if (link == null || owner == null || LinkAt(ToPage(e.Location), out from) != link && (from != owner)) break;
                    hotLink = null;
                    if (link.More) { if (ShowAllLinks != null) ShowAllLinks(owner, PointToScreen(e.Location)); }
                    else if (link.Link != null && FollowLink != null) FollowLink(link.Link);
                    break;

                case Drag.Own:
                case Drag.Label:
                    if (dragMoved) CommitChange();
                    break;

                case Drag.WireText:
                    if (!dragMoved) break;
                    TextEntity put = WireText.Number(dragWire);
                    put.Text = "";
                    dragWire.LabelAt = put;
                    CommitChange();
                    break;

                case Drag.Pan:
                    if (!panMoved && e.Button == MouseButtons.Right)
                    {
                        // Right click: finish the current wire/line, go back to the Select tool, or open the menu.
                        if (draft.Count >= 2 && (Tool == CadTool.Wire || Tool == CadTool.Line)) FinishDraft();
                        else if (draft.Count > 0) { draft.Clear(); Invalidate(); }
                        else if (Tool != CadTool.Select) SetTool(CadTool.Select);
                        else if (ContextMenuRequested != null)
                        {
                            Entity hit = Editable ? HitTest(ToPage(e.Location)) : null;
                            if (hit != null && !selection.Contains(hit))
                            {
                                selection.Clear();
                                selection.Add(hit);
                                OnSelectionChanged();
                                Invalidate();
                            }
                            ContextMenuRequested(PointToScreen(e.Location), hit);
                        }
                    }
                    break;

                case Drag.Move:
                case Drag.Grip:
                case Drag.Segment:
                    if (dragMoved)
                    {
                        if (copying) Retagger.Apply(project, selection.ToList());
                        bool wasCopied = copying;
                        copying = false;
                        if (ended == Drag.Move) DropCard(wasCopied);
                        if (ended == Drag.Move) AfterSplits(BreakUnder(selection.OfType<SymbolEntity>()));    // dropped on a wire
                        TidyWires(selection.OfType<WireEntity>().Concat(rubber.Select(r => r.Wire)));
                        OnSelectionChanged();
                        CommitChange();
                    }
                    rubber.Clear();
                    holds.Clear();
                    break;

                case Drag.Box:
                    RectangleF box = RectangleF.FromLTRB(Math.Min(boxStart.X, boxEnd.X), Math.Min(boxStart.Y, boxEnd.Y),
                        Math.Max(boxStart.X, boxEnd.X), Math.Max(boxStart.Y, boxEnd.Y));
                    if (box.Width > Tolerance || box.Height > Tolerance)
                    {
                        bool crossing = boxEnd.X < boxStart.X;      // right-to-left: touching is enough
                        foreach (Entity ent in page.Entities)
                        {
                            if (ent is RawEntity || !Shown(ent) || selection.Contains(ent)) continue;
                            RectangleF b = ent.Bounds();
                            if (b.Width == 0) b.Inflate(0.01f, 0);
                            if (b.Height == 0) b.Inflate(0, 0.01f);
                            if (crossing ? box.IntersectsWith(b) : box.Contains(b)) selection.Add(ent);
                        }
                        OnSelectionChanged();
                    }
                    Invalidate();
                    break;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Form form = FindForm();
            if (form == null || Form.ActiveForm != form || Focused) return;
            // Take the focus so the mouse wheel zooms without a click - but never while the user is typing in a text field.
            if (Control.FromHandle(GetFocus()) is TextBoxBase) return;
            Focus();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (Tool != CadTool.Select || !Editable || e.Button != MouseButtons.Left) return;
            // a text first: a frame or a wire that runs past it is not what was meant
            PointF at = ToPage(e.Location);
            Entity hit = page.Entities.OfType<TextEntity>().LastOrDefault(x => Pickable(x) && x.Hit(at, 0)) ?? HitTest(at);
            if (hit == null) { SymbolLabel tag = TagAt(ToPage(e.Location)); if (tag != null) hit = tag.Symbol; }
            SymbolEntity component = hit as SymbolEntity;
            if (component != null && EditFields != null) { drag = Drag.None; EditFields(component); return; }
            ParamTableEntity table = hit as ParamTableEntity;
            if (table != null && EditTable != null) { drag = Drag.None; EditTable(table); return; }
            WireEntity wire = hit as WireEntity;
            if (wire != null && EditWire != null) { drag = Drag.None; EditWire(wire); return; }
            TextEntity t = hit as TextEntity;
            if (t != null && EditText != null) { drag = Drag.None; EditText(t); return; }
            if (hit != null) { if (EditOther != null) { drag = Drag.None; EditOther(hit); } return; }
            PointF p = ToPage(e.Location);
            RectangleF inside = Renderer.DrawingArea(project);
            if (EditSheet != null && p.Y > inside.Bottom && p.Y < project.SheetHeight - Renderer.Margin && p.X > Renderer.Margin && p.X < project.SheetWidth - Renderer.Margin) { drag = Drag.None; EditSheet(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (project == null) return;
            autoFit = false;
            float step = -Math.Sign(e.Delta) * 0.12f;
            if ((ModifierKeys & Keys.Shift) != 0)          // Shift + wheel: scroll left / right
                origin = new PointF(origin.X + step * ViewW / zoom, origin.Y);
            else if (((ModifierKeys & Keys.Control) != 0) != WheelScrolls)   // Ctrl + wheel (or the wheel alone, View menu): scroll up / down
                origin = new PointF(origin.X, origin.Y + step * ViewH / zoom);
            else                                           // wheel: zoom at the mouse position
            {
                autoWidth = false;
                PointF before = ToPage(e.Location);
                float factor = e.Delta > 0 ? 1.2f : 1 / 1.2f;
                zoom = Math.Max(0.2f, Math.Min(80f, zoom * factor));
                origin = new PointF(before.X - e.X / zoom, before.Y - e.Y / zoom);
            }
            ViewChanged();
        }

        // ---------------------------------------------------------------- keyboard
        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Enter: case Keys.Escape: case Keys.Delete: case Keys.Back: case Keys.Space:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Alt && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) && Travel != null) { Travel(e.KeyCode == Keys.Left ? -1 : 1); e.Handled = true; return; }
            if (page == null) return;
            if (ReadOnly && (e.Control ? e.KeyCode != Keys.C && e.KeyCode != Keys.A : !new[] { Keys.Escape, Keys.F, Keys.W, Keys.Z, Keys.Oemplus, Keys.OemMinus, Keys.Add, Keys.Subtract }.Contains(e.KeyCode))) { e.Handled = true; return; }
            e.Handled = true;
            if (e.Control)
            {
                switch (e.KeyCode)
                {
                    case Keys.Z: if (e.Shift) Redo(); else Undo(); return;
                    case Keys.Y: Redo(); return;
                    case Keys.C: CopySelection(); return;
                    case Keys.X: CutSelection(); return;
                    case Keys.V: if (PasteOther == null || !PasteOther()) Paste(); return;
                    case Keys.A: SelectAll(); return;
                    // the fine step, beside the grid
                    case Keys.Left: Nudge(-0.5f, 0); return;
                    case Keys.Right: Nudge(0.5f, 0); return;
                    case Keys.Up: Nudge(0, -0.5f); return;
                    case Keys.Down: Nudge(0, 0.5f); return;
                    case Keys.Oemplus: case Keys.Add: ZoomBy(1.2f); return;
                    case Keys.OemMinus: case Keys.Subtract: ZoomBy(1 / 1.2f); return;
                    case Keys.D0: case Keys.NumPad0: ZoomFit(); return;
                }
                e.Handled = false;
                return;
            }
            float step = (SnapEnabled && SnapStep > 0 ? SnapStep : 1f) * (e.Shift ? 4 : 1);
            switch (e.KeyCode)
            {
                case Keys.Escape:
                    if (CancelDrag()) break;
                    if (draft.Count > 0) { draft.Clear(); Invalidate(); }
                    else if (Tool != CadTool.Select) SetTool(CadTool.Select);
                    else ClearSelection();
                    break;
                case Keys.Enter:
                    if (!EditSelected()) FinishDraft();
                    break;
                case Keys.F2: EditSelected(); break;
                case Keys.Back:
                    // the last point of the line that is drawn is taken back
                    if (draft.Count > 0) { draft.RemoveAt(draft.Count - 1); Invalidate(); }
                    break;
                case Keys.Space: Repeat(); break;
                case Keys.Oemplus: case Keys.Add: ZoomBy(1.2f); break;
                case Keys.OemMinus: case Keys.Subtract: ZoomBy(1 / 1.2f); break;
                case Keys.Delete: DeleteSelection(); break;
                case Keys.R: RotateSelection(!e.Shift); break;                 // R clockwise, Shift+R counter-clockwise
                case Keys.M: if (e.Shift) FlipSelection(); else MirrorSelection(); break;
                case Keys.F: ZoomFit(); break;
                case Keys.W: ZoomWidth(); break;
                case Keys.Z: ToggleZoom(); break;
                case Keys.T: SetTool(CadTool.Trim); break;
                case Keys.G: if (FollowWire != null) FollowWire(); break;
                case Keys.Left: Nudge(-step, 0); break;
                case Keys.Right: Nudge(step, 0); break;
                case Keys.Up: Nudge(0, -step); break;
                case Keys.Down: Nudge(0, step); break;
                default: e.Handled = false; break;
            }
        }

        private void Nudge(float dx, float dy)
        {
            if (!Editable || selection.Count == 0) return;
            List<WireStretch.Attachment> attached = AttachedWires();
            List<WireHold> held = HoldsOf(selection.OfType<WireEntity>()).Where(h => h.Start || h.End).ToList();
            texts = new WireText.Keeper(page);
            foreach (Entity ent in Along(attached)) ent.Move(dx, dy);
            foreach (Entity ent in selection)
            {
                WireHold h = held.FirstOrDefault(x => x.Wire == ent);
                if (h == null) { ent.Move(dx, dy); continue; }
                List<PointF> pts = WireEdit.MoveAnchored(h.Orig, dx, dy, h.Start, h.End);
                h.Wire.Points.Clear();
                h.Wire.Points.AddRange(pts);
            }
            ApplyRubber(attached, q => held.Any(h => (h.Start && Geo.Dist(q, h.Orig[0]) < 0.05f) || (h.End && Geo.Dist(q, h.Orig[h.Orig.Count - 1]) < 0.05f))
                                       ? q : new PointF(q.X + dx, q.Y + dy));
            TidyWires(selection.OfType<WireEntity>().Concat(attached.Select(r => r.Wire)));
            OnSelectionChanged();
            CommitChange();
        }

        // ---------------------------------------------------------------- paint
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.AroundSheet);
            if (project == null || page == null)
            {
                using (Font f = new Font("Segoe UI", 11f))
                    TextRenderer.DrawText(g, L.T("Open or create a project (File menu)."), f, new Point(20, 20), Theme.SubText);
                Theme.PaintCardCorners(this, g);
                return;
            }

            if (spotOn) PaintSpot(g);
            else
            {
                DrawAll(g);
                DrawBanner(g);
                DrawRing(g);
                DrawPinTip(g);
                DrawBack(g);
            }
            DrawToast(g);
            using (SolidBrush corner = new SolidBrush(Theme.AroundSheet))
                g.FillRectangle(corner, ViewW, ViewH, SlimScrollBar.BarSize, SlimScrollBar.BarSize);
            Theme.PaintCardCorners(this, g);
        }

        /// <summary>The sheet with what is on it, as it is shown now.</summary>
        private void DrawAll(Graphics g)
        {
            Project active = App.Project;
            if (ReadOnly) App.Project = project;                 // its own texts and options
            // the sheet: centred with a soft shadow; in the dark theme it is dark paper (screen only, never printed)
            DrawSheetShadow(g);
            Renderer.DarkScreen = Theme.IsDark;
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.ScaleTransform(zoom, zoom);
                g.TranslateTransform(-origin.X, -origin.Y);

                if (Bare) using (SolidBrush paper = new SolidBrush(Renderer.DarkScreen ? Theme.Surface : Color.White)) g.FillRectangle(paper, 0, 0, project.SheetWidth, project.SheetHeight);
                else Renderer.DrawSheet(g, project, page);
                if (ShowGrid) DrawGrid(g);
                DrawContent(g);
                DrawOverlay(g);
            }
            finally { Renderer.DarkScreen = false; App.Project = active; }
            g.ResetTransform();
        }

        /// <summary>A soft shadow under the sheet (a few faint layers, in screen pixels).</summary>
        private void DrawSheetShadow(Graphics g)
        {
            RectangleF sheet = new RectangleF((0 - origin.X) * zoom, (0 - origin.Y) * zoom, project.SheetWidth * zoom, project.SheetHeight * zoom);
            int[] alpha = Theme.IsDark ? new[] { 70, 45, 25, 12 } : new[] { 18, 12, 7, 4 };
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < alpha.Length; i++)
            {
                float grow = 1 + i * 1.5f;
                RectangleF r = new RectangleF(sheet.X - grow + 1, sheet.Y - grow + 2.5f, sheet.Width + 2 * grow - 2, sheet.Height + 2 * grow - 2);
                // only the edge that is seen: four whole sheets of shade under the paper took longer than the drawing on it
                RectangleF under = RectangleF.Inflate(RectangleF.Intersect(r, sheet), -1, -1);
                using (GraphicsPath p = Theme.RoundRect(r, 2 + i * 1.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha[i], 0, 0, 0)))
                {
                    if (under.Width > 0 && under.Height > 0) p.AddRectangle(under);
                    g.FillPath(b, p);
                }
            }
            g.SmoothingMode = old;
        }

        /// <summary>Coloured bar at the top while an option is edited, or when the page is not part of the shown combination.</summary>
        private void DrawBanner(Graphics g)
        {
            string text = null;
            Color color = Color.FromArgb(120, 120, 128);
            if (HighlightOption != "")
            {
                OptionDef o = project.FindOption(HighlightOption);
                color = o != null ? Renderer.ParseColor(o.Color, Color.FromArgb(10, 132, 255)) : color;
                text = string.Format(L.T("Option {0}: coloured = added by the option, red dashed = removed by the option. Click the highlight button again to end."), HighlightOption);
            }
            else if (EditMode)
            {
                OptionDef o = project.FindOption(project.EditOption);
                color = o != null ? Renderer.ParseColor(o.Color, Color.FromArgb(10, 132, 255)) : color;
                text = string.Format(L.T("Editing option {0}: everything you draw belongs to it. Delete switches a common part off for this option."), project.EditOption);
            }
            else if (!project.PageActive(page))
                text = string.Format(L.T("This page belongs to option {0}, which is not active now. It is not printed."), page.Opt);
            if (text == null) return;
            using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, color)))
            {
                g.FillRectangle(b, 0, 0, ViewW, 26);
                g.DrawString(text, f, Brushes.White, 10, 5);
            }
            if (EditMode)
                using (Pen p = new Pen(color, 3f)) g.DrawRectangle(p, 1, 1, ViewW - 3, ViewH - 3);
        }

        private void DrawContent(Graphics g)
        {
            if (page.LoadError != null)
            {
                Renderer.DrawText(g, L.T("This page file could not be read:") + "\n" + page.LoadError, 20, 30, 5,
                    HAlign.Left, VAlign.Top, 0, false, Color.Red);
                return;
            }
            if (HighlightOption != "")
            {
                DrawHighlight(g);
                return;
            }
            Renderer.DrawEntities(g, project, page, selection, EditMode);
            labels = Renderer.DrawnLabels;
            wireLinks = Renderer.WireLinks.ToList();
            Renderer.DrawOptionFrames(g, project, page);
            LabelText l = hotLink;
            if (l == null) return;
            // the reference under the mouse: underlined, as a link
            RectangleF b = l.Box;
            g.DrawLine(Renderer.GetPen(Renderer.XrefColor, 0.25f, LineStyle.Solid), b.Left, b.Bottom, b.Right, b.Bottom);
        }

        // ---------------------------------------------------------------- the labels: references are links, tags can be moved
        private Dictionary<SymbolEntity, SymbolLabel> labels = new Dictionary<SymbolEntity, SymbolLabel>();
        private LabelText hotLink;
        private SymbolLabel hotLabel, dragLabel;
        private PointF dragLabelFrom;

        /// <summary>A reference was clicked: show that place.</summary>
        public Action<Xref.Place> FollowLink;
        /// <summary>"+3" was clicked: show all places of the label (a menu at the screen point).</summary>
        public Action<SymbolLabel, Point> ShowAllLinks;
        /// <summary>The mouse's back (-1) and forward (1) buttons, and Alt+Left / Alt+Right.</summary>
        public Action<int> Travel;

        private List<LabelText> wireLinks = new List<LabelText>();
        private static readonly SymbolLabel ofWires = new SymbolLabel();

        private LabelText LinkAt(PointF p, out SymbolLabel owner)
        {
            owner = null;
            if (HighlightOption != "") return null;
            foreach (SymbolLabel l in labels.Values)
                foreach (LabelText t in l.References)
                    if (RectangleF.Inflate(t.Box, 0.5f, 0.1f).Contains(p)) { owner = l; return t; }
            foreach (LabelText t in wireLinks)
                if (RectangleF.Inflate(t.Box, 0.5f, 0.1f).Contains(p)) { owner = ofWires; return t; }
            return null;
        }

        private SymbolLabel TagAt(PointF p)
        {
            if (HighlightOption != "") return null;
            return labels.Values.FirstOrDefault(l => l.Texts.Count > 0 && page.Entities.Contains(l.Symbol) && l.Texts.Any(t => t.Box.Contains(p)));
        }

        private void HoverLink(PointF p)
        {
            LabelText now = Tool == CadTool.Select ? LinkAt(p, out hotLabel) : null;
            HoverPin(now == null && Tool == CadTool.Select && ShowPins ? p : (PointF?)null);
            if (now == hotLink) return;
            hotLink = now;
            if (Tool == CadTool.Select) Cursor = now != null ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        /// <summary>What is shown: the zoom and the place (to come back to it).</summary>
        public float[] View
        {
            get { return new[] { zoom, origin.X, origin.Y, autoFit ? 1 : autoWidth ? 2 : 0 }; }
            set
            {
                if (value[3] == 1) { ZoomFit(); return; }
                autoWidth = value[3] == 2;
                zoom = value[0];
                origin = new PointF(value[1], value[2]);
                autoFit = false;
                ViewChanged();
            }
        }

        /// <summary>The way back after following a link, as a button on the drawing. Empty: none.</summary>
        public string BackText { get { return backText; } set { if (backText != value) { backText = value; Invalidate(); } } }
        private string backText = "";
        private Rectangle backBox;

        // a ring around the part that was just gone to, for two seconds
        private RectangleF ring;
        private Timer ringTimer;

        private void Point(RectangleF b)
        {
            ring = RectangleF.Inflate(b, 4, 4);
            if (ringTimer == null)
            {
                ringTimer = new Timer { Interval = 2000 };
                ringTimer.Tick += delegate { ringTimer.Stop(); ring = RectangleF.Empty; Invalidate(); };
            }
            ringTimer.Stop();
            ringTimer.Start();
            Invalidate();
        }

        private void DrawRing(Graphics g)
        {
            if (ring.IsEmpty) return;
            RectangleF r = new RectangleF((ring.X - origin.X) * zoom, (ring.Y - origin.Y) * zoom, ring.Width * zoom, ring.Height * zoom);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float d = Math.Min(24, Math.Min(r.Width, r.Height));
            using (GraphicsPath path = new GraphicsPath())
            using (Pen soft = new Pen(Color.FromArgb(70, Theme.Accent), 9))
            using (Pen line = new Pen(Theme.Accent, 3))
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.DrawPath(soft, path);
                g.DrawPath(line, path);
            }
        }

        private void DrawBack(Graphics g)
        {
            backBox = Rectangle.Empty;
            if (backText == "") return;
            using (Font f = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            {
                Size size = TextRenderer.MeasureText(g, backText, f, new Size(ViewW, 0), TextFormatFlags.NoPrefix);
                backBox = new Rectangle(14, ViewH - size.Height - 28, size.Width + 24, size.Height + 14);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Theme.FillRound(g, Theme.Accent, backBox, 9);
                TextRenderer.DrawText(g, backText, f, backBox, Color.White, TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        // a table waiting for its place
        private ParamTableEntity placeTable;

        public void StartPlace(ParamTableEntity table)
        {
            SetTool(CadTool.Table);
            placeTable = table;
            Focus();
            Invalidate();
        }


        /// <summary>Parts of one option in its colour, parts it switches off in red (dashed), everything else pale.</summary>
        private void DrawHighlight(Graphics g)
        {
            OptionDef o = project.FindOption(HighlightOption);
            Color own = o != null ? Renderer.ParseColor(o.Color, Color.FromArgb(10, 132, 255)) : Color.FromArgb(10, 132, 255);
            Color off = Color.FromArgb(215, 40, 40), pale = Color.FromArgb(200, 200, 208);
            foreach (Entity ent in page.Entities)
            {
                int m = Usage.Mentions(ent.Opt, HighlightOption);
                if (m == 0 && !Shown(ent)) continue;
                Entity x = ent.Clone();
                Color c = m > 0 ? own : m < 0 ? off : pale;
                x.Color = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                if (m < 0 && x is StrokeEntity) ((StrokeEntity)x).Style = LineStyle.Dashed;
                float w = ent is WireEntity ? Renderer.WireWidth : Renderer.LineWidth;
                Renderer.DrawEntity(g, x, selection.Contains(ent), m != 0 ? w * 1.6f : w, c);
            }
        }

        // the grid's dots as a picture of the view, made again only when the sheet lies otherwise under it
        private Bitmap gridPicture;
        private int[] gridDots;
        private string gridOf = "";

        /// <summary>
        /// The grid. Its dots - up to sixteen thousand - are put into a picture and drawn at once: drawn one by one, each a call into
        /// Windows' drawing, they took longer than everything else on the page together, at every move of the mouse with a part in the hand.
        /// </summary>
        private void DrawGrid(Graphics g)
        {
            int w = ViewW, h = ViewH;
            if (GridStep * zoom < 7 || w < 1 || h < 1) return;
            RectangleF area = Renderer.DrawingArea(project);
            string of = string.Join("|", zoom, origin.X, origin.Y, w, h, area.X, area.Y, area.Right, area.Bottom, GridStep);
            if (of != gridOf || gridPicture == null)
            {
                gridOf = of;
                if (gridPicture == null || gridPicture.Width != w || gridPicture.Height != h)
                {
                    if (gridPicture != null) gridPicture.Dispose();
                    gridPicture = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    gridDots = new int[w * h];
                }
                else Array.Clear(gridDots, 0, gridDots.Length);
                float x1 = Math.Max(area.Left, origin.X), y1 = Math.Max(area.Top, origin.Y);
                float x2 = Math.Min(area.Right, origin.X + w / zoom), y2 = Math.Min(area.Bottom, origin.Y + h / zoom);
                int dot = unchecked((int)0xFF9CA3B2);
                for (int j = (int)Math.Ceiling(y1 / GridStep); j * GridStep <= y2; j++)
                {
                    int y = (int)((j * GridStep - origin.Y) * zoom);
                    if (y < 0 || y >= h) continue;
                    for (int i = (int)Math.Ceiling(x1 / GridStep); i * GridStep <= x2; i++)
                    {
                        int x = (int)((i * GridStep - origin.X) * zoom);
                        if (x >= 0 && x < w) gridDots[y * w + x] = dot;
                    }
                }
                System.Drawing.Imaging.BitmapData d = gridPicture.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                for (int y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(gridDots, y * w, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), w);
                gridPicture.UnlockBits(d);
            }
            GraphicsState before = g.Save();
            g.ResetTransform();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(gridPicture, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
            g.Restore(before);
        }

        // the connection points of the page as they were painted last; the one under the mouse says what it is connected to
        private List<PinPoint> pinPoints = new List<PinPoint>();
        private PinPoint hotPin;
        private string hotPinText = "";

        private static readonly Color PinBlue = Color.FromArgb(26, 115, 232), LooseRed = Color.FromArgb(225, 50, 50);

        /// <summary>
        /// The connection points of the components: a ring where nothing is connected, a dot where a wire holds (larger rings while
        /// wiring, so it is seen where a wire can go). Loose wire ends have a red ring; one that stops just beside a connection point
        /// or a wire is marked with an orange circle round the gap. On the screen only: paper has its own small marks.
        /// </summary>
        private void DrawConnections(Graphics g, float px)
        {
            Brush paper = Renderer.GetBrush(Color.White);
            RectangleF seen = RectangleF.Inflate(new RectangleF(origin.X, origin.Y, ViewW / zoom, ViewH / zoom), 2, 2);
            bool wiring = Tool == CadTool.Wire;
            float dot = Math.Max((wiring ? 2.3f : 1.7f) * px, Math.Min(0.75f, 4f * px)), ring = wiring ? 4.5f * px : Math.Max(2.8f * px, Math.Min(0.95f, 5f * px));
            Brush fill = Renderer.GetBrush(PinBlue);
            using (Pen edge = new Pen(PinBlue, (wiring ? 1.6f : 1.2f) * px))
                if (ShowPins || wiring) foreach (PinPoint p in pinPoints)
                {
                    if (!seen.Contains(p.At) || p.Twin && !p.Held && !wiring) continue;
                    if (!p.Held) g.FillEllipse(paper, p.At.X - ring, p.At.Y - ring, 2 * ring, 2 * ring);
                    if (!p.Held || wiring) g.DrawEllipse(edge, p.At.X - ring, p.At.Y - ring, 2 * ring, 2 * ring);
                    if (p.Held) g.FillEllipse(fill, p.At.X - dot, p.At.Y - dot, 2 * dot, 2 * dot);
                }
            // a terminal that should have a wire and has none: its own circle filled red, on a component without circles a red dot
            if (ShowOpenEnds && drag != Drag.Move)
                using (Pen round = new Pen(LooseRed, Math.Max(0.3f, 1.6f * px)))
                    foreach (PinPoint p in Connections.Missing(pinPoints))
                    {
                        CircleEntity own = p.Symbol.Def.OwnCircle(p.Index);
                        PointF at = own == null ? p.At : p.Symbol.ToPage(own.X, own.Y);
                        if (!seen.Contains(at)) continue;
                        float size = own == null ? Math.Max(2.6f * px, Math.Min(0.8f, 4.5f * px)) : Math.Max(2.6f * px, own.R);
                        g.FillEllipse(Renderer.GetBrush(LooseRed), at.X - size, at.Y - size, 2 * size, 2 * size);
                        g.DrawEllipse(round, at.X - size, at.Y - size, 2 * size, 2 * size);
                    }
            // two wires that came to lie on each other: both red, also while something is moved, until they are led apart
            if (Editable && page.Generated == "")
            {
                if (together == null && project != null) together = project.Together();
                List<WireClash> clashes = Connections.Clashes(page, Shown, together ?? ((a, b) => true));
                using (Pen line = new Pen(LooseRed, Math.Max(0.5f, 1.8f * px)) { LineJoin = LineJoin.Round })
                using (Pen glow = new Pen(Color.FromArgb(90, LooseRed), Math.Max(1.6f, 9 * px)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    foreach (WireClash c in clashes)
                    {
                        g.DrawLines(line, c.A.Points.ToArray());
                        if (c.B != null) g.DrawLines(line, c.B.Points.ToArray());
                        g.DrawLine(glow, c.From, c.From == c.To ? new PointF(c.To.X + 0.01f, c.To.Y) : c.To);
                    }
            }
            if (!ShowOpenEnds || drag == Drag.Move) return;
            List<PointF> open = Renderer.OpenEnds(page, Shown);
            if (open.Count == 0) return;
            float r = 3.2f * px;
            using (Pen loose = new Pen(LooseRed, 1.6f * px))
                foreach (PointF end in open)
                {
                    g.FillEllipse(paper, end.X - r, end.Y - r, 2 * r, 2 * r);
                    g.DrawEllipse(loose, end.X - r, end.Y - r, 2 * r, 2 * r);
                }
            if (page.Generated == "" && drag == Drag.None)
                using (Pen miss = new Pen(Color.FromArgb(240, 130, 20), 2.2f * px))
                    foreach (WireGap gap in Connections.Gaps(page, project.Together(), open))
                    {
                        float o = Math.Max(9 * px, gap.Size / 2 + 6 * px), x = (gap.From.X + gap.To.X) / 2, y = (gap.From.Y + gap.To.Y) / 2;
                        g.DrawEllipse(miss, x - o, y - o, 2 * o, 2 * o);
                    }
        }

        /// <summary>The connection point under the mouse (null: the mouse is elsewhere).</summary>
        private void HoverPin(PointF? p)
        {
            float reach = Math.Max(0.9f, 7f / zoom);
            PinPoint now = p == null ? null : pinPoints.Where(q => Math.Abs(q.At.X - p.Value.X) < reach && Math.Abs(q.At.Y - p.Value.Y) < reach).OrderBy(q => Geo.Dist(q.At, p.Value)).FirstOrDefault();
            if (now != null && now.Twin && !now.Held) now = pinPoints.First(q => q.Symbol == now.Symbol && q.Held && q.Symbol.Def.SameTerminal(q.Index, now.Index));
            if (now == null ? hotPin == null : hotPin != null && now.Symbol == hotPin.Symbol && now.Index == hotPin.Index && now.Held == hotPin.Held) return;
            hotPin = now;
            if (now != null)
            {
                string to = Connections.Leads(pinPoints, Connections.Nets(page, Shown), now);
                WireGap gap = now.Held ? null : Connections.Gaps(page, project.Together()).FirstOrDefault(x => x.Pin != null && x.Pin.Symbol == now.Symbol && x.Pin.Index == now.Index);
                hotPinText = to != "" ? to : now.Held ? L.T("A wire holds here; it has no number and leads to nothing else.")
                    : gap != null ? string.Format(L.T("Not connected: a wire stops {0} mm beside it."), Json.Num(Math.Round(gap.Size, 1))) : L.T("Not connected");
            }
            Invalidate();
        }

        /// <summary>What the connection point under the mouse is and where its wire leads, beside it.</summary>
        private void DrawPinTip(Graphics g)
        {
            if (hotPin == null || drag != Drag.None || Tool != CadTool.Select) return;
            string name = hotPin.Name;
            Size a = TextRenderer.MeasureText(g, name, Theme.FontBold, Size.Empty, TextFormatFlags.NoPrefix), b = TextRenderer.MeasureText(g, hotPinText, Theme.Font, Size.Empty, TextFormatFlags.NoPrefix);
            int w = Math.Max(a.Width, b.Width) + 20, h = a.Height + b.Height + 14, x = (int)((hotPin.At.X - origin.X) * zoom) + 14, y = (int)((hotPin.At.Y - origin.Y) * zoom) + 14;
            if (x + w > ViewW - 6) x = Math.Max(6, x - w - 28);
            if (y + h > ViewH - 6) y = Math.Max(6, y - h - 28);
            Rectangle r = new Rectangle(x, y, w, h);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.FillRound(g, Theme.Border, Rectangle.Inflate(r, 1, 1), 8);
            Theme.FillRound(g, Theme.Surface, r, 7);
            TextRenderer.DrawText(g, name, Theme.FontBold, new Point(x + 10, y + 6), Theme.Text, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, hotPinText, Theme.Font, new Point(x + 10, y + 7 + a.Height), hotPin.Held ? Theme.SubText : Theme.WarningText, TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hotPin == null) return;
            hotPin = null;
            Invalidate();
        }

        private void DrawOverlay(Graphics g)
        {
            float px = 1f / zoom;
            Pen draftPen = Renderer.GetPen(Renderer.SelectColor, 0.35f, LineStyle.Solid);

            // Grips of the selected wire/line.
            if (selection.Count == 1 && selection[0] is PolyEntity)
            {
                Brush gb = Renderer.GetBrush(Renderer.SelectColor);
                float s = 3.5f * px;
                foreach (PointF p in ((PolyEntity)selection[0]).Points) g.FillRectangle(gb, p.X - s, p.Y - s, 2 * s, 2 * s);
            }

            // Selection frame around symbols and texts.
            using (Pen framePen = new Pen(Color.FromArgb(150, Renderer.SelectColor), px) { DashPattern = new[] { 4f, 3f } })
            {
                foreach (Entity ent in selection)
                {
                    if (!(ent is SymbolEntity) && !(ent is TextEntity) && !(ent is ParamTableEntity)) continue;
                    RectangleF b = RectangleF.Inflate(ent.Bounds(), 1, 1);
                    g.DrawRectangle(framePen, b.X, b.Y, b.Width, b.Height);
                }
                if (drag == Drag.Box)
                {
                    RectangleF box = RectangleF.FromLTRB(Math.Min(boxStart.X, boxEnd.X), Math.Min(boxStart.Y, boxEnd.Y),
                        Math.Max(boxStart.X, boxEnd.X), Math.Max(boxStart.Y, boxEnd.Y));
                    g.DrawRectangle(framePen, box.X, box.Y, box.Width, box.Height);
                }
            }

            pinPoints = Editable && page.Generated == "" && (ShowPins || ShowOpenEnds || Tool == CadTool.Wire) ? Connections.Of(page, Shown) : new List<PinPoint>();
            if (!Editable) return;
            DrawConnections(g, px);

            if (Tool == CadTool.Trim && trimPreview != null)
                using (Pen cut = new Pen(Color.FromArgb(225, 40, 40), Math.Max(0.6f, 3f * px)) { DashPattern = new[] { 2f, 1.2f } })
                    g.DrawLines(cut, trimPreview.ToArray());

            switch (Tool)
            {
                case CadTool.Wire:
                case CadTool.Line:
                    if (draft.Count > 0)
                    {
                        List<PointF> pts = new List<PointF>(draft);
                        pts.AddRange(NextPoints(cursor));
                        if (pts.Count >= 2) g.DrawLines(draftPen, pts.ToArray());
                    }
                    break;
                case CadTool.Rect:
                    if (draft.Count == 1)
                        g.DrawRectangle(draftPen, Math.Min(draft[0].X, cursor.X), Math.Min(draft[0].Y, cursor.Y),
                            Math.Abs(cursor.X - draft[0].X), Math.Abs(cursor.Y - draft[0].Y));
                    break;
                case CadTool.Circle:
                    if (draft.Count == 1)
                    {
                        float r = Geo.Dist(draft[0], cursor);
                        if (r > 0) g.DrawEllipse(draftPen, draft[0].X - r, draft[0].Y - r, 2 * r, 2 * r);
                    }
                    break;
                case CadTool.Symbol:
                    if (placeSymbol == Rails.SymbolId) GhostRail(g, cursor.Y);
                    else if (App.Lib.FindSymbol(placeSymbol) != null)
                    {
                        SymbolEntity ghost = new SymbolEntity { Symbol = placeSymbol, X = cursor.X, Y = cursor.Y, Rot = placeRot, Mirror = placeMirror };
                        Renderer.DrawSymbol(g, ghost, Renderer.SelectColor);
                        DrawSlot(g, ghost.Def, cursor, null);
                    }
                    break;
                case CadTool.Table:
                    if (placeTable != null) { placeTable.X = cursor.X; placeTable.Y = cursor.Y; Renderer.DrawEntity(g, placeTable, false, Renderer.LineWidth, Renderer.SelectColor); }
                    break;
                case CadTool.Text:
                    if (placeKey != "") DrawGhostText(g, placeKey, placeKeyText, cursor);
                    break;
            }
            if (drag == Drag.Move && dragMoved && heldCard != null) DrawSlot(g, heldCard.Def, new PointF(heldCard.X, heldCard.Y), heldCard);
            // something dragged from a side panel: show where it lands
            if (dropAt != null)
            {
                int rot;
                bool mirror;
                string id = Placing.Split(dropData, out rot, out mirror);
                if (dropKind == DragSymbol && id == Rails.SymbolId) GhostRail(g, dropAt.Value.Y);
                else if (dropKind == DragSymbol && App.Lib.FindSymbol(id) != null)
                {
                    Renderer.DrawSymbol(g, new SymbolEntity { Symbol = id, X = dropAt.Value.X, Y = dropAt.Value.Y, Rot = rot, Mirror = mirror }, Renderer.SelectColor);
                    DrawSlot(g, App.Lib.FindSymbol(id), dropAt.Value, null);
                }
                else if (dropKind == DragKey)
                {
                    string[] parts = (dropData ?? "").Split(new[] { '\n' }, 2);
                    DrawGhostText(g, parts[0], parts.Length > 1 ? parts[1] : "", dropAt.Value);
                }
            }

            if (Tool != CadTool.Select)
            {
                float c = 5f * px;
                using (Pen cross = new Pen(Color.FromArgb(220, 60, 40), px))
                {
                    g.DrawLine(cross, cursor.X - c, cursor.Y, cursor.X + c, cursor.Y);
                    g.DrawLine(cross, cursor.X, cursor.Y - c, cursor.X, cursor.Y + c);
                }
            }
        }
    }
}
