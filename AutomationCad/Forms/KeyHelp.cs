using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AutomationCad.Core;

namespace AutomationCad.Forms
{
    /// <summary>
    /// Esc closes every window that stands over the program's window. What the window itself is busy with comes first: a cell that is
    /// edited, an open list, text in a filter box, a line that is being drawn - the next Esc then closes it. (Shared by the Automation
    /// Suite and AutomationCad: change it in both.)
    /// </summary>
    public static class EscKey
    {
        /// <summary>Whether the control with the cursor has something of its own to leave first (the program says it for its own controls).</summary>
        public static Func<Control, bool> Busy;
        private static readonly object Stays = new object(), Asks = new object();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, object> marks = new System.Runtime.CompilerServices.ConditionalWeakTable<Form, object>();

        /// <summary>A window one works in for a long time (the simulator): Esc does not close it.</summary>
        public static void Stay(Form f) { marks.Remove(f); marks.Add(f, Stays); }

        /// <summary>A window with much typed text: Esc asks before it is thrown away.</summary>
        public static void Ask(Form f) { marks.Remove(f); marks.Add(f, Asks); }

        private static bool Is(Form f, object mark) { object m; return marks.TryGetValue(f, out m) && m == mark; }

        public static Control Focused(Control c)
        {
            while (true)
            {
                ContainerControl k = c as ContainerControl;
                if (k == null || k.ActiveControl == null) return c;
                c = k.ActiveControl;
            }
        }

        private static IEnumerable<Control> All(Control c) { return c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x))); }

        public static void Follow(Form f)
        {
            f.KeyPreview = true;
            f.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Escape || e.Modifiers != Keys.None || e.Handled || f.Owner == null && !f.Modal || Is(f, Stays)) return;
                Control c = Focused(f);
                ComboBox list = c as ComboBox;
                if (list != null && list.DroppedDown || Busy != null && Busy(c)) return;
                string text = c is TextBoxBase ? c.Text : null;
                if (!f.IsHandleCreated) return;
                // after the control had the key itself: a filter box that emptied itself has used it
                f.BeginInvoke((Action)delegate
                {
                    if (f.IsDisposed || !f.Visible || text != null && c.Text != text) return;
                    if (Is(f, Asks) && All(f).OfType<TextBox>().Any(t => t.Multiline && !t.ReadOnly && t.Modified && t.Text.Trim() != "") && !Ui.Confirm(f, L.T("Close without keeping the text?"))) return;
                    Form owner = f.Owner;
                    if (f.Modal) f.DialogResult = DialogResult.Cancel;
                    f.Close();
                    if (owner != null && !owner.IsDisposed) owner.Activate();
                });
            };
        }
    }

    /// <summary>A question with Yes and No. Unlike the one of Windows, Esc answers No.</summary>
    public class AskForm : Form
    {
        private AskForm(string title, string message)
        {
            Theme.Apply(this);
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            const int left = 74;
            int wide = Math.Min(560, Math.Max(260, TextRenderer.MeasureText(message, Theme.Font).Width + 10));
            int high = TextRenderer.MeasureText(message, Theme.Font, new Size(wide, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 8;
            int shown = Math.Min(high, screen.Height - 240);
            Panel body = new Panel { AutoScroll = high > shown, Bounds = new Rectangle(left, 22, wide + (high > shown ? 24 : 0), shown) };
            body.Controls.Add(new Label { Text = message, UseMnemonic = false, AutoSize = false, Bounds = new Rectangle(0, 0, wide, high) });
            Button yes = Ui.Btn(L.T("Yes"), null, 100), no = Ui.Btn(L.T("No"), null, 100);
            Theme.Style(yes, true);
            yes.DialogResult = DialogResult.Yes;
            no.DialogResult = DialogResult.No;
            int width = Math.Max(left + body.Width + 24, 380), y = 22 + Math.Max(shown, 36) + 20;
            no.Location = new Point(width - 20 - no.Width, y);
            yes.Location = new Point(no.Left - 8 - yes.Width, y);
            Controls.AddRange(new Control[] { body, yes, no });
            AcceptButton = yes;
            CancelButton = no;
            ClientSize = new Size(width, y + yes.Height + 18);
            Paint += delegate(object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, Theme.AccentSoft, new RectangleF(22, 20, 38, 38), 19);
                using (Font f = new Font("Segoe UI Semibold", 15f))
                    TextRenderer.DrawText(e.Graphics, "?", f, new Rectangle(22, 19, 38, 38), Theme.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            // Y / E and N / H, as the first letters of the buttons
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Modifiers != Keys.None) return;
                if (e.KeyCode == Keys.Y || L.Lang == "tr" && e.KeyCode == Keys.E) DialogResult = DialogResult.Yes;
                else if (e.KeyCode == Keys.N || L.Lang == "tr" && e.KeyCode == Keys.H) DialogResult = DialogResult.No;
            };
            Shown += delegate { yes.Focus(); };
        }

        public static bool Show(IWin32Window owner, string title, string message)
        {
            using (AskForm f = new AskForm(title, message))
            {
                Control c = owner as Control;
                Form over = c == null ? null : c as Form ?? c.FindForm();
                if (over == null || !over.Visible) { f.StartPosition = FormStartPosition.CenterScreen; return f.ShowDialog() == DialogResult.Yes; }
                return f.ShowDialog(over) == DialogResult.Yes;
            }
        }
    }

    /// <summary>All keys of the program as a card: groups side by side, the keys drawn as keys. Esc closes it.</summary>
    public class KeysForm : Form
    {
        private const int ColW = 412, RowH = 29, Head = 40, Gap = 14;
        private readonly string[][] groups;

        /// <summary>groups: the title first, then "Ctrl+Q|what it does"; more ways to do it are parted by " / ", words in "quotes" are no keys.</summary>
        public KeysForm(string[][] groups)
        {
            this.groups = groups;
            Theme.Apply(this);
            Text = L.T("Keyboard Shortcuts");
            BackColor = Theme.Window;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            int cols = Math.Max(1, Math.Min(3, (screen.Width - 60) / (ColW + Gap)));
            // each group goes under the shortest column
            int[] at = new int[cols];
            List<Rectangle> places = new List<Rectangle>();
            foreach (string[] g in groups)
            {
                int h = Head + (g.Length - 1) * RowH + 10, c = Array.IndexOf(at, at.Min());
                places.Add(new Rectangle(Gap + c * (ColW + Gap), Gap + at[c], ColW, h));
                at[c] += h + Gap;
            }
            Size all = new Size(Gap + cols * (ColW + Gap), Gap + at.Max());
            CardArea area = new CardArea { Size = all };
            area.Paint += delegate(object s, PaintEventArgs e) { for (int i = 0; i < groups.Length; i++) Draw(e.Graphics, groups[i], places[i]); };
            bool scroll = all.Height > screen.Height - 80;
            Panel body = new Panel { AutoScroll = scroll, BackColor = Theme.Window, Location = new Point(2, 2), Size = new Size(all.Width + (scroll ? 22 : 0), Math.Min(all.Height, screen.Height - 80)) };
            body.Controls.Add(area);
            Controls.Add(body);
            ClientSize = new Size(body.Width + 4, body.Height + 4);
        }

        private class CardArea : Control
        {
            public CardArea() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); BackColor = Theme.Window; }
        }

        private static void Draw(Graphics g, string[] group, Rectangle r)
        {
            Theme.FillRound(g, Theme.Surface, r, 12);
            TextRenderer.DrawText(g, group[0], Theme.FontBold, new Rectangle(r.X + 14, r.Y + 8, r.Width - 28, 26), Theme.AccentText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            for (int i = 1; i < group.Length; i++)
            {
                string[] kv = group[i].Split(new[] { '|' }, 2);
                int y = r.Y + Head + (i - 1) * RowH, x = r.X + 14, end = r.X + 148;
                string[] ways = kv[0].Split(new[] { " / " }, StringSplitOptions.None);
                for (int w = 0; w < ways.Length; w++)
                {
                    if (w > 0) x += 4;
                    foreach (string k in ways[w].StartsWith("\"") ? new[] { ways[w].Trim('"') } : ways[w].Split('+'))
                    {
                        string key = k == "Plus" ? "+" : k == "Minus" ? "\u2212" : k == "Left" ? "\u2190" : k == "Right" ? "\u2192" : k == "Up" ? "\u2191" : k == "Down" ? "\u2193" : k;
                        int kw = Math.Max(24, TextRenderer.MeasureText(key, Theme.FontSmall).Width + 8);
                        Theme.FillRound(g, Theme.Outline, new RectangleF(x, y + 3, kw, 23), 5);
                        Theme.FillRound(g, Theme.Surface2, new RectangleF(x + 1, y + 4, kw - 2, 19.5f), 4);
                        TextRenderer.DrawText(g, key, Theme.FontSmall, new Rectangle(x, y + 2, kw, 23), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                        x += kw + 2;
                    }
                }
                x = Math.Max(end, x + 6);
                TextRenderer.DrawText(g, kv.Length > 1 ? kv[1] : "", Theme.Font, new Rectangle(x, y, r.Right - 8 - x, RowH), Theme.SubText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
