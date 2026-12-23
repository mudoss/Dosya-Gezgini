using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    static class DragUtil
    {
        public static DragDropEffects Choose(DragEventArgs e, string[] files, string target)
        {
            bool ctrl = (e.KeyState & 8) != 0, shift = (e.KeyState & 4) != 0;
            if (ctrl && (e.AllowedEffect & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
            if (shift && (e.AllowedEffect & DragDropEffects.Move) != 0) return DragDropEffects.Move;
            bool same = files.Length > 0 && string.Equals(Path.GetPathRoot(files[0]), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase);
            if (same && (e.AllowedEffect & DragDropEffects.Move) != 0) return DragDropEffects.Move;
            if ((e.AllowedEffect & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
            return e.AllowedEffect & DragDropEffects.Move;
        }

        public static bool Invalid(string[] files, string target)
        {
            foreach (var f in files)
            {
                if (string.Equals(f.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
                if (Directory.Exists(f) && FileOps.IsSubPath(target, f)) return true;
            }
            return false;
        }
    }

    class FlatControl : Control
    {
        protected Point Mouse = new Point(-1, -1);
        protected bool Down;
        public FlatControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseMove(MouseEventArgs e) { Mouse = e.Location; Invalidate(); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Mouse = new Point(-1, -1); Down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Down = false; Invalidate(); base.OnMouseUp(e); }
        protected Color ParentBack { get { return Parent != null ? Parent.BackColor : Theme.Surface; } }
    }

    class GlyphButton : FlatControl
    {
        public string Glyph; public bool Checked; public bool Nav;
        public GlyphButton(string glyph)
        {
            Glyph = glyph; Size = new Size(Theme.S(40), Theme.S(38)); TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(ParentBack);
            var r = new Rectangle(Theme.S(2), Theme.S(1), Width - Theme.S(4), Height - Theme.S(2));
            bool hot = ClientRectangle.Contains(Mouse) && Enabled;
            if (hot || Checked)
                using (var b = new SolidBrush(Down && hot ? Theme.Press : Theme.HoverS)) Theme.FillRound(g, b, r, Theme.R);
            // Gezinti düğmesi: 16px simge, 32px düğme içinde ortalı.
            if (Nav && Icons.Has(Glyph))
                Icons.Draw(g, Glyph, Width / 2f, Height / 2f, Theme.S(16), Enabled ? Theme.Text : Theme.Disabled, Theme.Win11);
            else Theme.DrawGlyph(g, Glyph, ClientRectangle, Enabled ? Theme.Text : Theme.Disabled, Theme.GlyphMid);
        }
    }

    class PushButton : FlatControl, IButtonControl
    {
        public bool Primary;
        DialogResult dr = DialogResult.None; bool isDefault;
        public DialogResult DialogResult { get { return dr; } set { dr = value; } }
        public void NotifyDefault(bool v) { isDefault = v; Invalidate(); }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }
        public PushButton() { SetStyle(ControlStyles.Selectable, true); TabStop = true; Height = Theme.S(28); }
        // Kutucuk genisligi yaziya gore: iki yandan esit bosluk, cok kisa yazilarda en az kucuk bir taban.
        // En kucuk düğme "Kaydet" düğmesi kadar olur; taban genislik ondan gelir.
        public static int WidthFor(string text)
        {
            int baseW = Theme.TextW(Theme.L("Kaydet", "Save")) + Theme.S(20);
            return Math.Max(baseW, Theme.TextW(text ?? "") + Theme.S(20));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(ParentBack);
            bool hot = ClientRectangle.Contains(Mouse) && Enabled;
            bool prim = Primary || isDefault;
            Color fill, fg;
            if (prim)
            {
                fill = Theme.Accent;
                if (hot) fill = Theme.Blend(fill, Down ? Color.Black : Color.White, Down ? 0.85 : 0.88);
                double lum = 0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B;
                fg = lum > 150 ? Color.Black : Color.White;
            }
            else { fill = hot ? (Down ? Theme.Press : Theme.Border) : Theme.HoverS; fg = Theme.Text; }
            if (!Enabled) { fill = Theme.HoverS; fg = Theme.Disabled; }
            var r = new Rectangle(0, 0, Width, Height);
            using (var b = new SolidBrush(fill)) Theme.FillRound(g, b, r, Theme.R);
            if (!prim) using (var p = new Pen(Theme.Border)) Theme.DrawRound(g, p, r, Theme.R);
            if (Focused && ShowFocusCues) using (var p = new Pen(Theme.AccentText, 2)) Theme.DrawRound(g, p, new Rectangle(1, 1, Width - 2, Height - 2), Theme.R);
            TextRenderer.DrawText(g, Text, Theme.UI, r, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter && false; }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { PerformClick(); e.Handled = true; } base.OnKeyDown(e); }
    }

    class CheckRow : FlatControl
    {
        bool chk;
        public event EventHandler CheckedChanged;
        public bool Checked { get { return chk; } set { chk = value; Invalidate(); } }
        public CheckRow() { Height = Theme.S(30); SetStyle(ControlStyles.Selectable, true); TabStop = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(ParentBack);
            int s = Theme.S(18);
            var box = new Rectangle(0, (Height - s) / 2, s, s);
            if (chk)
            {
                using (var b = new SolidBrush(Theme.Accent)) Theme.FillRound(g, b, box, Theme.Win11 ? Theme.S(4) : 0);
                // Tik: daha kalin cizgi ve buyuk isaret, koyu renkte belirgin durur.
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var p = new Pen(Color.Black, Math.Max(2f, 2.2f * Theme.Scale)))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    float bx = box.X, by = box.Y, bw = box.Width, bh = box.Height;
                    // kutunun tam ortasinda: sol alt, orta alt ve sag ust noktalari merkez cekirdege gore simetrik
                    float cx = bx + bw / 2f, cy = by + bh / 2f;
                    float dx = 0.31f * bw, dy = 0.24f * bh;
                    g.DrawLines(p, new[] { new PointF(cx - dx, cy - dy * 0.45f), new PointF(cx - dx * 0.42f, cy + dy), new PointF(cx + dx, cy - dy) });
                }
            }
            else using (var p = new Pen(Theme.Dim, 1.2f)) Theme.DrawRound(g, p, box, Theme.Win11 ? Theme.S(4) : 0);
            if (Focused && ShowFocusCues) using (var p = new Pen(Theme.AccentText)) Theme.DrawRound(g, p, new Rectangle(-2, box.Y - 2, s + 4, s + 4), Theme.R);
            TextRenderer.DrawText(g, Text, Theme.UI, new Rectangle(s + Theme.S(10), 0, Width - s - Theme.S(10), Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) Toggle();
        }
        void Toggle() { chk = !chk; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { Toggle(); e.Handled = true; } base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    class SegmentPicker : FlatControl
    {
        public string[] Options = new string[0]; int sel;
        public event EventHandler SelectedChanged;
        public int Selected { get { return sel; } set { sel = value; Invalidate(); } }
        public SegmentPicker() { Height = Theme.S(34); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(ParentBack);
            if (Options.Length == 0) return;
            int w = Width / Options.Length;
            var all = new Rectangle(0, 0, Width, Height);
            using (var b = new SolidBrush(Theme.Field)) Theme.FillRound(g, b, all, Theme.R);
            for (int i = 0; i < Options.Length; i++)
            {
                var r = new Rectangle(i * w + 2, 2, w - 4, Height - 4);
                if (i == sel) using (var b = new SolidBrush(Theme.Sel)) Theme.FillRound(g, b, r, Math.Max(0, Theme.R - 1));
                else if (r.Contains(Mouse)) using (var b = new SolidBrush(Theme.Hover)) Theme.FillRound(g, b, r, Math.Max(0, Theme.R - 1));
                TextRenderer.DrawText(g, Options[i], Theme.UI, r, i == sel ? Theme.Text : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            using (var p = new Pen(Theme.Border)) Theme.DrawRound(g, p, all, Theme.R);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (Options.Length == 0 || e.Button != MouseButtons.Left) return;
            int i = Math.Min(Options.Length - 1, e.X / Math.Max(1, Width / Options.Length));
            if (i != sel) { sel = i; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); }
        }
    }

    class TextField : Panel
    {
        public TextBox Box; public string Glyph;
        bool focused;
        public TextField(string glyph, string cue)
        {
            Glyph = glyph;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Box = new TextBox { BorderStyle = BorderStyle.None, Font = Theme.UI };
            Controls.Add(Box);
            Height = Theme.S(32);
            Box.GotFocus += (s, e) => { focused = true; Invalidate(); };
            Box.LostFocus += (s, e) => { focused = false; Invalidate(); };
            Box.HandleCreated += (s, e) => { if (!string.IsNullOrEmpty(cue)) Native.SendMessage(Box.Handle, 0x1501, (IntPtr)1, cue); };
            ApplyTheme();
        }
        public string Value { get { return Box.Text; } set { Box.Text = value; } }
        public void ApplyTheme() { Box.BackColor = Theme.Field; Box.ForeColor = Theme.Text; Invalidate(); }
        protected override void OnLayout(LayoutEventArgs e)
        {
            int gx = Glyph != null ? Theme.S(30) : Theme.S(8);
            int bh = Box.PreferredHeight;
            Box.SetBounds(gx, (Height - bh) / 2, Math.Max(10, Width - gx - Theme.S(8)), bh);
            base.OnLayout(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            var r = new Rectangle(0, 0, Width, Height);
            using (var b = new SolidBrush(Theme.Field)) Theme.FillRound(g, b, r, Theme.R);
            using (var p = new Pen(focused && !Theme.Win11 ? Theme.AccentText : Theme.Border)) Theme.DrawRound(g, p, r, Theme.R);
            if (focused && Theme.Win11)
                using (var p = new Pen(Theme.AccentText, 2)) g.DrawLine(p, Theme.R, Height - 1, Width - Theme.R, Height - 1);
            if (Glyph != null) Theme.DrawGlyph(g, Glyph, new Rectangle(Theme.S(4), 0, Theme.S(24), Height), Theme.Dim, Theme.GlyphSmall);
        }
        protected override void OnMouseDown(MouseEventArgs e) { Box.Focus(); base.OnMouseDown(e); }
    }

    // ------------------------------------------------------------------ sekmeler
    class TabStrip : FlatControl
    {
        public class Tab { public string Title, Path; public object Tag; }
        public List<Tab> Tabs = new List<Tab>();
        public int Active = -1;
        public event Action<int> Selected, CloseRequested;
        public event Action NewRequested;
        public event Action<int, int> Moved;
        public event Action<int, Point> TabRightClick;
        int dragIndex = -1;
        const TextFormatFlags TFl = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        public TabStrip() { Height = Theme.S(40); Dock = DockStyle.Top; AllowDrop = true; }

        int TabW { get { int avail = Width - Theme.S(60); int n = Math.Max(1, Tabs.Count); return Math.Max(Theme.S(80), Math.Min(Theme.S(220), avail / n)); } }
        Rectangle TabRect(int i) { int w = TabW; return new Rectangle(Theme.S(8) + i * w, Theme.S(6), w - Theme.S(2), Height - Theme.S(6)); }
        Rectangle CloseRect(int i) { var r = TabRect(i); int s = Theme.S(22); return new Rectangle(r.Right - s - Theme.S(6), r.Y + (r.Height - s) / 2, s, s); }
        Rectangle PlusRect
        {
            get
            {
                int s = Theme.S(28);
                int x = Tabs.Count > 0 ? TabRect(Tabs.Count - 1).Right + Theme.S(6) : Theme.S(8);
                return new Rectangle(x, Theme.S(6) + (Height - Theme.S(6) - s) / 2, s, s);
            }
        }
        public int HitTab(Point p) { for (int i = 0; i < Tabs.Count; i++) if (TabRect(i).Contains(p)) return i; return -1; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Chrome);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < Tabs.Count; i++)
            {
                var r = TabRect(i);
                bool act = i == Active, hot = r.Contains(Mouse);
                if (act)
                {
                    using (var b = new SolidBrush(Theme.Surface))
                    {
                        if (Theme.Win11) using (var p = Theme.TopRound(r, Theme.S(8))) g.FillPath(b, p);
                        else
                        {
                            g.FillRectangle(b, r);
                            using (var a = new SolidBrush(Theme.AccentText)) g.FillRectangle(a, r.X, r.Y, r.Width, Theme.S(2));
                        }
                    }
                }
                else if (hot)
                {
                    var hr = new Rectangle(r.X, r.Y + Theme.S(2), r.Width, r.Height - Theme.S(4));
                    using (var b = new SolidBrush(Theme.HoverC)) Theme.FillRound(g, b, hr, Theme.R);
                }
                var gr = new Rectangle(r.X + Theme.S(10), r.Y, Theme.S(18), r.Height);
                var tabIcon = new Rectangle(gr.X, r.Y + (r.Height - Theme.S(18)) / 2, Theme.S(18), Theme.S(18));
                if (!PicIcons.DrawCentered(g, PicIcons.NameForPath(Tabs[i].Path), tabIcon, Theme.Win11))
                    Theme.DrawGlyph(g, "\uE8B7", gr, act ? Theme.AccentText : Theme.Dim, Theme.GlyphSmall);
                var cr = CloseRect(i);
                var tr = new Rectangle(gr.Right + Theme.S(6), r.Y, cr.X - gr.Right - Theme.S(8), r.Height);
                TextRenderer.DrawText(g, Tabs[i].Title, Theme.UI, tr, act ? Theme.Text : Theme.Dim, TFl);
                if (act || hot)
                {
                    if (cr.Contains(Mouse)) using (var b = new SolidBrush(Theme.HoverS)) Theme.FillRound(g, b, cr, Theme.R);
                    Theme.DrawGlyph(g, "\uE711", cr, Theme.Text, Theme.GlyphSmall);
                }
            }
            var pr = PlusRect;
            if (pr.Contains(Mouse)) using (var b = new SolidBrush(Theme.HoverC)) Theme.FillRound(g, b, pr, Theme.R);
            Theme.DrawGlyph(g, "\uE710", pr, Theme.Text, Theme.GlyphSmall);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = HitTab(e.Location);
            if (e.Button == MouseButtons.Left)
            {
                if (PlusRect.Contains(e.Location)) { if (NewRequested != null) NewRequested(); return; }
                if (i >= 0 && CloseRect(i).Contains(e.Location) && (i == Active || TabRect(i).Contains(Mouse))) { if (CloseRequested != null) CloseRequested(i); return; }
                if (i >= 0) { if (Selected != null) Selected(i); dragIndex = i; }
            }
            else if (e.Button == MouseButtons.Middle && i >= 0) { if (CloseRequested != null) CloseRequested(i); }
            else if (e.Button == MouseButtons.Right && i >= 0) { if (TabRightClick != null) TabRightClick(i, e.Location); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragIndex >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                int t = HitTab(e.Location);
                if (t >= 0 && t != dragIndex) { if (Moved != null) Moved(dragIndex, t); dragIndex = t; }
            }
        }
        protected override void OnMouseUp(MouseEventArgs e) { dragIndex = -1; base.OnMouseUp(e); }
        protected override void OnDragOver(DragEventArgs e)
        {
            var p = PointToClient(new Point(e.X, e.Y));
            int i = HitTab(p);
            if (i >= 0 && i != Active && e.Data.GetDataPresent(DataFormats.FileDrop) && Selected != null) Selected(i);
            e.Effect = DragDropEffects.None;
            base.OnDragOver(e);
        }
    }

    // ------------------------------------------------------------------ adres çubuğu
    class AddressBox : FlatControl
    {
        class Seg { public string Text, Path; public Rectangle R, Chev; }
        List<Seg> segs = new List<Seg>();
        Rectangle overflow = Rectangle.Empty; int firstVisible;
        TextBox edit; bool editing, editInit;
        public string FullPath = "";
        public event Action<string> Navigate;
        public event Action EditEnded;
        public event Action<string, string[], DragDropEffects> DropOn; // yola dosya bırakıldı: hedef klasör, dosyalar, etki
        int dropHot = -1;

        // Bırakma hedefi: yoldaki klasör parçası (adı veya yanındaki ok); "Bu bilgisayar" hedef olamaz.
        int HitSeg(Point p)
        {
            if (editing) return -1;
            for (int i = firstVisible; i < segs.Count; i++)
                if (segs[i].Path.Length > 0 && (segs[i].R.Contains(p) || segs[i].Chev.Contains(p))) return i;
            return -1;
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            e.Effect = DragDropEffects.None;
            int old = dropHot; dropHot = -1;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                int i = HitSeg(PointToClient(new Point(e.X, e.Y)));
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (i >= 0 && Directory.Exists(segs[i].Path) && !DragUtil.Invalid(files, segs[i].Path))
                {
                    var eff = DragUtil.Choose(e, files, segs[i].Path);
                    // Aynı klasöre taşımak anlamsız (kopyalamak serbest)
                    bool sameParent = files.All(f => string.Equals((Path.GetDirectoryName(f.TrimEnd('\\')) ?? "").TrimEnd('\\'), segs[i].Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                    if (!(eff == DragDropEffects.Move && sameParent)) { e.Effect = eff; dropHot = i; }
                }
            }
            if (old != dropHot) Invalidate();
            base.OnDragOver(e);
        }
        protected override void OnDragLeave(EventArgs e) { if (dropHot != -1) { dropHot = -1; Invalidate(); } base.OnDragLeave(e); }
        protected override void OnDragDrop(DragEventArgs e)
        {
            int i = dropHot;
            dropHot = -1; Invalidate();
            if (i < 0 || i >= segs.Count || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (DropOn != null) DropOn(segs[i].Path, files, e.Effect);
            base.OnDragDrop(e);
        }

        public AddressBox()
        {
            AllowDrop = true;
            Height = Theme.S(32);
            edit = new TextBox { BorderStyle = BorderStyle.None, Visible = false };
            Controls.Add(edit);
            edit.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = e.SuppressKeyPress = true;
                    string t = edit.Text.Trim().Trim('"');
                    EndEdit();
                    if (Navigate != null) Navigate(Environment.ExpandEnvironmentVariables(t));
                }
                else if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; EndEdit(); }
            };
            edit.LostFocus += (s, e) => EndEdit();
        }

        public void SetSegments(List<KeyValuePair<string, string>> list, string full)
        {
            segs = list.Select(p => new Seg { Text = p.Key, Path = p.Value }).ToList();
            FullPath = full;
            Invalidate();
        }

        public void BeginEdit()
        {
            if (!editInit)
            {
                edit.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                edit.AutoCompleteSource = AutoCompleteSource.FileSystemDirectories;
                editInit = true;
            }
            editing = true;
            edit.Font = Theme.UI; edit.BackColor = Theme.Field; edit.ForeColor = Theme.Text;
            edit.Text = FullPath;
            int h = edit.PreferredHeight;
            edit.SetBounds(Theme.S(12), (Height - h) / 2, Width - Theme.S(24), h);
            edit.Visible = true; edit.Focus(); edit.SelectAll();
            Invalidate();
        }

        void EndEdit()
        {
            if (!editing) return;
            editing = false; edit.Visible = false; Invalidate();
            if (EditEnded != null) EditEnded();
        }

        void DoLayout()
        {
            int pad = Theme.S(12), chev = Theme.S(16), lead = Theme.S(32);
            var widths = segs.Select(s => Theme.TextW(s.Text) + pad).ToList();
            int avail = Width - lead - Theme.S(8);
            firstVisible = 0;
            int total = widths.Sum() + chev * segs.Count;
            while (firstVisible < segs.Count - 1 && total + (firstVisible > 0 ? Theme.S(28) : 0) > avail)
            {
                total -= widths[firstVisible] + chev; firstVisible++;
            }
            int x = lead;
            overflow = Rectangle.Empty;
            if (firstVisible > 0) { overflow = new Rectangle(x, Theme.S(3), Theme.S(26), Height - Theme.S(6)); x += Theme.S(28); }
            for (int i = 0; i < segs.Count; i++)
            {
                if (i < firstVisible) { segs[i].R = Rectangle.Empty; segs[i].Chev = Rectangle.Empty; continue; }
                segs[i].R = new Rectangle(x, Theme.S(3), widths[i], Height - Theme.S(6)); x += widths[i];
                segs[i].Chev = new Rectangle(x, Theme.S(3), chev, Height - Theme.S(6)); x += chev;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(ParentBack);
            var all = new Rectangle(0, 0, Width, Height);
            using (var b = new SolidBrush(Theme.Field)) Theme.FillRound(g, b, all, Theme.R);
            using (var p = new Pen(editing ? Theme.AccentText : Theme.Border)) Theme.DrawRound(g, p, all, Theme.R);
            if (editing) return;
            DoLayout();
            string curPath = segs.Count > 0 ? segs[segs.Count - 1].Path : "";
            var leadBox = new Rectangle(Theme.S(8), (Height - Theme.S(22)) / 2, Theme.S(22), Theme.S(22));
            if (!PicIcons.DrawCentered(g, PicIcons.NameForPath(curPath), leadBox, Theme.Win11))
            {
                string lead = segs.Count > 0 && segs[0].Path == "" && segs.Count == 1 ? "\uE7F4" : "\uE8B7";
                Theme.DrawGlyph(g, lead, new Rectangle(Theme.S(6), 0, Theme.S(26), Height), Theme.AccentText, Theme.GlyphSmall);
            }
            if (!overflow.IsEmpty)
            {
                if (overflow.Contains(Mouse)) using (var b = new SolidBrush(Theme.HoverS)) Theme.FillRound(g, b, overflow, Theme.R);
                Theme.DrawGlyph(g, "\uE712", overflow, Theme.Dim, Theme.GlyphSmall);
            }
            for (int i = firstVisible; i < segs.Count; i++)
            {
                var s = segs[i];
                if (i == dropHot) using (var b = new SolidBrush(Theme.Sel)) Theme.FillRound(g, b, Rectangle.Union(s.R, s.Chev), Theme.R);
                else if (s.R.Contains(Mouse)) using (var b = new SolidBrush(Theme.HoverS)) Theme.FillRound(g, b, s.R, Theme.R);
                TextRenderer.DrawText(g, s.Text, Theme.UI, s.R, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                if (s.Chev.Contains(Mouse)) using (var b = new SolidBrush(Theme.HoverS)) Theme.FillRound(g, b, s.Chev, Theme.R);
                Theme.DrawGlyph(g, "\uE76C", s.Chev, Theme.Dim, Theme.GlyphSmall);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (editing || e.Button != MouseButtons.Left) return;
            if (!overflow.IsEmpty && overflow.Contains(e.Location))
            {
                var m = Theme.NewMenu();
                for (int i = 0; i < firstVisible; i++) { var s = segs[i]; Theme.Item(m.Items, s.Text, "\uE8B7", () => { if (Navigate != null) Navigate(s.Path); }); }
                m.Show(this, new Point(overflow.X, Height));
                return;
            }
            for (int i = firstVisible; i < segs.Count; i++)
            {
                var s = segs[i];
                if (s.R.Contains(e.Location)) { if (Navigate != null) Navigate(s.Path); return; }
                if (s.Chev.Contains(e.Location)) { ShowSub(s); return; }
            }
            BeginEdit();
        }

        void ShowSub(Seg s)
        {
            var m = Theme.NewMenu();
            try
            {
                if (s.Path == "")
                    foreach (var d in DriveCache.Snapshot()) { var dd = d; Theme.Item(m.Items, dd.Label, "\uEDA2", () => { if (Navigate != null) Navigate(dd.Root); }); }
                else
                {
                    var dirs = new List<string>();
                    foreach (var d in Directory.GetDirectories(s.Path))
                    {
                        try { if ((File.GetAttributes(d) & FileAttributes.Hidden) != 0 && !Settings.ShowHidden) continue; } catch { }
                        dirs.Add(d);
                        if (dirs.Count >= 300) break;
                    }
                    dirs.Sort((a, b) => Native.StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b)));
                    foreach (var d in dirs) { var dd = d; Theme.Item(m.Items, Path.GetFileName(dd), "\uE8B7", () => { if (Navigate != null) Navigate(dd); }); }
                }
            }
            catch { }
            if (m.Items.Count == 0) { var it = Theme.Item(m.Items, Theme.L("(alt klasör yok)", "(no subfolders)"), null, null); it.Enabled = false; }
            m.Show(this, new Point(s.Chev.X, Height));
        }
    }

    // ------------------------------------------------------------------ komut çubuğu
    class CmdItem
    {
        public string Glyph, Text, Tip;
        public Action<Control, Rectangle> Click, DropClick;
        public Func<bool> Enabled, Visible, Checked;
        public bool Separator, DropDown, Right;
        public Rectangle R; public int Pad; // Pad: genişletilmiş düğmede içeriği ortalamak için yan boşluk
    }

    class CommandBar : FlatControl
    {
        public List<CmdItem> Items = new List<CmdItem>();
        ToolTip tip = new ToolTip();
        CmdItem hot;

        public CommandBar() { Height = Theme.S(38); Dock = DockStyle.Top; }

        // İlk ayraç ve ondan sonraki düğmeler bu x konumundan (kenar çubuğunun sağ kenarı) başlar; null veya küçükse doğal konum.
        public Func<int> AlignX;

        public CmdItem Add(string glyph, string text, string tip, Action<Control, Rectangle> click)
        {
            var c = new CmdItem { Glyph = glyph, Text = text, Tip = tip, Click = click };
            Items.Add(c); return c;
        }
        public void AddSep() { Items.Add(new CmdItem { Separator = true }); }

        static List<CmdItem> Visible(List<CmdItem> src)
        {
            var l = new List<CmdItem>();
            foreach (var it in src)
            {
                if (it.Visible != null && !it.Visible()) continue;
                if (it.Separator && (l.Count == 0 || l[l.Count - 1].Separator)) continue;
                l.Add(it);
            }
            while (l.Count > 0 && l[l.Count - 1].Separator) l.RemoveAt(l.Count - 1);
            return l;
        }

        // Yazının sağındaki boşluk: açılır oku olmayan düğmede sol boşlukla dengelenir (içerik ortalı görünür).
        static int Trail(CmdItem it) { return it.DropDown ? Theme.S(10) : 0; }

        int WidthOf(CmdItem it, int h)
        {
            if (it.Text == null) return h;
            return Theme.S(36) + Theme.TextW(it.Text) + Theme.S(3) + (it.DropDown ? Theme.S(18) : 0) + Trail(it);
        }

        void DoLayout()
        {
            int gap = Theme.S(8);
            int top = Theme.S(4), h = Height - Theme.S(8);
            foreach (var it in Items) it.R = Rectangle.Empty;
            int pad = Theme.S(16);
            int sg = Theme.S(5); // düğme kutusu ile ayraç (veya kenar) arasındaki eşit boşluk
            int alignX = AlignX != null ? AlignX() : 0;
            int x = alignX > 0 ? sg : pad;
            bool aligned = false;
            var leftItems = Visible(Items.Where(i => !i.Right).ToList());
            foreach (var it in Items) it.Pad = 0;
            for (int li = 0; li < leftItems.Count; li++)
            {
                var it = leftItems[li];
                if (it.Separator)
                {
                    // Ayraç, önceki düğmenin kutusundan sg kadar sonra gelir; sonraki düğme ayraçtan sg sonra başlar (iki yanda eşit boşluk).
                    // İlk ayraç kenar çubuğunun çizgisiyle aynı hizaya gelir.
                    int sx = x - gap + sg;
                    if (!aligned) { aligned = true; if (alignX > sx) sx = alignX; }
                    it.R = new Rectangle(sx, 0, Theme.LineW, Height); x = sx + Theme.LineW + sg; continue;
                }
                int w = WidthOf(it, h);
                // Ayraçtan önceki son düğme ("Yeni"), kenar çubuğu sütununu dolduracak kadar uzar; içeriği ortalanır.
                if (!aligned && li + 1 < leftItems.Count && leftItems[li + 1].Separator && alignX > 0)
                {
                    int target = alignX - sg - x;
                    if (target > w) { it.Pad = (target - w) / 2; w = target; }
                }
                it.R = new Rectangle(x, top, w, h); x += w + gap;
            }
            int rx = Width - pad;
            var right = Visible(Items.Where(i => i.Right).ToList());
            for (int i = right.Count - 1; i >= 0; i--)
            {
                var it = right[i];
                if (it.Separator) { it.R = new Rectangle(rx - gap / 2 - Theme.LineW / 2, 0, Theme.LineW, Height); rx -= Theme.S(10); continue; }
                int w = WidthOf(it, h);
                it.R = new Rectangle(rx - w, top, w, h); rx -= w + gap;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Surface);
            DoLayout();
            foreach (var it in Items)
            {
                if (it.R.IsEmpty) continue;
                if (it.Separator) { using (var sb = new SolidBrush(Theme.Border)) g.FillRectangle(sb, it.R); continue; }
                bool en = it.Enabled == null || it.Enabled();
                bool isHot = en && it.R.Contains(Mouse);
                bool chk = it.Checked != null && it.Checked();
                if (isHot || chk) using (var b = new SolidBrush(isHot && Down ? Theme.Press : Theme.HoverS)) Theme.FillRound(g, b, it.R, Theme.R);
                Color c = en ? Theme.Text : Theme.Disabled;
                bool isTrash = Theme.IsTrash(it.Glyph);
                if (it.Text == null) Theme.DrawGlyph(g, it.Glyph, it.R, en ? (isTrash ? Theme.TrashRed : (chk ? Theme.AccentText : Theme.Text)) : Theme.Disabled, Theme.GlyphMid);
                else
                {
                    var gr2 = new Rectangle(it.R.X + Theme.S(10) + it.Pad, it.R.Y, Theme.S(20), it.R.Height);
                    if (it.Glyph == "qa-extract") Icons.Draw(g, it.Glyph, it.R.X + it.Pad + Theme.S(18), it.R.Y + it.R.Height / 2f, Math.Min(gr2.Width, gr2.Height) * 1.12f, en ? Theme.AccentText : Theme.Disabled, Theme.Win11);
                    else Theme.DrawGlyph(g, it.Glyph, gr2, en ? (isTrash ? Theme.TrashRed : Theme.AccentText) : Theme.Disabled, Theme.Glyph);
                    int tw = it.R.Width - 2 * it.Pad - Theme.S(36) - Trail(it) - (it.DropDown ? Theme.S(18) : 0);
                    TextRenderer.DrawText(g, it.Text, Theme.UI, new Rectangle(it.R.X + it.Pad + Theme.S(36), it.R.Y, tw, it.R.Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    if (it.DropDown) Theme.DrawGlyph(g, "\uE70D", new Rectangle(it.R.Right - it.Pad - Theme.S(10) - Theme.S(12), it.R.Y, Theme.S(12), it.R.Height), Theme.Dim, Theme.GlyphSmall);
                }
            }
        }

        CmdItem Hit(Point p) { foreach (var it in Items) if (!it.Separator && !it.R.IsEmpty && it.R.Contains(p)) return it; return null; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = Hit(e.Location);
            if (h != hot) { hot = h; tip.SetToolTip(this, h != null ? (h.Tip ?? h.Text ?? "") : ""); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            var it = Hit(e.Location);
            if (it != null && (it.Enabled == null || it.Enabled()))
            {
                if (it.DropDown && it.DropClick != null && e.X >= it.R.Right - it.Pad - Theme.S(30)) it.DropClick(this, it.R);
                else if (it.Click != null) it.Click(this, it.R);
            }
        }
    }

    // ------------------------------------------------------------------ kenar çubuğu
    class SideBar : FlatControl
    {
        public class Entry { public int Kind; public string Text, Path, Glyph, Caption; public double Fill = -1; public int Y, H; }
        List<Entry> entries = new List<Entry>();
        public string Current = "";
        int scroll, dropHot = -1;
        public event Action<string, bool> Navigate;
        public event Action<string> Unpin;
        public event Action<string, int> MovePin;       // path, yön
        public event Action<string, string[], DragDropEffects> DropOn;   // hedef yol (null = sabitle)

        public SideBar() { AllowDrop = true; Width = Theme.S(Settings.SidebarWidth); }

        static string GlyphFor(string path)
        {
            try
            {
                string n = path.TrimEnd('\\');
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "qa-monitor";
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "qa-doc";
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "qa-image";
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "qa-music";
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "qa-video";
                string fn = System.IO.Path.GetFileName(n);
                if (fn.Equals("Downloads", StringComparison.OrdinalIgnoreCase) || fn.Equals("İndirilenler", StringComparison.OrdinalIgnoreCase)) return "qa-download";
            }
            catch { }
            return "qa-folder";
        }

        static bool IsSystemRoot(string root)
        {
            try { return string.Equals(root, System.IO.Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        public void Rebuild()
        {
            entries = new List<Entry>();
            entries.Add(new Entry { Kind = 0, Text = Theme.L("Hızlı erişim", "Quick access"), H = Theme.S(32) });
            foreach (var p in Settings.Pinned)
            {
                string name = ShellIcons.DisplayNameOf(p);
                if (string.IsNullOrEmpty(name)) name = p;
                entries.Add(new Entry { Kind = 1, Text = name, Path = p, Glyph = GlyphFor(p), H = Theme.S(36) });
            }
            entries.Add(new Entry { Kind = 4, H = Theme.S(20) });
            entries.Add(new Entry { Kind = 2, Text = Theme.L("Bu bilgisayar", "This PC"), Path = "", Glyph = "qa-pc", H = Theme.S(38) });
            entries.Add(new Entry { Kind = 4, H = Theme.S(18) });
            foreach (var d in DriveCache.Snapshot())
            {
                var en = new Entry { Kind = 3, Text = DriveCache.DisplayLabel(d), Path = d.Root, Glyph = d.Type == System.IO.DriveType.Network ? "\uE8CE" : d.Type == System.IO.DriveType.CDRom ? "\uE958" : d.Type == System.IO.DriveType.Removable ? "\uE88E" : IsSystemRoot(d.Root) ? "\uF002" : "\uEDA2", H = Theme.S(60) };
                if (d.Total > 0) { en.Fill = 1.0 - (double)d.Free / d.Total; en.Caption = Fmt.Size(d.Free) + " " + Theme.L("boş", "free") + " / " + Fmt.Size(d.Total); }
                entries.Add(en);
            }
            int y = Theme.S(6);
            foreach (var en in entries) { en.Y = y; y += en.H; }
            Invalidate();
        }

        int TotalH { get { return entries.Count == 0 ? 0 : entries[entries.Count - 1].Y + entries[entries.Count - 1].H + Theme.S(6); } }

        Entry Hit(Point p)
        {
            int y = p.Y + scroll;
            foreach (var en in entries) if (y >= en.Y && y < en.Y + en.H) return en;
            return null;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            long maxS = Math.Max(0, (long)TotalH - Height); long nv = (long)scroll - e.Delta / 2; scroll = (int)Math.Max(0, Math.Min(maxS, nv));
            Invalidate();
            base.OnMouseWheel(e);
        }


        // Kenar cubugu simgeleri: renkli Windows tarzi set.
        // Klasor/dosya listesi kabuk simgesi kullanir; hizli erisim ve disk satirlari cizgi simge kullanir.

        static int QuickIndexFor(Entry en)
        {
            if (en == null) return -1;
            if (en.Kind == 2) return 11; // Bu bilgisayar satırı
            string path = en.Path ?? "";
            string name = "";
            try { name = System.IO.Path.GetFileName(path.TrimEnd('\\')); } catch { }
            string low = (name + " " + path).ToLowerInvariant();
            try
            {
                if (low.Contains("onedrive") || low.Contains("bulut")) return 9;
                if (path.StartsWith("\\\\")) return 10; // ağ yolu
                if (low.Contains("645ff040")) return 15; // geri dönüşüm kutusu CLSID
                if (low.Contains("\\recent\\") || low.Contains("son kullanılan")) return 8;
                if (low.Contains("favorites") || low.Contains("sık kullanılan")) return 6;
                if (low.Contains("wi-fi") || low.Contains("wifi")) return 12;
                if (low.Contains("bluetooth")) return 13;
                if (low.Contains("hızlı ayar") || name.Equals("Ayarlar", StringComparison.OrdinalIgnoreCase)) return 14;
                string n = path.TrimEnd('\\');
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return 0;
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return 2;
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return 3;
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return 5;
                if (string.Equals(n, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return 4;
                if (string.Equals(name, "Downloads", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "İndirilenler", StringComparison.OrdinalIgnoreCase)) return 1;
                // Sürücü kökü (örn. C:\) sabitlenmişse Bu bilgisayar simgesi
                if (n.Length == 2 && n[1] == ':') return 11;
            }
            catch { }
            return -1;
        }

        static string LineNameFor(Entry en)
        {
            switch (QuickIndexFor(en))
            {
                case 0: return "qa-monitor";
                case 1: return "qa-download";
                case 2: return "qa-doc";
                case 3: return "qa-image";
                case 4: return "qa-video";
                case 5: return "qa-music";
                case 6: return "qa-star";
                case 7: return "qa-pin";
                case 8: return "qa-clock";
                case 9: return "qa-cloud";
                case 10: return "qa-server";
                case 11: return "qa-pc";
                case 12: return "qa-wifi";
                case 13: return "qa-bluetooth";
                case 14: return "qa-gear";
                case 15: return "qa-trash";
            }
            return en != null && en.Kind == 1 ? "qa-folder" : null;
        }

        static void DrawLineIcon(Graphics g, string name, Rectangle gr)
        {
            if (!Icons.Has(name)) { Theme.DrawGlyph(g, name, gr, Theme.AccentText, Theme.GlyphMid); return; } // renkli karşılığı yoksa Windows simge yazı tipi
            int s = Math.Min(gr.Width, gr.Height);
            if (s <= 0) s = Theme.S(22);
            Icons.Draw(g, name, gr.X + gr.Width / 2f, gr.Y + gr.Height / 2f, s * 0.82f, Theme.AccentText, Theme.Win11);
        }

        void QuickIconFor(Graphics g, Entry en, Rectangle gr)
        {
            // Hizli erisim: renkli Windows tarzi set, kabuk simgesi degil
            string name = LineNameFor(en);
            if (name != null && Icons.Has(name)) { DrawLineIcon(g, name, gr); return; }
            Theme.DrawGlyph(g, en != null ? en.Glyph : "qa-folder", gr, Theme.AccentText, Theme.GlyphMid);
        }

        // Disk satiri simgesi: ayni cizgi seti (sabit disk / CD / USB / ag sunucusu)
        void DriveIconFor(Graphics g, Entry en, Rectangle gr)
        {
            string name = "qa-drive";
            try
            {
                var d = DriveCache.Snapshot().FirstOrDefault(x => string.Equals(x.Root, en.Path, StringComparison.OrdinalIgnoreCase));
                if (d != null)
                    name = d.Type == System.IO.DriveType.Removable ? "qa-usb"
                         : d.Type == System.IO.DriveType.CDRom ? "qa-disc"
                         : d.Type == System.IO.DriveType.Network ? "qa-server"
                         : string.Equals(d.Root.TrimEnd('\\'), System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ? "qa-drive-sys" : "qa-drive";
            }
            catch { }
            DrawLineIcon(g, name, gr);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Bg);
            g.TranslateTransform(0, -scroll);
            string cur = (Current ?? "").TrimEnd('\\');
            Entry exact = entries.FirstOrDefault(x => x.Kind > 0 && x.Path != null && string.Equals(x.Path.TrimEnd('\\'), cur, StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < entries.Count; i++)
            {
                var en = entries[i];
                var r = new Rectangle(0, en.Y, Width, en.H);
                if (en.Kind == 4)
                {
                    Theme.HLine(g, 0, Width, en.Y + en.H / 2 - Theme.LineW / 2);
                    continue;
                }
                if (en.Kind == 0)
                {
                    TextRenderer.DrawText(g, en.Text, Theme.UISmall, new Rectangle(Theme.S(16), en.Y, Width, en.H), Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    if (i == dropHot) using (var p = new Pen(Theme.AccentText, 2)) g.DrawRectangle(p, r);
                    continue;
                }
                bool sel = en == exact;
                bool hot = !Down && r.Contains(new Point(Mouse.X, Mouse.Y + scroll)) || i == dropHot;
                var rr = new Rectangle(r.X, r.Y + 1, r.Width, r.Height - 2);
                if (sel) using (var b = new SolidBrush(Theme.Sel)) Theme.FillRound(g, b, rr, Theme.Win11 ? Theme.R : 0);
                else if (hot) using (var b = new SolidBrush(Theme.Hover)) Theme.FillRound(g, b, rr, Theme.Win11 ? Theme.R : 0);
                if (sel) using (var b = new SolidBrush(Theme.AccentText)) g.FillRectangle(b, new Rectangle(0, r.Y + (r.Height - Theme.S(18)) / 2, Theme.S(3), Theme.S(18)));
                var gr = new Rectangle(r.X + Theme.S(14), en.Kind == 3 ? en.Y + Theme.S(6) : en.Y, en.Kind == 3 ? Theme.S(34) : Theme.S(30), en.Kind == 3 ? Theme.S(28) : en.H);
                // Disk satırlarında dosya listesindeki disk çizimini bire bir kullan (aynı renk/şekil).
                // Önceki hâlde küçük kutuya sığmayan çizgi simge sıkışıyordu ve disk gibi görünmüyordu.
                if (en.Kind == 3) DriveIconFor(g, en, gr);
                else if (en.Kind == 1) QuickIconFor(g, en, gr);  // Hızlı Erişim'in altındaki sabitlenmiş klasörler: dosya listesindeki renkli klasör simgesi
                else if (en.Kind == 2) QuickIconFor(g, en, gr); // Bu bilgisayar: settteki q11 simgesi
                else Theme.DrawGlyph(g, en.Glyph, gr, Theme.AccentText, Theme.GlyphMid);
                int tx = gr.Right + Theme.S(8);
                if (en.Kind == 3)
                {
                    TextRenderer.DrawText(g, en.Text, Theme.UI, new Rectangle(tx, en.Y + Theme.S(6), r.Right - tx - Theme.S(6), Theme.S(24)), Theme.Text, Theme.TF);
                    if (en.Fill >= 0)
                    {
                        var br = new Rectangle(tx, en.Y + Theme.S(35), r.Right - tx - Theme.S(12), Theme.S(5));
                        using (var b = new SolidBrush(Theme.Border)) Theme.FillRound(g, b, br, Theme.Win11 ? Theme.S(2) : 0);
                        int w = (int)(br.Width * Math.Min(1, en.Fill));
                        if (w > 0) using (var b = new SolidBrush(Theme.UsageColor(en.Fill))) Theme.FillRound(g, b, new Rectangle(br.X, br.Y, w, br.Height), Theme.Win11 ? Theme.S(2) : 0);
                        TextRenderer.DrawText(g, en.Caption, Theme.UISmall, new Rectangle(tx, en.Y + Theme.S(41), r.Right - tx - Theme.S(6), Theme.S(15)), Theme.Dim, Theme.TF);
                    }
                }
                else TextRenderer.DrawText(g, en.Text, Theme.UI, new Rectangle(tx, en.Y, r.Right - tx - Theme.S(6), en.H), Theme.Text, Theme.TF);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var en = Hit(e.Location);
            if (en == null || en.Kind == 0 || en.Path == null) return;
            if (e.Button == MouseButtons.Left && Navigate != null) Navigate(en.Path, false);
            else if (e.Button == MouseButtons.Middle && Navigate != null) Navigate(en.Path, true);
            else if (e.Button == MouseButtons.Right)
            {
                var m = Theme.NewMenu();
                Theme.Item(m.Items, Theme.L("Yeni sekmede aç", "Open in new tab"), "\uE8A7", () => { if (Navigate != null) Navigate(en.Path, true); });
                if (en.Kind == 1)
                {
                    Theme.Sep(m.Items);
                    Theme.Item(m.Items, Theme.L("Yukarı taşı", "Move up"), "qa-moveup", () => { if (MovePin != null) MovePin(en.Path, -1); });
                    Theme.Item(m.Items, Theme.L("Aşağı taşı", "Move down"), "qa-movedown", () => { if (MovePin != null) MovePin(en.Path, 1); });
                    Theme.Item(m.Items, Theme.L("Hızlı erişimden kaldır", "Unpin from Quick access"), "\uE77A", () => { if (Unpin != null) Unpin(en.Path); });
                }
                m.Show(this, e.Location);
            }
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            e.Effect = DragDropEffects.None;
            int old = dropHot; dropHot = -1;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var p = PointToClient(new Point(e.X, e.Y));
                var en = Hit(p);
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (en != null)
                {
                    if (en.Kind == 0 && files.Any(f => Directory.Exists(f))) { e.Effect = DragDropEffects.Link; dropHot = entries.IndexOf(en); }
                    else if (en.Kind != 0 && !string.IsNullOrEmpty(en.Path) && !DragUtil.Invalid(files, en.Path)) { e.Effect = DragUtil.Choose(e, files, en.Path); dropHot = entries.IndexOf(en); }
                }
            }
            if (old != dropHot) Invalidate();
            base.OnDragOver(e);
        }
        protected override void OnDragLeave(EventArgs e) { dropHot = -1; Invalidate(); base.OnDragLeave(e); }
        protected override void OnDragDrop(DragEventArgs e)
        {
            var p = PointToClient(new Point(e.X, e.Y));
            var en = Hit(p);
            dropHot = -1; Invalidate();
            if (en == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (DropOn != null) DropOn(en.Kind == 0 ? null : en.Path, files, e.Effect);
            base.OnDragDrop(e);
        }
    }

    // Kenar çubuğu ile içerik arasındaki net dikey ayraç; sürükleyerek genişlik ayarlanır
    class VSplit : FlatControl
    {
        public Control Target; public event Action Moved, DragStarted;
        bool drag; int sx, sw;
        public VSplit() { Width = Theme.S(5); Cursor = Cursors.VSplit; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Bg);
            Theme.VLine(e.Graphics, 0, 0, Height);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Target != null) { drag = true; sx = Cursor.Position.X; sw = Target.Width; Capture = true; if (DragStarted != null) DragStarted(); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!drag) return;
            int max = Math.Max(Theme.S(160), (Parent != null ? Parent.ClientSize.Width : 900) / 2);
            Target.Width = Math.Max(Theme.S(120), Math.Min(max, sw + Cursor.Position.X - sx));
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag) { drag = false; Capture = false; if (Moved != null) Moved(); }
        }
    }

    // ------------------------------------------------------------------ durum çubuğu
    class StatusBarX : FlatControl
    {
        public string LeftText = "", RightText = "";
        public event Action<int> ViewClick;
        public event Action DualClick;
        public Func<bool> DualChecked;
        public Func<int> CurrentView;  // etkin panelin görünümü; yoksa Settings.ViewMode (varsayılan)
        ToolTip tip = new ToolTip(); string tipText = "";
        public StatusBarX() { Height = Theme.S(32); Dock = DockStyle.Bottom; }
        int Sz { get { return Theme.S(28); } }
        Rectangle Large { get { return new Rectangle(Width - Theme.S(8) - Sz, (Height - Sz) / 2, Sz, Sz); } }
        Rectangle Details { get { var l = Large; return new Rectangle(l.X - Sz, l.Y, Sz, Sz); } }
        int SepX { get { return Details.X - Theme.S(7); } }
        Rectangle Dual { get { return new Rectangle(SepX - Theme.S(7) - Sz, (Height - Sz) / 2, Sz, Sz); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Bg);
            Theme.HLine(g, 0, Width, 0);
            var d0 = Dual;
            TextRenderer.DrawText(g, LeftText, Theme.UI, new Rectangle(Theme.S(12), 0, Math.Max(10, d0.X - Theme.S(320)), Height), Theme.Dim, Theme.TF);
            TextRenderer.DrawText(g, RightText, Theme.UI, new Rectangle(d0.X - Theme.S(220), 0, Theme.S(210), Height), Theme.Dim, Theme.TF | TextFormatFlags.Right);
            Theme.VLine(g, SepX, Theme.S(7), Height - Theme.S(7));
            Paint1(g, d0, "qa-pane", DualChecked != null && DualChecked());
            int curView = CurrentView != null ? CurrentView() : Settings.ViewMode;
            Paint1(g, Details, "qa-details", curView == 0);
            Paint1(g, Large, "qa-large", curView == 4);
        }
        void Paint1(Graphics g, Rectangle r, string glyph, bool cur)
        {
            if (cur || r.Contains(Mouse)) using (var b = new SolidBrush(cur ? Theme.Sel : Theme.Hover)) Theme.FillRound(g, b, r, Theme.R);
            Theme.DrawGlyph(g, glyph, r, cur ? Theme.AccentText : Theme.Dim, Theme.Glyph);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string t = Dual.Contains(e.Location) ? Theme.L("Çift panel (Ctrl+Shift+D)", "Dual pane (Ctrl+Shift+D)")
                : Details.Contains(e.Location) ? Theme.L("Ayrıntılar", "Details") : Large.Contains(e.Location) ? Theme.L("Büyük simgeler", "Large icons") : "";
            if (t != tipText) { tipText = t; tip.SetToolTip(this, t); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (Dual.Contains(e.Location)) { if (DualClick != null) DualClick(); }
            else if (Details.Contains(e.Location)) { if (ViewClick != null) ViewClick(0); }
            else if (Large.Contains(e.Location)) { if (ViewClick != null) ViewClick(4); }
        }
    }

    // ------------------------------------------------------------------ önizleme bölmesi
    class PreviewPane : FlatControl
    {
        public FileItem Item;
        public List<FileItem> Items = new List<FileItem>();
        StringBuilder previewText;
        bool textLoading;

        public PreviewPane() { Thumbs.Ready += () => { if (!IsDisposed) Invalidate(); }; }
        public void ApplyTheme() { Invalidate(); }

        public void SetItem(FileItem it, List<FileItem> items)
        {
            Item = it; Items = items ?? new List<FileItem>();
            previewText = null; textLoading = false;
            Invalidate();
            if (it != null && it.Kind == 0 && !it.IsDir && IsTextExt(it.Ext)) LoadText(it);
        }

        static bool IsTextExt(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return false;
            switch (ext.ToLowerInvariant())
            {
                case ".txt": case ".log": case ".md": case ".ini": case ".cfg": case ".xml":
                case ".json": case ".csv": case ".html": case ".htm": case ".css": case ".js":
                case ".cs": case ".cpp": case ".c": case ".h": case ".java": case ".py": case ".vb":
                case ".srt": case ".bat": case ".ps1": case ".reg":
                    return true;
                default: return false;
            }
        }

        void LoadText(FileItem it)
        {
            textLoading = true;
            string path = it.FullPath;
            var t = new Thread(() =>
            {
                string txt = "";
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var sr = new StreamReader(fs, true))
                    {
                        var buf = new char[8192]; int n = 0;
                        while (n < 6000) { int r = sr.Read(buf, n, Math.Min(2000, 6000 - n)); if (r <= 0) break; n += r; }
                        txt = new string(buf, 0, n);
                    }
                }
                catch { }
                App.Post(() => { if (Item == it) { previewText = new StringBuilder(txt); textLoading = false; Invalidate(); } });
            });
            t.IsBackground = true; t.Start();
        }

        Bitmap Thumb()
        {
            if (Item == null || Item.Kind != 0 || Item.IsDir) return null;
            if (!Settings.Thumbnails || !Thumbs.Wants(Item)) return null;
            return Thumbs.Get(Item, Theme.S(320));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Surface);
            Theme.VLine(g, 0, 0, Height);
            int pad = Theme.S(16);
            int x = pad, w = Math.Max(10, Width - pad * 2 - Theme.LineW);
            int y = Theme.S(16);

            if (Item == null)
            {
                Theme.DrawText(g, Theme.L("Önizleme için bir öğe seçin.", "Select an item to preview."),
                    new Rectangle(x, y, w, Theme.S(20)), Theme.Dim, TextFormatFlags.Left);
                return;
            }

            // büyük görsel / küçük resim / simge
            int boxH = Theme.S(190);
            var box = new Rectangle(x, y, w, boxH);
            using (var br = new SolidBrush(Theme.Hover))
                Theme.FillRound(g, br, box, Theme.R);
            var tb = Thumb();
            if (tb != null)
            {
                float sc = Math.Min((float)box.Width / tb.Width, (float)box.Height / tb.Height);
                int iw = Math.Max(1, (int)(tb.Width * sc)), ih = Math.Max(1, (int)(tb.Height * sc));
                var dst = new Rectangle(box.X + (box.Width - iw) / 2, box.Y + (box.Height - ih) / 2, iw, ih);
                g.DrawImage(tb, dst);
                if (Thumbs.IsVideo(Item))
                {
                    int tw = Math.Max(Theme.S(30), Math.Min(Theme.S(52), iw / 6));
                    int th2 = tw * 3 / 4;
                    var tri = new Rectangle(box.X + box.Width - tw - Theme.S(8), box.Y + box.Height - th2 - Theme.S(8), tw, th2);
                    using (var fb = new SolidBrush(Color.FromArgb(215, Theme.UsageColor(0))))
                    using (var fp = new Pen(Color.FromArgb(235, 0, 0, 0), Math.Max(1f, Theme.Scale * 1.2f)))
                    {
                        var pts = new[] { new Point(tri.X + tri.Width / 5, tri.Y + Theme.LineW), new Point(tri.X + tri.Width / 5, tri.Bottom - Theme.LineW), new Point(tri.Right - Theme.LineW, tri.Y + tri.Height / 2) };
                        g.FillPolygon(fb, pts); g.DrawPolygon(fp, pts);
                    }
                }
            }
            else
            {
                int ip = Theme.S(96);
                string pn = PicIcons.NameFor(Item);
                if (pn == null || !PicIcons.DrawName(g, pn, box.X + (box.Width - ip) / 2, box.Y + (box.Height - ip) / 2, ip, false, Theme.Win11))
                {
                    int icon = ShellIcons.IndexFor(Item);
                    ShellIcons.DrawScaled(g, icon, box.X + (box.Width - ip) / 2, box.Y + (box.Height - ip) / 2, ip, false);
                }
            }
            y += boxH + Theme.S(14);

            string name = Item.Name ?? "";
            if (Item.Kind == 1) name = Item.Label ?? Item.FullPath;
            var nameRect = new Rectangle(x, y, w, Theme.S(38));
            Theme.DrawText(g, name, nameRect, Theme.Text, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            y += Theme.S(40);

            var lines = new List<KeyValuePair<string, string>>();
            if (Item.Kind == 1)
            {
                if (!string.IsNullOrEmpty(Item.TypeLabel)) lines.Add(new KeyValuePair<string, string>(Theme.L("Tür", "Type"), Item.TypeLabel));
                if (Item.Total > 0)
                {
                    lines.Add(new KeyValuePair<string, string>(Theme.L("Kullanılan alan", "Used space"), Fmt.Size(Math.Max(0, Item.Total - Math.Max(0, Item.Free)))));
                    lines.Add(new KeyValuePair<string, string>(Theme.L("Boş alan", "Free space"), Fmt.Size(Math.Max(0, Item.Free))));
                    lines.Add(new KeyValuePair<string, string>(Theme.L("Toplam boyut", "Total size"), Fmt.Size(Item.Total)));
                }
            }
            else if (Item.Kind == 0)
            {
                string tp = ShellIcons.TypeFor(Item);
                if (!string.IsNullOrEmpty(tp)) lines.Add(new KeyValuePair<string, string>(Theme.L("Tür", "Type"), tp));
                if (!Item.IsDir && Item.Size >= 0) lines.Add(new KeyValuePair<string, string>(Theme.L("Boyut", "Size"), Fmt.Size(Item.Size)));
                if (Item.Modified != DateTime.MinValue) lines.Add(new KeyValuePair<string, string>(Theme.L("Değiştirme tarihi", "Date modified"), Fmt.Date(Item.Modified)));
                if (Item.Created != DateTime.MinValue) lines.Add(new KeyValuePair<string, string>(Theme.L("Oluşturma tarihi", "Date created"), Fmt.Date(Item.Created)));
                if (!string.IsNullOrEmpty(Item.FullPath)) lines.Add(new KeyValuePair<string, string>(Theme.L("Konum", "Location"), Path.GetDirectoryName(Item.FullPath) ?? ""));
            }
            int lh = Theme.S(22);
            foreach (var kv in lines)
            {
                if (y + lh > Height - Theme.S(8)) break;
                Theme.DrawText(g, kv.Key, new Rectangle(x, y, w, lh), Theme.Dim, TextFormatFlags.Left);
                y += lh;
                var vr = new Rectangle(x, y, w, lh);
                Theme.DrawText(g, kv.Value ?? "", vr, Theme.Text, TextFormatFlags.Left);
                y += lh + Theme.S(2);
            }

            if (Items.Count > 1)
            {
                y += Theme.S(4);
                Theme.DrawText(g, Items.Count + " " + Theme.L("öğe seçili", "items selected"), new Rectangle(x, y, w, lh), Theme.Dim, TextFormatFlags.Left);
                y += lh;
            }

            // metin önizleme
            if (Item.Kind == 0 && !Item.IsDir && IsTextExt(Item.Ext))
            {
                y += Theme.S(8);
                Theme.HLine(g, x, x + w, y); y += Theme.S(8);
                int th = Height - y - Theme.S(12);
                if (th > Theme.S(24))
                {
                    var tr = new Rectangle(x, y, w, th);
                    using (var br = new SolidBrush(Theme.Hover)) Theme.FillRound(g, br, tr, Theme.R);
                    string txt = previewText == null ? (textLoading ? Theme.L("Yükleniyor…", "Loading…") : "") : previewText.ToString();
                    if (txt.Length > 6000) txt = txt.Substring(0, 6000);
                    using (var f = Theme.PxFont(Theme.UI.FontFamily, 9f))
                        TextRenderer.DrawText(g, txt, f, new Rectangle(tr.X + Theme.S(8), tr.Y + Theme.S(6), tr.Width - Theme.S(16), tr.Height - Theme.S(12)), Theme.Text,
                            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                }
            }
        }
    }
}
