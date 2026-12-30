using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    class FileList : ListView
    {
        public event Action<Point, bool> ContextAt;
        public event Action ColumnsMoved;
        public event Action<int> CtrlZoom;
        public bool WipeNext;
        public Func<int, bool> CanMarquee;

        // Tıklanan nokta bir öğeye mi denk geliyor? Ayrıntılar görünümünde satırın tamamı (yazının sağı dahil) öğedir;
        // yalnızca yerel GetItemAt'e güvenilmez, çünkü uzun adlarda yazının ilerisini "boş alan" sayabiliyor.
        bool HitAnyItem(Point pt)
        {
            if (GetItemAt(pt.X, pt.Y) != null) return true;
            int n = VirtualListSize;
            if (n == 0) return false;
            bool rows = View == View.Details;
            int from = 0, to = n;
            if (rows || View == View.List)
            {
                int top = (int)Native.SendMessage(Handle, 0x1027, IntPtr.Zero, IntPtr.Zero);   // LVM_GETTOPINDEX
                int per = (int)Native.SendMessage(Handle, 0x1028, IntPtr.Zero, IntPtr.Zero);   // LVM_GETCOUNTPERPAGE
                from = Math.Max(0, top); to = Math.Min(n, top + per + 2);
            }
            for (int i = from; i < to; i++)
            {
                var r = GetItemRect(i, ItemBoundsPortion.Entire);
                if (rows) r = new Rectangle(0, r.Top, Math.Max(r.Right, ClientSize.Width), r.Height);
                if (r.Contains(pt)) return true;
            }
            return false;
        }
        Marquee marquee;
        readonly HeaderHook hook = new HeaderHook();
        // OptimizedDoubleBuffer: görünüm değişiminde eski görüntünün ekranda kalmasını önler.
        // (Eski not: yalnızca yerel LVS_EX_DOUBLEBUFFER yeterli sanılıyordu; görünüm değişiminde yetmiyor.)
        public FileList()
        {
            hook.Owner = this;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }
        public void EndMarquee() { marquee = null; Capture = false; }
        public void RaiseMoved() { if (ColumnsMoved != null) ColumnsMoved(); }
        public void HookHeader()
        {
            IntPtr hh = Native.SendMessage(Handle, Native.LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
            if (hh == IntPtr.Zero || hook.Handle == hh) return;
            hook.ReleaseHandle();
            hook.AssignHandle(hh);
        }
        protected override void OnHandleDestroyed(EventArgs e) { if (marquee != null) marquee.End(); hook.ReleaseHandle(); base.OnHandleDestroyed(e); }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SendMessage(Handle, 0x1036, (IntPtr)0x10000, (IntPtr)0x10000);
        }
        protected override void WndProc(ref Message m)
        {
            // Seçim kutusu kendimizde: yerel kutu kendi döngüsünde tekerlek mesajlarını yutuyor.
            if (marquee != null)
            {
                if (m.Msg == 0x020A) { base.WndProc(ref m); if (marquee != null) marquee.Update(); return; }
                if (m.Msg == 0x0200) { marquee.Update(); return; } // WM_MOUSEMOVE
                if (m.Msg == 0x0202 || m.Msg == 0x0215 || m.Msg == 0x001F) { marquee.End(); if (m.Msg == 0x0202) return; }
            }
            if (m.Msg == 0x0201) // WM_LBUTTONDOWN boş alanda
            {
                long lp = (long)m.LParam;
                var pt = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                if (!HitAnyItem(pt))
                {
                    Focus();
                    var mq = new Marquee(this, pt);
                    Capture = true;
                    marquee = mq;
                    return;
                }
            }
            if (m.Msg == 0x020A) // WM_MOUSEWHEEL: Ctrl basılıysa mesajı kes; listeye gitmez, kaydırma olmaz. Büyük/işaretli dönüşümler yok.
            {
                long wp = (long)m.WParam;
                int keys = (int)(wp & 0xFF); // MK_* alt bayt; (int)WParam işaretli taşma yapıyordu
                if ((keys & 8) != 0) // MK_CONTROL
                {
                    int delta = (int)(wp >> 16) & 0xFFFF;
                    if (delta >= 0x8000) delta -= 0x10000; // işaretli 16-bit delta
                    if (CtrlZoom != null) CtrlZoom(delta);
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            if (m.Msg == 0x0014) // WM_ERASEBKGND
            {
                // Zemini ekrana ayrıca boyamak, fare öğelerin üzerinde gezerken titreme yapar.
                // Çift tamponlu liste zemini kendisi çizer; yalnızca görünüm değişiminde (WipeNext) siliyoruz.
                if (WipeNext)
                {
                    WipeNext = false;
                    using (var g = Graphics.FromHdc(m.WParam))
                    using (var b = new SolidBrush(BackColor))
                        g.FillRectangle(b, ClientRectangle);
                }
                m.Result = (IntPtr)1;
                return;
            }
            if (m.Msg == Native.WM_CONTEXTMENU)
            {
                long lp = (long)m.LParam;
                bool kb = (int)lp == -1;
                int x = (short)(lp & 0xFFFF), y = (short)((lp >> 16) & 0xFFFF);
                bool header = false;
                if (!kb)
                {
                    IntPtr hh = Native.SendMessage(Handle, Native.LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
                    Native.RECT hr;
                    if (hh != IntPtr.Zero && Native.GetWindowRect(hh, out hr) && x >= hr.Left && x < hr.Right && y >= hr.Top && y < hr.Bottom) header = true;
                }
                Point p;
                if (kb)
                {
                    p = new Point(Theme.S(20), Theme.S(20));
                    if (SelectedIndices.Count > 0) { var r = GetItemRect(SelectedIndices[0]); p = new Point(r.X + Theme.S(30), r.Bottom); }
                }
                else p = PointToClient(new Point(x, y));
                if (ContextAt != null) ContextAt(p, header);
                return;
            }
            base.WndProc(ref m);
        }
    }

    // Fare ile seçim kutusu; sürüklerken tekerlek ve kenardan kaydırma çalışır. Ctrl: tersine çevir, Shift: ekle.
    class Marquee
    {
        readonly FileList list;
        readonly Point anchor;          // içerik koordinatı (kaydırmadan bağımsız)
        readonly Rectangle[] rects;     // içerik koordinatı; sürükleme başında bir kez alınır
        readonly bool[] before, now;
        readonly bool toggle;
        readonly System.Windows.Forms.Timer scroll;
        readonly BoxForm box = new BoxForm();
        bool moved, ended;

        Point Origin() { return list.VirtualListSize > 0 ? list.GetItemRect(0).Location : Point.Empty; }

        public Marquee(FileList owner, Point start)
        {
            list = owner;
            var o = Origin();
            anchor = new Point(start.X - o.X, start.Y - o.Y);
            bool ctrl = (Control.ModifierKeys & Keys.Control) != 0, shift = (Control.ModifierKeys & Keys.Shift) != 0;
            toggle = ctrl;
            if (!ctrl && !shift) list.SelectedIndices.Clear();
            int n = list.VirtualListSize;
            rects = new Rectangle[n]; before = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var r = list.GetItemRect(i);
                r.Offset(-o.X, -o.Y);
                rects[i] = r;
            }
            foreach (int i in list.SelectedIndices) before[i] = true;
            now = (bool[])before.Clone();
            scroll = new System.Windows.Forms.Timer { Interval = 30 };
            scroll.Tick += (s, e) => AutoScroll();
            scroll.Start();
        }

        void AutoScroll()
        {
            if ((Control.MouseButtons & (MouseButtons.Left | MouseButtons.Right)) == 0) { End(); return; }
            var p = list.PointToClient(Cursor.Position);
            var c = list.ClientSize;
            int dx = p.X < 0 ? p.X : p.X > c.Width ? p.X - c.Width : 0;
            int dy = p.Y < 0 ? p.Y : p.Y > c.Height ? p.Y - c.Height : 0;
            if (dx == 0 && dy == 0) return;
            int min = Theme.S(32);
            if (dx != 0) dx = Math.Sign(dx) * Math.Max(min, Math.Abs(dx) / 2);
            if (dy != 0) dy = Math.Sign(dy) * Math.Max(min, Math.Abs(dy) / 2);
            Native.SendMessage(list.Handle, 0x1014, (IntPtr)dx, (IntPtr)dy); // LVM_SCROLL
            Update();
        }

        public void Update()
        {
            if (ended || list.VirtualListSize != rects.Length) { End(); return; }
            var p = list.PointToClient(Cursor.Position);
            var o = Origin();
            var a = new Point(anchor.X + o.X, anchor.Y + o.Y);
            if (!moved && Math.Abs(p.X - a.X) < SystemInformation.DragSize.Width && Math.Abs(p.Y - a.Y) < SystemInformation.DragSize.Height) return;
            moved = true;
            var r = Rectangle.FromLTRB(Math.Min(a.X, p.X), Math.Min(a.Y, p.Y), Math.Max(a.X, p.X) + 1, Math.Max(a.Y, p.Y) + 1);
            var content = r; content.Offset(-o.X, -o.Y);
            for (int i = 0; i < rects.Length; i++)
            {
                bool hit = rects[i].IntersectsWith(content) && (list.CanMarquee == null || list.CanMarquee(i));
                bool want = toggle ? before[i] ^ hit : before[i] || hit;
                if (want == now[i]) continue;
                now[i] = want;
                if (want) list.SelectedIndices.Add(i); else list.SelectedIndices.Remove(i);
            }
            var vis = Rectangle.Intersect(r, list.ClientRectangle);
            if (vis.Width < 1 || vis.Height < 1) { box.Hide(); return; }
            box.Bounds = list.RectangleToScreen(vis);
            if (!box.Visible) box.Show(list.FindForm());
            list.Update();
        }

        public void End()
        {
            if (ended) return;
            ended = true;
            scroll.Stop(); scroll.Dispose();
            box.Dispose();
            list.EndMarquee();
        }

        // Yarı saydam, tıklamayı geçiren ve odak almayan kutu
        class BoxForm : Form
        {
            public BoxForm()
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
                MinimumSize = new Size(1, 1); BackColor = Theme.Accent; Opacity = 0.3;
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x20 | 0x80; return cp; } // NOACTIVATE | TRANSPARENT | TOOLWINDOW
            }
            protected override void OnPaint(PaintEventArgs e) { ControlPaint.DrawBorder(e.Graphics, ClientRectangle, ControlPaint.Dark(BackColor), ButtonBorderStyle.Solid); }
        }
    }

    // Sütun başlığını kendimiz sürükleriz: temaya uygun hayalet görüntü ve ekleme çizgisi
    class HeaderHook : NativeWindow
    {
        public FileList Owner;
        int downCol = -1; Point downPt; bool dragging; int grabOffset, insertAt = -1;
        DragGhost ghost; DropMark mark;

        int Hit(Point pt, out uint flags)
        {
            var hi = new Native.HDHITTESTINFO { pt = new Native.POINT { X = pt.X, Y = pt.Y } };
            Native.SendMessage(Handle, 0x1206, IntPtr.Zero, ref hi);
            flags = hi.flags; return hi.iItem;
        }

        Native.RECT ItemRect(int idx) { var r = new Native.RECT(); Native.SendMessage(Handle, 0x1207, (IntPtr)idx, ref r); return r; }

        static Point Pt(IntPtr lp) { long v = (long)lp; return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF)); }

        protected override void WndProc(ref Message m)
        {
            try
            {
                switch (m.Msg)
                {
                    case 0x0203: // WM_LBUTTONDBLCLK: bölücüye çift tıklayıp sığdırma
                        ColumnGuard.ByUser = true;
                        break;
                    case 0x0201: // WM_LBUTTONDOWN
                        {
                            ColumnGuard.ByUser = true;
                            downPt = Pt(m.LParam); dragging = false;
                            uint fl; int idx = Hit(downPt, out fl);
                            bool onItem = idx > 0 && (fl & 0x2) != 0 && (fl & 0xC) == 0;   // başlık gövdesi, bölücü değil
                            downCol = onItem ? idx : -1;
                            if (onItem) grabOffset = downPt.X - ItemRect(idx).Left;
                            break;
                        }
                    case 0x0200: // WM_MOUSEMOVE
                        if (downCol > 0 && ((long)m.WParam & 1) != 0)
                        {
                            var p = Pt(m.LParam);
                            if (!dragging && Math.Abs(p.X - downPt.X) > Theme.S(6)) BeginDrag();
                            if (dragging) { UpdateDrag(p); return; }
                        }
                        break;
                    case 0x0202: // WM_LBUTTONUP
                        if (dragging)
                        {
                            dragging = false;
                            EndDrag(true);
                            Native.SendMessage(Handle, 0x1F, IntPtr.Zero, IntPtr.Zero);
                            Native.ReleaseCapture();
                            downCol = -1;
                            return;
                        }
                        downCol = -1;
                        break;
                    case 0x000F: // WM_PAINT: son sütunun sağındaki boşluğu liste zeminiyle aynı renge boya
                        base.WndProc(ref m);
                        PaintFiller();
                        return;
                    case 0x001F: // WM_CANCELMODE
                    case 0x0215: // WM_CAPTURECHANGED
                        break;
                }
            }
            catch { }
            base.WndProc(ref m);
        }

        void PaintFiller()
        {
            try
            {
                int right = 0;
                for (int i = 0; i < Owner.Columns.Count; i++) right = Math.Max(right, ItemRect(i).Right);
                Native.RECT cr; Native.GetClientRect(Handle, out cr);
                if (cr.Right > right)
                    using (var g = Graphics.FromHwnd(Handle))
                    using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, right, 0, cr.Right - right, cr.Bottom);
            }
            catch { }
        }

        void BeginDrag()
        {
            dragging = true;
            var r = ItemRect(downCol);
            Native.RECT wr; Native.GetWindowRect(Handle, out wr);
            string text = Owner.Columns[downCol].Text;
            ghost = new DragGhost(text, new Size(r.Right - r.Left, r.Bottom - r.Top));
            ghost.Location = new Point(wr.Left + r.Left, wr.Top + r.Top);
            ghost.Show();
            mark = new DropMark(r.Bottom - r.Top);
            mark.Show();
        }

        void UpdateDrag(Point p)
        {
            Native.RECT wr; Native.GetWindowRect(Handle, out wr);
            var r = ItemRect(downCol);
            int gx = Cursor.Position.X - grabOffset;
            if (ghost != null) ghost.Location = new Point(gx, wr.Top + r.Top);
            var rects = new List<Native.RECT>();
            for (int i = 0; i < Owner.Columns.Count; i++) rects.Add(ItemRect(i));
            rects.Sort((a, b) => a.Left.CompareTo(b.Left));
            int t = rects.Count;
            for (int k = 0; k < rects.Count; k++) if (p.X < rects[k].Left + (rects[k].Right - rects[k].Left) / 2) { t = k; break; }
            t = Math.Max(1, t);
            insertAt = t;
            int mx = t < rects.Count ? rects[t].Left : rects[rects.Count - 1].Right;
            if (mark != null) mark.Location = new Point(wr.Left + mx - mark.Width / 2, wr.Top + r.Top);
        }

        void EndDrag(bool apply)
        {
            if (ghost != null) { ghost.Close(); ghost.Dispose(); ghost = null; }
            if (mark != null) { mark.Close(); mark.Dispose(); mark = null; }
            if (!apply || insertAt < 1 || downCol < 1) return;
            var col = Owner.Columns[downCol];
            int d = col.DisplayIndex;
            int ni = insertAt > d ? insertAt - 1 : insertAt;
            if (ni < 1) ni = 1;
            if (ni != d) { col.DisplayIndex = ni; Owner.RaiseMoved(); Owner.Invalidate(); }
        }
    }

    class GhostBase : Form
    {
        public GhostBase()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; } base.WndProc(ref m); }
    }

    class DragGhost : GhostBase
    {
        string text;
        public DragGhost(string t, Size sz) { text = t; Size = sz; Opacity = 0.94; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.HoverS);
            Theme.DrawText(g, text, new Rectangle(Theme.S(8), 0, Width - Theme.S(16), Height), Theme.Text, 0);
            using (var p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(Theme.AccentText)) g.FillRectangle(b, 0, Height - Theme.S(2), Width, Theme.S(2));
        }
    }

    class DropMark : GhostBase
    {
        public DropMark(int h) { Size = new Size(Theme.S(3), h); BackColor = Theme.AccentText; }
    }

    class LoadResult
    {
        public List<FileItem> Items; public string Full; public ArchiveHandle Arc; public string Inner = "";
        public Exception Err; public bool NeedPw; public string OpenFile;
    }

    class FilePane : UserControl
    {
        public FileList List;
        public MainForm Host;
        public string CurrentFull = "";
        public int ViewMode = -1;
        public int ZoomPx; // bu panelin simge boyutu, 96 DPI'da px; 0 ise görünümün varsayılanı
        bool clearedForLoad;  // gezinme baslarken eski klasor ekrandan silindi mi?
        bool inApply;  // EndLoad kilidi icinde ApplyView calisiyor mu? (cift ApplyView onleme)  // bu panelin (sekme/bölme) görünümü; -1 ise henüz seçilmedi, klasörün kayıtlı görünümü ya da varsayılan kullanılır
        public ArchiveHandle Arc; public string ArcInner = "";
        public string Filter = "";
        public bool Started, QuietFirst;
        public event EventHandler PathChanged, SelectionChanged2, Activated2;

        List<FileItem> all = new List<FileItem>(), view = new List<FileItem>();
        Stack<string> back = new Stack<string>(), fwd = new Stack<string>();
        FileSystemWatcher watcher;
        System.Windows.Forms.Timer refreshTimer, selTimer;
        int gen, hover = -1, dropIdx = -1;
        bool dragging, building, selPending;
        TextBox renameBox; FileItem renaming;
        ColumnHeader[] order;
        Action afterLoad;
        List<int> pendingSel; int pendingTop; int headerCount;
        DateTime suppressWatcherUntil = DateTime.MinValue;

        static readonly string[] ColTr = { "Ad", "Değiştirme tarihi", "Tür", "Boyut", "Oluşturma tarihi" };
        static readonly string[] ColEn = { "Name", "Date modified", "Type", "Size", "Date created" };
        public static string ColName(int id) { return Theme.Tr ? ColTr[id] : ColEn[id]; }

        public FilePane(MainForm host)
        {
            Host = host;
            BackColor = Theme.Bg;
            List = new FileList
            {
                Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, BorderStyle = BorderStyle.None,
                VirtualMode = true, OwnerDraw = true, AllowColumnReorder = false, MultiSelect = true, AllowDrop = true,
                BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.UI, HeaderStyle = ColumnHeaderStyle.Clickable,
                ShowItemToolTips = false, LabelEdit = false
            };
            Controls.Add(List);
            ApplyRowHeight();
            BuildColumns();
            SetViewMode(EffectiveView());

            List.CanMarquee = i => i < view.Count && view[i].Kind != 3; // grup başlıkları seçilmez
            List.RetrieveVirtualItem += OnRetrieve;
            List.DrawItem += OnDrawItem;
            List.DrawSubItem += (s, e) => { e.DrawDefault = false; };
            List.DrawColumnHeader += OnDrawHeader;
            List.SearchForVirtualItem += OnSearch;
            List.ItemActivate += (s, e) => OpenSelection(false);
            List.ItemDrag += OnItemDrag;
            List.SelectedIndexChanged += (s, e) => QueueSelection();
            List.VirtualItemsSelectionRangeChanged += (s, e) => QueueSelection();
            List.ColumnClick += (s, e) => SetSort((int)List.Columns[e.Column].Tag);
            List.ColumnsMoved += () => { order = null; SaveColumnState(); };
            List.ColumnWidthChanged += (s, e) => { order = null; if (!building) SaveColumnState(); };
            List.Resize += (s, e) =>
            {
                if (ViewMode == 7 && List.Columns.Count > 0) { building = true; try { List.Columns[0].Width = ContentColW(); } finally { building = false; } }
                else if (List.View == View.List) ApplyViewMetrics();
            };
            List.MouseMove += OnMouseMoveList;
            List.MouseLeave += (s, e) => SetHover(-1);
            List.MouseDown += OnMouseDownList;
            List.GotFocus += (s, e) => { if (Activated2 != null) Activated2(this, EventArgs.Empty); };
            List.ContextAt += OnContext;
            List.CtrlZoom += (delta) => ZoomBy(delta);
            List.DragEnter += (s, e) => { e.Effect = DragDropEffects.None; };
            List.DragOver += OnDragOver;
            List.DragLeave += (s, e) => SetDrop(-1);
            List.DragDrop += OnDragDrop;
            List.HandleCreated += (s, e) => { ThemeNative(); ApplyViewMetrics(); ApplyPending(); };

            refreshTimer = new System.Windows.Forms.Timer { Interval = 300 };
            refreshTimer.Tick += (s, e) =>
            {
                refreshTimer.Stop();
                if (renaming != null || dragging) { refreshTimer.Start(); return; }
                Refresh2();
            };
            Thumbs.Ready += OnThumbReady;
            selTimer = new System.Windows.Forms.Timer { Interval = 40 };
            selTimer.Tick += (s, e) => { selTimer.Stop(); selPending = false; if (SelectionChanged2 != null) SelectionChanged2(this, EventArgs.Empty); };
        }

        void QueueSelection() { if (!selPending) { selPending = true; selTimer.Start(); } }

        void ThemeNative()
        {
            try
            {
                Native.SetWindowTheme(List.Handle, Theme.Dark ? "DarkMode_Explorer" : "Explorer", null);
                IntPtr hh = Native.SendMessage(List.Handle, Native.LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
                if (hh != IntPtr.Zero) Native.SetWindowTheme(hh, Theme.Dark ? "DarkMode_ItemsView" : "ItemsView", null);
                List.HookHeader();
            }
            catch { }
        }

        public void SaveColumns() { SaveColumnState(); }

        // Pencere başka DPI'lı monitöre taşındı: ölçeğe bağlı liste ölçülerini yeniden kur.
        public void OnScaleChanged()
        {
            groupFont = null;
            if (List.IsHandleCreated)
            {
                List.BeginUpdate();
                try { ApplyRowHeight(); BuildColumns(); ApplyViewMetrics(); }
                finally { List.EndUpdate(); }
                ThemeNative();
            }
            List.Invalidate(true);
        }

        public void ApplyTheme()
        {
            BackColor = Theme.Bg;
            List.BackColor = Theme.Bg; List.ForeColor = Theme.Text;
            ApplyRowHeight();
            if (List.IsHandleCreated) ThemeNative();
            if (renameBox != null) { renameBox.BackColor = Theme.Field; renameBox.ForeColor = Theme.Text; }
            List.Invalidate();
        }

        static int TextAreaH { get { return 4 * Theme.UI.Height + Theme.S(2); } }
        static int GridPad { get { return Theme.S(20) + 3 * Theme.UI.Height; } }
        static int XlPx() { return Math.Min(Theme.S(176), 256 - GridPad); }

        // Metni genişliğe göre en fazla maxH yüksekliğe sığacak şekilde keser (sonuna … ekler)
        static string FitText(string s, int w, int maxH, TextFormatFlags fl)
        {
            var sz = new Size(Math.Max(10, w), int.MaxValue);
            if (TextRenderer.MeasureText(s, Theme.UI, sz, fl).Height <= maxH) return s;
            int lo = 0, hi = s.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (TextRenderer.MeasureText(s.Substring(0, mid) + "…", Theme.UI, sz, fl).Height <= maxH) lo = mid; else hi = mid - 1;
            }
            return s.Substring(0, lo) + "…";
        }
        int DefaultZoom()
        {
            return ViewMode == 3 ? 176 : ViewMode == 4 ? 96 : ViewMode == 6 ? 44 : ViewMode == 2 ? 48 : 32;
        }

        // Ctrl+tekerlek: simge boyutu. Yukarı büyütür, aşağı küçültür. Boyut klasöre kaydedilir.
        int wheelAcc;
        void ZoomBy(int delta)
        {
            int mode = ViewMode;
            if (mode == 0 || mode == 1 || mode == 7) return; // Ayrıntılar, Liste ve İçerik'te boyut değişmez
            // Hassas tekerlekler küçük adımlar gönderir; biriktirip 120'ye ulaşınca tek adım uygula.
            wheelAcc = Math.Max(-240, Math.Min(240, wheelAcc + delta));
            if (wheelAcc >= 120) { delta = 120; wheelAcc = 0; }
            else if (wheelAcc <= -120) { delta = -120; wheelAcc = 0; }
            else return;
            int from = ZoomPx > 0 ? ZoomPx : DefaultZoom();
            int to = (int)Math.Round(from * (delta > 0 ? 1.20 : 0.85));
            if (to < 16) to = 16; else if (to > 256) to = 256;
            if (to == from) { wheelAcc = 0; return; }
            int focus = -1;
            if (List.IsHandleCreated && Started)
            {
                try { focus = List.FocusedItem != null ? List.FocusedItem.Index : -1; } catch { focus = -1; }
                if (focus < 0 && List.SelectedIndices.Count > 0) focus = List.SelectedIndices[0];
            }
            ZoomPx = to;
            Settings.SetFolderZoom(CurrentFull, ZoomPx);
            Settings.Save();
            int nm = mode;
            if (mode == 2 || mode == 3 || mode == 4) nm = 2; // simge görünümleri aynı ailede kalır
            SetViewMode(nm, true, true);
            if (focus >= 0 && focus < view.Count)
            {
                try { List.EnsureVisible(focus); } catch { }
            }
        }

        int CurrentPx()
        {
            if (ZoomPx > 0) return Math.Max(1, (int)Math.Round(ZoomPx * Theme.Scale));
            return IconPxFor(ViewMode);
        }

        static int IconPxFor(int mode) { return mode == 3 ? XlPx() : mode == 4 ? Theme.S(96) : Theme.S(48); }

        // Kutucuk ölçüleri: hem listenin LargeImageList boyutu hem çizim bunu kullanır.
        // ZoomPx 96 DPI'da px; tamamı Theme.S ile ölçeklenir. Varsayılan (ZoomPx == 0) eski ölçüler: hücre 250x66, simge 48.
        int TileIconPx()
        {
            if (ZoomPx > 0) return Theme.S(ZoomPx);
            return Theme.S(48);
        }
        int TileCellH(bool drive)
        {
            if (ZoomPx > 0) return Theme.S(ZoomPx + 44);
            return Theme.S(78);
        }
        int TileCellW()
        {
            if (ZoomPx > 0) return Theme.S(ZoomPx + 150);
            return Theme.S(250);
        }

        bool ApplyRowHeight()
        {
            bool changed = false;
            int mode = ViewMode;
            int rh = mode == 7 ? Theme.S(60) : Theme.Win11 ? Theme.S(30) : Theme.S(24);
            var small = new Size(1, rh);
            if (List.SmallImageList == null || List.SmallImageList.ImageSize != small)
            {
                var old = List.SmallImageList;
                List.SmallImageList = new ImageList { ImageSize = small };
                if (old != null) old.Dispose();
                changed = true;
            }
            Size ls;
            if (mode == 6)
            {
                // Kutucuk hücresi: genişlik = Zoom + metin; yükseklik sabit 78 (disk barı sığsın diye).
                // LargeImageList.ImageSize en fazla 256x256 olabilir. %150 ölçekte hücre 375 px
                // olunca "ImageSize 256'dan büyük olamaz" hatası oluşuyor, SetViewMode yarıda
                // kalıyor ve görünüm Ayrıntılar'da kalıp kutucuk çizimi üst üste biniyordu.
                // Bu yüzden image list boyutunu 256'ya sıkıştır; gerçek hücre LVM_SETICONSPACING ile verilir.
                int zh = TileCellH(false);
                int zw = TileCellW();
                ls = new Size(Math.Min(256, Math.Max(Theme.S(180), zw)), Math.Min(256, Math.Max(Theme.S(66), zh)));
            }
            else
            {
                int px = CurrentPx();
                int w = mode == 3 ? px + Theme.S(24) : mode == 4 ? px + Theme.S(44) : px + Theme.S(60);
                ls = new Size(Math.Min(256, w), Math.Min(256, px + GridPad));
            }
            if (List.LargeImageList == null || List.LargeImageList.ImageSize != ls)
            {
                var oldL = List.LargeImageList;
                List.LargeImageList = new ImageList { ImageSize = ls };
                if (oldL != null) oldL.Dispose();
                changed = true;
            }
            return changed;
        }

        public void SetMark(bool split, bool active)
        {
            Padding = new Padding(0, split ? Theme.S(2) : 0, 0, 0);
            markActive = split && active;
            Invalidate();
        }

        // Etkin panel cizgisi yalnizca ustteki seride cizilir. Arka plan vurgu rengi yapilirsa liste
        // henuz boyanmadan tum panel o renkte gorunup titriyordu.
        bool markActive;
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (markActive) using (var b = new SolidBrush(Theme.AccentText)) e.Graphics.FillRectangle(b, 0, 0, Width, Padding.Top);
        }

        // ------------------------------------------------------------ sütunlar
        int ContentColW() { return Math.Max(Theme.S(200), List.ClientSize.Width - Theme.VScroll - Theme.S(4)); }

        // Liste/Kucuk simgeler gorunumunde sutun genisligi: pencere daralirsa sutunlar daralir, genisler de genisler.
        // Eski sabit 260px, dar pencerede adlari kesiyordu. Mode 5 (kucuk simgeler) daha dar sutun kullanir.
        int ListColW()
        {
            int avail = List.ClientSize.Width - Theme.VScroll;
            if (avail <= 0) return Theme.S(ViewMode == 5 ? 200 : 260);
            int cols = Math.Max(1, avail / Theme.S(ViewMode == 5 ? 200 : 260));
            return Math.Max(Theme.S(120), avail / cols);
        }

        public void BuildColumns()
        {
            building = true; order = null;
            ColumnGuard.ByUser = false;
            List.BeginUpdate();
            List.Columns.Clear();
            foreach (var c in Settings.Columns)
            {
                if (!c.Visible) continue;
                if (ViewMode == 7 && c.Id != 0) continue;
                List.Columns.Add(new ColumnHeader { Text = ColName(c.Id), Width = (ViewMode == 7 && c.Id == 0) ? ContentColW() : Theme.S(c.Width), Tag = c.Id, TextAlign = c.Id == 3 ? HorizontalAlignment.Right : HorizontalAlignment.Left });
            }
            List.EndUpdate();
            building = false;
        }

        void SaveColumnState()
        {
            if (building || IsDisposed || ViewMode == 7) return;
            // Yalnızca kullanıcının yaptığı değişiklik kaydedilir (başlıkta tıklama/sürükleme veya Ctrl+artı).
            if (!ColumnGuard.ByUser && (Control.ModifierKeys & Keys.Control) == 0) return;
            var vis = List.Columns.Cast<ColumnHeader>().OrderBy(c => c.DisplayIndex).ToList();
            var nl = new List<ColState>();
            foreach (var h in vis) nl.Add(new ColState { Id = (int)h.Tag, Width = Math.Max(40, (int)Math.Round(h.Width / (Host != null ? Host.UiScale : Theme.Scale))), Visible = true });
            foreach (var c in Settings.Columns) if (!c.Visible) nl.Add(c);
            Settings.Columns = nl;
            Settings.Save();
        }

        ColumnHeader[] Order()
        {
            if (order == null) order = List.Columns.Cast<ColumnHeader>().OrderBy(c => c.DisplayIndex).ToArray();
            return order;
        }

        int lastMode = -1;

        // Bu panelin görünümü: önce bu panelde seçilen, yoksa o klasörün kayıtlı görünümü, yoksa varsayılan
        public int EffectiveView()
        {
            if (ViewMode >= 0) return ViewMode;
            return Settings.GetFolderView(CurrentFull, Settings.ViewMode);
        }

        public void SetViewMode(int mode) { SetViewMode(mode, true); }

        public void SetViewMode(int mode, bool forcePaint) { SetViewMode(mode, forcePaint, false); }

        public void SetViewMode(int mode, bool forcePaint, bool keepZoom)
        {
            int prev = ViewMode;
            ViewMode = mode;
            // keepZoom=false (menü geçişi): kayıtlı ZoomPx uygulanmaz. 2/3/4 her biri kendi hazır boyunu alır
            // (IconPxFor). Aksi hâlde Ctrl+tekerlek boyu (ör. 80) Büyük/Çok büyük seçimini de aynı boyda gösteriyordu.
            // keepZoom=true: ZoomPx çağıran tarafından kurulmuştur (ZoomBy: yeni değer; EndLoad: klasörün kayıtlı değeri).
            if (!keepZoom)
            {
                if (mode == 6) ZoomPx = Settings.GetFolderZoom(CurrentFull);
                else ZoomPx = 0;
            }
            Settings.SetFolderView(CurrentFull, mode);
            // Tüm değişim bitene kadar pencereyi kilitle: eski görünüm / ara görünüm ekrana yansımaz.
            // ListView.View değiştirince WM_PAINT hemen gelebilir; BeginUpdate bunu her zaman
            // engellemez (aynı türden görünüme geçerken veya ayar pencereye uygulanırken boyar).
            bool locked = false;
            try { locked = List.IsHandleCreated && Native.LockWindowUpdate(List.Handle); }
            catch { locked = false; }
            List.BeginUpdate();
            try
            {
                ApplyRowHeight();
                View target = (mode == 1 || mode == 5) ? View.List : (mode == 2 || mode == 3 || mode == 4 || mode == 6) ? View.LargeIcon : View.Details;
                // Aynı görünüm türünde Liste/Ayrıntılar gibi ara görünüme geçme (eski görüntü sorunu).
                // Pencere zaten kilitliyken listeyi boşaltıp geri yüklemek gerekmez; yalnızca ölçüleri uygula.
                List.View = target; // aynı değer olsa da her geçişte açıkça uygula (görünüm sapmasın)
                List.HeaderStyle = mode == 7 ? ColumnHeaderStyle.None : ColumnHeaderStyle.Clickable;
                bool rebuiltCols = (mode == 7 || prev == 7 || lastMode == 7);
                if (rebuiltCols) BuildColumns();
                lastMode = mode;
                ApplyViewMetrics();
                // Tema ancak sütunlar yeniden kurulduğunda ya da görünüm ailesi değiştiğinde yenilenir.
                // Her geçişte ThemeNative + BeginInvoke ikinci kez çağırmak boyamayı geciktiriyordu.
                bool familyChanged = prev < 0 || ((prev == 1 || prev == 5) != (mode == 1 || mode == 5)) || (((prev == 2 || prev == 3 || prev == 4 || prev == 6)) != ((mode == 2 || mode == 3 || mode == 4 || mode == 6)));
                if (List.IsHandleCreated && (familyChanged || rebuiltCols)) ThemeNative();
                if (Started && !inApply) ApplyView(SelectedNames(), TopIndex());
            }
            catch { }
            finally
            {
                List.EndUpdate();
                if (locked) { try { Native.LockWindowUpdate(IntPtr.Zero); } catch { } }
            }
            // forcePaint=false ise boyama yapma: çağıran (örn. EndLoad) sonunda tek seferde boyayacak.
            // forcePaint=true ise önce arka planı kendi rengiyle sil, sonra tek seferde boya:
            // eski görünümün resmi kalmasın. (Eski kod yalnızca Invalidate+Update yapıyordu.)
            if (forcePaint) { List.WipeNext = true; List.Invalidate(true); List.Update(); }
            else List.Invalidate();
        }

        void ApplyViewMetrics()
        {
            if (!List.IsHandleCreated) return;
            int mode = ViewMode;
            if (List.View == View.LargeIcon)
            {
                if (mode == 6)
                {
                    var cell = new Size(Math.Max(Theme.S(180), TileCellW()), Math.Max(Theme.S(66), TileCellH(false)));
                    // Spacing = hucre boyutu. Kutucuklarda hucresel konumlandirmayi belirleyen tek mesaj budur.
                    // (LVM_SETITEMSIZE diye bir mesaj yok; 0x1029 = LVM_GETORIGIN'dir ve lParam'i POINT* olarak
                    // yazar; sayi gonderilince erisim ihlali/crash olur. Bu yuzden gonderilmez.)
                    Native.SendMessage(List.Handle, Native.LVM_SETICONSPACING, IntPtr.Zero, (IntPtr)((cell.Height << 16) | (cell.Width & 0xFFFF)));
                    return;
                }
                var sz = List.LargeImageList.ImageSize;
                int cx = sz.Width + Theme.S(12), cy = sz.Height + Theme.S(mode == 6 ? 2 : 44);
                Native.SendMessage(List.Handle, Native.LVM_SETICONSPACING, IntPtr.Zero, (IntPtr)((cy << 16) | (cx & 0xFFFF)));
            }
            else if (List.View == View.SmallIcon)
            {
                int cy = List.SmallImageList.ImageSize.Height;
                Native.SendMessage(List.Handle, Native.LVM_SETICONSPACING, IntPtr.Zero, (IntPtr)((cy << 16) | (Theme.S(240) & 0xFFFF)));
            }
            else if (List.View == View.List) Native.SendMessage(List.Handle, Native.LVM_SETCOLUMNWIDTH, IntPtr.Zero, (IntPtr)ListColW());
        }

        // ------------------------------------------------------------ gezinme
        public bool CanBack { get { return back.Count > 0; } }
        public bool CanFwd { get { return fwd.Count > 0; } }
        public bool InArchive { get { return Arc != null; } }
        public bool IsThisPc { get { return CurrentFull.Length == 0; } }

        static string Normalize(string t)
        {
            if (t == null) return "";
            t = t.Trim().Trim('"');
            if (t == Theme.L("Bu bilgisayar", "This PC")) return "";
            if (t.Length == 2 && t[1] == ':') t += "\\";
            if (t.Length > 3) t = t.TrimEnd('\\');
            return t;
        }

        public void Navigate(string target, string select = null)
        {
            BeginLoad(Normalize(target), select, true, false, null);
        }

        public void Back() { if (back.Count == 0) return; string t = back.Pop(); fwd.Push(CurrentFull); BeginLoad(t, null, false, false, null); }
        public void Forward() { if (fwd.Count == 0) return; string t = fwd.Pop(); back.Push(CurrentFull); BeginLoad(t, null, false, false, null); }

        public void Up()
        {
            if (CurrentFull.Length == 0) return;
            string parent, leaf;
            if (Arc != null)
            {
                int i = ArcInner.LastIndexOf('/');
                leaf = i >= 0 ? ArcInner.Substring(i + 1) : (ArcInner.Length > 0 ? ArcInner : Path.GetFileName(Arc.FilePath));
                if (ArcInner.Length > 0) parent = Arc.FilePath + (i >= 0 ? "\\" + ArcInner.Substring(0, i).Replace('/', '\\') : "");
                else parent = Path.GetDirectoryName(Arc.FilePath) ?? "";
            }
            else
            {
                string p = CurrentFull.TrimEnd('\\');
                leaf = Path.GetFileName(p);
                if (string.IsNullOrEmpty(leaf)) leaf = CurrentFull.TrimEnd('\\');
                parent = Path.GetDirectoryName(p) ?? "";
            }
            BeginLoad(parent, leaf, true, false, null);
        }

        public void Refresh2() { if (Started) BeginLoad(CurrentFull, null, false, true, Arc != null ? Arc.Password : null); }

        public void Reload(string select, Action after)
        {
            afterLoad = after;
            BeginLoad(CurrentFull, select, false, true, Arc != null ? Arc.Password : null);
        }

        static bool IsFixedLocal(string path)
        {
            try
            {
                string root = Path.GetPathRoot(path);
                if (string.IsNullOrEmpty(root) || root.StartsWith("\\\\")) return false;
                var d = DriveCache.Snapshot().FirstOrDefault(x => string.Equals(x.Root, root, StringComparison.OrdinalIgnoreCase));
                return d != null && d.Type == DriveType.Fixed;
            }
            catch { return false; }
        }

        LoadResult DoLoad(string target, ArchiveHandle reuse, string pw, bool hidden, bool sys)
        {
            var r = new LoadResult { Full = target };
            try
            {
                if (target.Length == 0) { r.Items = Lister.Drives(); return r; }
                if (Directory.Exists(target)) { r.Items = Lister.List(target, hidden, sys); return r; }
                string arc, inner;
                if (Archives.Resolve(target, out arc, out inner))
                {
                    ArchiveHandle h = reuse; bool mine = false;
                    try
                    {
                        if (h == null || !string.Equals(h.FilePath, arc, StringComparison.OrdinalIgnoreCase)) { h = ArchiveHandle.Open(arc, pw); mine = true; }
                    }
                    catch (Exception ex) { r.Err = ex; r.NeedPw = ArchiveHandle.IsPasswordError(ex); return r; }
                    var ch = h.Children(inner);
                    if (ch == null) { if (mine) h.Dispose(); throw new DirectoryNotFoundException(); }
                    r.Arc = h; r.Inner = inner; r.Items = ch;
                    r.Full = arc + (inner.Length > 0 ? "\\" + inner.Replace('/', '\\') : "");
                    return r;
                }
                if (File.Exists(target)) { r.OpenFile = target; return r; }
                throw new DirectoryNotFoundException();
            }
            catch (Exception ex) { r.Err = ex; }
            return r;
        }

        // Yeni klasore gecisten once eski klasoru ekrandan sil.
        // Silinmezse yukleme suresince onceki klasorun goruntusu ekranda kalir, sonra yeni klasor gelir.
        void ClearForNavigation()
        {
            if (!Started) return;
            clearedForLoad = true;
            view = new List<FileItem>();
            headerCount = 0;
            hover = -1;
            if (List.IsHandleCreated)
            {
                List.BeginUpdate();
                try { List.VirtualListSize = 0; List.SelectedIndices.Clear(); }
                finally { List.EndUpdate(); }
                List.Invalidate();
                List.Update();
            }
        }

        void BeginLoad(string target, string select, bool history, bool keep, string pw)
        {
            if (!keep) ClearForNavigation();
            int my = ++gen;
            var reuse = Arc;
            bool hidden = Settings.ShowHidden, sys = Settings.ShowSystem;
            if (target.Length == 0) DriveCache.Quick();
            bool sync = target.Length == 0 || (IsFixedLocal(target) && Directory.Exists(target));
            if (sync) { EndLoad(my, DoLoad(target, reuse, pw, hidden, sys), select, history, keep, target); return; }
            var t = new Thread(() =>
            {
                var r = DoLoad(target, reuse, pw, hidden, sys);
                try { BeginInvoke((Action)(() => EndLoad(my, r, select, history, keep, target))); }
                catch { if (r.Arc != null && r.Arc != reuse) r.Arc.Dispose(); }
            });
            t.IsBackground = true; t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        void EndLoad(int my, LoadResult r, string select, bool history, bool keep, string target)
        {
            if (my != gen || IsDisposed) { if (r.Arc != null && r.Arc != Arc) r.Arc.Dispose(); return; }
            if (r.OpenFile != null) { FileOps.OpenPath(r.OpenFile); return; }
            if (r.NeedPw)
            {
                string pw = Dialogs.Input(Host, Theme.L("Parola gerekli", "Password required"), Path.GetFileName(target.TrimEnd('\\')), "", true);
                if (pw != null) BeginLoad(target, select, history, keep, pw);
                return;
            }
            if (r.Err != null)
            {
                if (watcher != null && Arc == null && !Directory.Exists(CurrentFull)) { try { watcher.EnableRaisingEvents = false; watcher.Dispose(); } catch { } watcher = null; }
                if (keep && Started)
                {
                    string parent;
                    if (Arc != null) parent = null;
                    else
                    {
                        parent = Path.GetDirectoryName(CurrentFull.TrimEnd('\\'));
                        while (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                            parent = Path.GetDirectoryName(parent.TrimEnd('\\'));
                        if (parent == null) parent = "";
                    }
                    BeginLoad(parent ?? "", null, false, false, null);
                    return;
                }
                if (!Started && QuietFirst) { QuietFirst = false; BeginLoad("", null, false, false, null); return; }
                string msg = r.Err is UnauthorizedAccessException ? Theme.L("Bu klasöre erişim izniniz yok.", "You don't have permission to access this folder.")
                    : r.Err is DirectoryNotFoundException ? Theme.L("Yol bulunamadı: ", "Path not found: ") + target : r.Err.Message;
                Dialogs.Message(Host, Theme.L("Açılamadı", "Cannot open"), msg);
                if (!Started) BeginLoad("", null, false, false, null);
                else if (clearedForLoad)
                {
                    clearedForLoad = false;
                    string safe = CurrentFull;
                    if (Arc == null)
                        while (!string.IsNullOrEmpty(safe) && !Directory.Exists(safe))
                            safe = Path.GetDirectoryName(safe.TrimEnd('\\')) ?? "";
                    BeginLoad(safe, null, false, true, Arc != null ? Arc.Password : null);
                }
                return;
            }
            HashSet<string> names = keep ? SelectedNames() : null;
            int top = keep ? TopIndex() : 0;
            if (history && Started && !string.Equals(r.Full, CurrentFull, StringComparison.OrdinalIgnoreCase)) { back.Push(CurrentFull); fwd.Clear(); }
            if (Arc != null && Arc != r.Arc) Arc.Dispose();
            bool pathChanged = !string.Equals(r.Full, CurrentFull, StringComparison.OrdinalIgnoreCase) || !Started;
            // önceki klasörün görünümü zaten ViewMode'da ve SetFolderView ile kayıtlı; yeni klasöre geçince o klasörün kayıtlı görünümüne dön
            Arc = r.Arc; ArcInner = r.Inner; CurrentFull = r.Full; all = r.Items;
            Started = true;
            int wantPending = -1;
            if (pathChanged)
            {
                Filter = ""; hover = -1;
                ZoomPx = Settings.GetFolderZoom(CurrentFull);
                wantPending = Settings.GetFolderView(CurrentFull, Settings.ViewMode);
            }
            if (select != null) names = new HashSet<string> { select };
            SetupWatcher();
            // Tüm değişim bitene kadar boyamayı durdur: önce görünümü değiştir, listeyi yenile,
            // sonra tek seferde boya. Böylece önceki klasörün görüntüsü hiç görünmez.
            bool lockedLoad = false;
            try { lockedLoad = !keep && List.IsHandleCreated && Native.LockWindowUpdate(List.Handle); } // yenilemede kilitleme yok: pencere göz kırpıyordu
            catch { lockedLoad = false; }
            try
            {
                if (wantPending >= 0 && wantPending != ViewMode) SetViewMode(wantPending, false, true);
                ApplyView(names, top);
            }
            finally { if (lockedLoad) { try { Native.LockWindowUpdate(IntPtr.Zero); } catch { } } }
            clearedForLoad = false;
            if (List.IsHandleCreated) { List.Invalidate(true); List.Update(); }
            StartBackground();
            if (pathChanged && PathChanged != null) PathChanged(this, EventArgs.Empty);
            else if (Host != null) Host.UpdateStatus();
            var a = afterLoad; afterLoad = null;
            if (a != null) a();
        }

        // ------------------------------------------------------------ liste
        public void SetFilter(string f) { Filter = f ?? ""; ApplyView(SelectedNames(), 0); }
        public void Resort() { ApplyView(SelectedNames(), TopIndex()); }

        void ApplyView(HashSet<string> select, int top)
        {
            inApply = true;
            try { ApplyViewCore(select, top); }
            finally { inApply = false; }
        }

        void ApplyViewCore(HashSet<string> select, int top)
        {
            List<FileItem> v;
            if (Filter.Length == 0) v = new List<FileItem>(all);
            else { var ci = CultureInfo.CurrentCulture.CompareInfo; v = all.Where(i => ci.IndexOf(i.Name, Filter, CompareOptions.IgnoreCase) >= 0).ToList(); }
            v.Sort(Compare);
            headerCount = 0;
            if (Settings.GroupBy != 0 && (ViewMode == 0 || ViewMode == 7) && CurrentFull.Length > 0) v = Group(v);
            view = v;
            if (List.IsHandleCreated) { List.BeginUpdate(); List.SelectedIndices.Clear(); }
            List.VirtualListSize = view.Count;
            var idx = new List<int>();
            if (select != null && select.Count > 0)
                for (int i = 0; i < view.Count; i++)
                    if (view[i].Kind != 3 && select.Contains(view[i].Name)) idx.Add(i);
            pendingSel = idx; pendingTop = top;
            // Güvenlik ağı: görünüm modu ile liste görünümü saparsa (ör. önceki bir hata nedeniyle)
            // kutucuk modunda görünümü yeniden LargeIcon yap ve ölçüleri uygula.
            if (IsHandleCreated && List.IsHandleCreated && ViewMode == 6 && List.View != View.LargeIcon)
            {
                List.View = View.LargeIcon;
                ApplyViewMetrics();
            }
            if (List.IsHandleCreated) { ApplyPending(); List.EndUpdate(); List.Invalidate(); }
            if (SelectionChanged2 != null) SelectionChanged2(this, EventArgs.Empty);
        }

        // ------------------------------------------------------------ gruplandırma
        class GroupInfo { public int Order; public string Title; public List<FileItem> Items = new List<FileItem>(); }

        static readonly string[] SizeTr = { "Belirtilmemiş", "Boş", "Çok küçük (0 – 10 KB)", "Küçük (10 – 100 KB)", "Orta (100 KB – 1 MB)", "Büyük (1 – 16 MB)", "Çok büyük (16 – 128 MB)", "Devasa (128 MB üzeri)" };
        static readonly string[] SizeEn = { "Unspecified", "Empty", "Tiny (0 – 10 KB)", "Small (10 – 100 KB)", "Medium (100 KB – 1 MB)", "Large (1 – 16 MB)", "Huge (16 – 128 MB)", "Gigantic (over 128 MB)" };
        static readonly string[] DateTr = { "Bugün", "Dün", "Bu hafta (daha önce)", "Geçen hafta", "Bu ay (daha önce)", "Geçen ay", "Bu yıl (daha önce)", "Uzun zaman önce", "Belirtilmemiş" };
        static readonly string[] DateEn = { "Today", "Yesterday", "Earlier this week", "Last week", "Earlier this month", "Last month", "Earlier this year", "A long time ago", "Unspecified" };

        static int SizeBucket(FileItem it)
        {
            if (it.IsDir || it.Size < 0) return 0;
            long s = it.Size;
            if (s == 0) return 1;
            if (s <= 10L * 1024) return 2;
            if (s <= 100L * 1024) return 3;
            if (s <= 1024L * 1024) return 4;
            if (s <= 16L * 1024 * 1024) return 5;
            if (s <= 128L * 1024 * 1024) return 6;
            return 7;
        }

        static int DateBucket(DateTime d)
        {
            if (d == DateTime.MinValue || d.Year < 1700) return 8;
            var today = DateTime.Today;
            if (d >= today) return 0;
            if (d >= today.AddDays(-1)) return 1;
            var wk = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            if (d >= wk) return 2;
            if (d >= wk.AddDays(-7)) return 3;
            var mo = new DateTime(today.Year, today.Month, 1);
            if (d >= mo) return 4;
            if (d >= mo.AddMonths(-1)) return 5;
            if (d >= new DateTime(today.Year, 1, 1)) return 6;
            return 7;
        }

        static string GroupKey(FileItem it, out int ord)
        {
            switch (Settings.GroupBy)
            {
                case 1:
                    {
                        char ch = it.Name.Length > 0 ? char.ToUpper(it.Name[0], CultureInfo.CurrentCulture) : '&';
                        if (char.IsLetter(ch)) { ord = 2 + ch; return ch.ToString(); }
                        if (char.IsDigit(ch)) { ord = 1; return "0 – 9"; }
                        ord = 0; return "&";
                    }
                case 2: ord = SizeBucket(it); return (Theme.Tr ? SizeTr : SizeEn)[ord];
                case 3: ord = 0; return ShellIcons.TypeFor(it);
                case 4: ord = DateBucket(it.Modified); return (Theme.Tr ? DateTr : DateEn)[ord];
                default: ord = DateBucket(it.Created); return (Theme.Tr ? DateTr : DateEn)[ord];
            }
        }

        List<FileItem> Group(List<FileItem> sorted)
        {
            var groups = new Dictionary<string, GroupInfo>();
            foreach (var it in sorted)
            {
                int ord; string title = GroupKey(it, out ord);
                string k = ord + "|" + title; GroupInfo gi;
                if (!groups.TryGetValue(k, out gi)) { gi = new GroupInfo { Order = ord, Title = title }; groups[k] = gi; }
                gi.Items.Add(it);
            }
            var gl = groups.Values.ToList();
            gl.Sort((a, b) => { int c = a.Order.CompareTo(b.Order); return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase); });
            if (Settings.GroupDesc) gl.Reverse();
            var res = new List<FileItem>();
            foreach (var gi in gl) { res.Add(new FileItem { Kind = 3, Name = gi.Title, Size = gi.Items.Count }); res.AddRange(gi.Items); headerCount++; }
            return res;
        }

        void SelectGroup(int header)
        {
            if (header < 0 || header >= view.Count) return;
            List.SelectedIndices.Clear();
            for (int j = header + 1; j < view.Count && view[j].Kind != 3; j++) SelectIndex(j);
        }

        void ApplyPending()
        {
            if (pendingSel == null) return;
            var idx = pendingSel; pendingSel = null;
            foreach (int i in idx) SelectIndex(i);
            try
            {
                if (idx.Count > 0) List.EnsureVisible(idx[0]);
                else if (pendingTop > 0 && pendingTop < view.Count && List.View == View.Details) List.TopItem = List.Items[pendingTop];
            }
            catch { }
        }

        int Compare(FileItem a, FileItem b)
        {
            if (a.Kind == 1 && b.Kind == 1) return string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase);
            if (a.IsDir != b.IsDir) return a.IsDir ? -1 : 1;
            int r = 0;
            switch (Settings.SortCol)
            {
                case 1: r = a.Modified.CompareTo(b.Modified); break;
                case 2: r = string.Compare(ShellIcons.TypeFor(a), ShellIcons.TypeFor(b), StringComparison.CurrentCultureIgnoreCase); break;
                case 3: r = a.Size.CompareTo(b.Size); break;
                case 4: r = a.Created.CompareTo(b.Created); break;
            }
            if (r == 0) { r = Native.StrCmpLogicalW(a.Name, b.Name); return Settings.SortCol == 0 && Settings.SortDesc ? -r : r; }
            return Settings.SortDesc ? -r : r;
        }

        public void SetSort(int id)
        {
            if (Settings.SortCol == id) Settings.SortDesc = !Settings.SortDesc;
            else { Settings.SortCol = id; Settings.SortDesc = false; }
            Settings.Save();
            Host.ResortAll();
        }

        public string DisplayName(FileItem it)
        {
            if (it.Kind == 1) return it.Label ?? it.Name;
            if (it.IsDir && it.Label != null) return it.Label;
            if (!Settings.ShowExt && !it.IsDir && it.Ext.Length > 0 && it.Name.Length > it.Ext.Length) return it.Name.Substring(0, it.Name.Length - it.Ext.Length);
            return it.Name;
        }

        public string ItemPath(FileItem it)
        {
            if (it.Kind == 2 && Arc != null) return Arc.FilePath + "\\" + it.ArcKey.Replace('/', '\\');
            return it.FullPath;
        }

        void OnRetrieve(object s, RetrieveVirtualItemEventArgs e)
        {
            var lvi = new ListViewItem(e.ItemIndex < view.Count ? DisplayName(view[e.ItemIndex]) : "");
            if (List.View == View.Details) for (int i = 1; i < List.Columns.Count; i++) lvi.SubItems.Add("");
            e.Item = lvi;
        }

        void OnSearch(object s, SearchForVirtualItemEventArgs e)
        {
            if (!e.IsTextSearch || view.Count == 0) return;
            int start = Math.Max(0, e.StartIndex);
            for (int k = 0; k < view.Count; k++)
            {
                int i = (start + k) % view.Count;
                if (DisplayName(view[i]).StartsWith(e.Text, StringComparison.CurrentCultureIgnoreCase)) { e.Index = i; return; }
            }
        }

        // ------------------------------------------------------------ seçim yardımcıları
        bool IsSel(int i) { return ((long)Native.SendMessage(List.Handle, Native.LVM_GETITEMSTATE, (IntPtr)i, (IntPtr)2) & 2) != 0; }
        int FocusIndex() { return (int)(long)Native.SendMessage(List.Handle, 0x100C, (IntPtr)(-1), (IntPtr)1); }
        int TopIndex() { return List.IsHandleCreated ? (int)(long)Native.SendMessage(List.Handle, 0x1027, IntPtr.Zero, IntPtr.Zero) : 0; }

        void SelectIndex(int i)
        {
            var lv = new Native.LVITEM { stateMask = 3, state = 3 };
            Native.SendMessage(List.Handle, Native.LVM_SETITEMSTATE, (IntPtr)i, ref lv);
        }

        public void SelectAll()
        {
            var lv = new Native.LVITEM { stateMask = 2, state = 2 };
            Native.SendMessage(List.Handle, Native.LVM_SETITEMSTATE, (IntPtr)(-1), ref lv);
        }

        public HashSet<string> SelectedNames()
        {
            var h = new HashSet<string>();
            foreach (int i in List.SelectedIndices) if (i < view.Count && view[i].Kind != 3) h.Add(view[i].Name);
            return h;
        }

        public List<FileItem> SelectedItems()
        {
            var l = new List<FileItem>();
            foreach (int i in List.SelectedIndices) if (i < view.Count && view[i].Kind != 3) l.Add(view[i]);
            return l;
        }

        public List<string> SelectedPaths(bool includeDrives = false)
        {
            return SelectedItems().Where(i => i.Kind != 1 || includeDrives).Select(ItemPath).ToList();
        }

        public void GetStats(out int count, out int selCount, out long selSize)
        {
            count = view.Count - headerCount; selCount = 0; selSize = 0;
            foreach (int i in List.SelectedIndices) if (i < view.Count && view[i].Kind != 3) { selCount++; var it = view[i]; if (!it.IsDir && it.Size > 0) selSize += it.Size; }
        }

        public void FocusList() { List.Focus(); }

        // ------------------------------------------------------------ çizim
        int TotalColsWidth() { int w = 0; foreach (var c in Order()) w += c.Width; return w; }

        static bool IsSubtitle(FileItem it)
        {
            if (it.IsDir || it.Kind != 0) return false;
            switch ((it.Ext ?? "").ToLowerInvariant())
            {
                case ".srt": case ".ass": case ".ssa": case ".sub": case ".vtt": return true;
                default: return false;
            }
        }

        // Altyazı simgesi, eşleşen videonun küçük resim çerçevesiyle aynı boyut ve hizada çizilir.
        bool DrawSubtitle(Graphics g, FileItem sub, int x, int y, int px, bool dim)
        {
            var icon = ShellIcons.TrimmedFor(ShellIcons.IndexFor(sub));
            if (icon == null) return false;
            var size = new Size(1600, 900); // eşleşen video yoksa 16:9
            foreach (var v in view)
            {
                if (v.IsDir || !Thumbs.IsVideo(v) || string.IsNullOrEmpty(v.FullPath)) continue;
                string stem = System.IO.Path.GetFileNameWithoutExtension(v.FullPath) + ".";
                if (!System.IO.Path.GetFileName(sub.FullPath).StartsWith(stem, StringComparison.OrdinalIgnoreCase)) continue;
                var tb = Thumbs.Get(v, px);
                if (tb != null) size = tb.Size;
                break;
            }
            var r = Thumbs.FrameRect(size, x, y, px);
            DrawWidened(g, icon, r, dim);
            return true;
        }

        // Yazı esnemesin diye simge oranlı ölçeklenir; eksik genişlik yazının iki yanındaki boş sütunlardan uzatılır.
        static void DrawWidened(Graphics g, Bitmap icon, Rectangle r, bool dim)
        {
            float sc = Math.Min((float)r.Width / icon.Width, (float)r.Height / icon.Height);
            int w = Math.Max(1, (int)Math.Round(icon.Width * sc)), h = Math.Max(1, (int)Math.Round(icon.Height * sc));
            using (var scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (var sg = Graphics.FromImage(scaled))
                {
                    sg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    sg.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    sg.DrawImage(icon, new Rectangle(0, 0, w, h));
                }
                var oldI = g.InterpolationMode; var oldP = g.PixelOffsetMode;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                using (var ia = new System.Drawing.Imaging.ImageAttributes())
                {
                    ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = dim ? 0.5f : 1f });
                    int extra = r.Width - w, c1 = w * 12 / 100, c2 = w * 88 / 100;
                    int x = r.X, y = r.Y + (r.Height - h) / 2;
                    Action<int, int, int> part = (sx, sw, dw) =>
                    {
                        if (sw > 0 && dw > 0) g.DrawImage(scaled, new Rectangle(x, y, dw, h), sx, 0, sw, h, GraphicsUnit.Pixel, ia);
                        x += dw;
                    };
                    part(0, c1, c1);
                    part(c1, 1, extra / 2);
                    part(c1, c2 - c1, c2 - c1);
                    part(c2, 1, extra - extra / 2);
                    part(c2, w - c2, w - c2);
                }
                g.InterpolationMode = oldI; g.PixelOffsetMode = oldP;
            }
        }

        // Uygulamanın kendi simgesi; exe/kısayol ve özel simgeli klasörlerde dosyanın gerçek simgesi
        void DrawIcon(Graphics g, FileItem it, int x, int y, int px, bool dim)
        {
            // Küçük simgeler (mod 5) Liste görünümünü kullanır ve simge boyutu yaklaşık 18 px olur.
            // 30 px şartı burada küçük resmi engelliyordu. Bu görünümde şart aranmaz;
            // küçük resim hazır değilse kabuk simgesi çizilir (küçük boyda titreme görünmez).
            bool smallThumb = ViewMode == 5;
            if (Settings.Thumbnails && (px >= Theme.S(30) || smallThumb) && Thumbs.Wants(it))
            {
                var tb = Thumbs.Get(it, px);
                if (tb != null) { Thumbs.Draw(g, tb, x, y, px, dim, Theme.Win11, Thumbs.IsVideo(it)); return; }
                // Küçük resim henüz hazır değilse gerçek simgeyi çizme: önce simge, sonra küçük resim titremesi olur.
                // Görünüm değişirken (özellikle Ayrıntılardan simge görünümüne geçişte) önce boş çerçeve çizilir;
                // küçük resim hazır olunca Ready -> OnThumbReady ile yeniden çizilir.
                if (px >= Theme.S(30))
                {
                    var r = new Rectangle(x, y, px, px);
                    int rad = Theme.Win11 ? Math.Max(2, px / 16) : 0;
                    using (var gp = Theme.Round(r, rad))
                    using (var br = new SolidBrush(dim ? Theme.Bg : Theme.Surface))
                    {
                        g.FillPath(br, gp);
                        using (var pn = new Pen(Color.FromArgb(70, Theme.Border))) g.DrawPath(pn, gp);
                    }
                    return;
                }
            }
            if (Settings.Thumbnails && px >= Theme.S(40) && IsSubtitle(it) && DrawSubtitle(g, it, x, y, px, dim)) return;
            // Dosya simgeleri: rustyfiles Windows teması gibi gerçek kabuk simgesi (AppIcons çizimi kullanılmıyor)
            string picName = PicIcons.NameFor(it);
            if (picName != null && PicIcons.DrawName(g, picName, x, y, px, dim, Theme.Win11)) return; // renkli Windows tarzı set
            int icon = ShellIcons.IndexFor(it);
            if (px <= ShellIcons.SmallPx + 4) ShellIcons.Draw(g, icon, x + (px - ShellIcons.SmallPx) / 2, y + (px - ShellIcons.SmallPx) / 2, false, dim);
            else ShellIcons.DrawScaled(g, icon, x, y, px, dim);
        }

        System.Windows.Forms.Timer thumbTimer;
        void OnThumbReady()
        {
            if (IsDisposed) return;
            if (thumbTimer == null) { thumbTimer = new System.Windows.Forms.Timer { Interval = 250 }; thumbTimer.Tick += (s, e) => { thumbTimer.Stop(); if (!IsDisposed) List.Invalidate(); }; }
            if (!thumbTimer.Enabled) thumbTimer.Start();
        }

        Font groupFont;

        void DrawGroupHeader(Graphics g, Rectangle b, FileItem it)
        {
            if (groupFont == null) groupFont = Theme.PxFont(Theme.UI.FontFamily, 11f);
            int pad = Theme.S(12);
            string cnt = "  (" + it.Size + ")";
            int tw = TextRenderer.MeasureText(it.Name, groupFont, new Size(9999, 100), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            var tr = new Rectangle(b.X + pad, b.Y, tw + Theme.S(4), b.Height);
            TextRenderer.DrawText(g, it.Name, groupFont, tr, Theme.AccentText, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int cw = TextRenderer.MeasureText(cnt, Theme.UI, new Size(9999, 100), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            TextRenderer.DrawText(g, cnt, Theme.UI, new Rectangle(tr.Right, b.Y, cw + Theme.S(4), b.Height), Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int lx = tr.Right + cw + Theme.S(14), rx = List.ClientSize.Width - pad;
            if (rx > lx) using (var br = new SolidBrush(Theme.Border)) g.FillRectangle(br, lx, b.Y + b.Height / 2, rx - lx, 1);
        }

        string SizeText(FileItem it)
        {
            if (it.Kind == 1) return it.Total > 0 ? Fmt.Size(it.Free) + " " + Theme.L("boş", "free") + " / " + Fmt.Size(it.Total) : "";
            if (it.IsDir) return it.Size >= 0 ? Fmt.Size(it.Size) : "";
            return Fmt.Size(it.Size);
        }

        void OnDrawItem(object s, DrawListViewItemEventArgs e)
        {
            e.DrawDefault = false;
            int i = e.ItemIndex;
            if (i < 0 || i >= view.Count) return;
            var g = e.Graphics; var st = g.Save();
            try { g.SetClip(e.Bounds, System.Drawing.Drawing2D.CombineMode.Intersect); DrawItemBody(g, e.Bounds, view[i], i); }
            finally { g.Restore(st); }
        }

        void DrawItemBody(Graphics g, Rectangle b, FileItem it, int i)
        {
            if (it.Kind == 3) { DrawGroupHeader(g, b, it); return; }
            int mode = ViewMode;
            bool sel = IsSel(i), hot = i == hover || i == dropIdx;
            bool details = mode == 0, content = mode == 7, grid = mode == 2 || mode == 3 || mode == 4, tiles = mode == 6;
            int px = CurrentPx();
            Rectangle hl; int rad = 0;
            if (details) hl = new Rectangle(b.X, b.Y, Math.Max(1, TotalColsWidth()), b.Height);
            else if (content) hl = new Rectangle(b.X, b.Y, Math.Max(1, List.ClientSize.Width - b.X), b.Height);
            else if (grid) { hl = new Rectangle(b.X + 2, b.Y + 1, b.Width - 4, Math.Min(b.Height - 2, Theme.S(8) + px + Theme.S(4) + TextAreaH + Theme.S(2))); rad = Theme.R; }
            else if (tiles) {                 int selh = TileCellH(it.Kind == 1 && it.Total > 0);
                hl = new Rectangle(b.X + 2, b.Y + 1, b.Width - 4, selh); rad = Theme.R; }
            else hl = new Rectangle(b.X, b.Y, b.Width, b.Height);
            if (Theme.Win11 && !grid && !tiles) hl.Inflate(0, -1);
            Color fill = Color.Empty;
            if (i == dropIdx) fill = Theme.SelHover; else if (sel) fill = hot ? Theme.SelHover : Theme.Sel; else if (hot) fill = Theme.Hover;
            if (fill != Color.Empty) using (var br = new SolidBrush(fill)) Theme.FillRound(g, br, hl, rad);
            if (sel && !Theme.Win11) using (var pn = new Pen(Theme.SelBorder)) g.DrawRectangle(pn, hl.X, hl.Y, hl.Width - 1, hl.Height - 1);
            else if (!sel && List.Focused && i == FocusIndex()) using (var pn = new Pen(Theme.Border)) Theme.DrawRound(g, pn, hl, rad);

            string full = it.Kind == 0 ? it.FullPath : null;
            bool dim = it.IsHidden || (full != null && FileOps.CutPaths.Count > 0 && FileOps.CutPaths.Contains(full));
            Color nameC = dim ? Theme.Dim : Theme.Text;
            string name = DisplayName(it);

            if (grid)
            {
                int ix = b.X + (b.Width - px) / 2, iy = b.Y + Theme.S(8);
                DrawIcon(g, it, ix, iy, px, dim);
                var tr = new Rectangle(b.X + Theme.S(6), iy + px + Theme.S(4), b.Width - Theme.S(12), TextAreaH);
                // uzun adlar (boşluksuz olanlar dahil) karakter düzeyinde satırlara bölünür; en fazla 4 satır
                var tf = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.Top | TextFormatFlags.NoPadding;
                string shown = FitText(name, tr.Width, tr.Height, tf);
                TextRenderer.DrawText(g, shown, Theme.UI, tr, nameC, tf);
                return;
            }
            if (tiles)
            {
                bool drive = it.Kind == 1 && it.Total > 0;
                int thl = TileCellH(drive);
                int ip = TileIconPx(), ix = b.X + Theme.S(10), iy = b.Y + (thl - ip) / 2;
                DrawIcon(g, it, ix, iy, ip, dim);
                int tx = ix + ip + Theme.S(10), tw = Math.Max(10, hl.Right - tx - Theme.S(6));
                if (!drive)
                {
                    int lh = Theme.S(18);
                    int y0 = b.Y + (thl - lh * 3) / 2;
                    Theme.DrawText(g, name, new Rectangle(tx, y0, tw, lh), nameC, 0);
                    Theme.DrawText(g, ShellIcons.TypeFor(it), new Rectangle(tx, y0 + lh, tw, lh), Theme.Dim, 0);
                    Theme.DrawText(g, SizeText(it), new Rectangle(tx, y0 + 2 * lh, tw, lh), Theme.Dim, 0);
                    return;
                }
                // Disk: ad + doluluk cubugu (hizli erisimdekilerle ayni) + bos/toplam. Dolu oran = 1 - bos/toplam.
                int lh2 = Theme.S(16);
                int dy = b.Y + (thl - (lh2 * 2 + Theme.S(10))) / 2;
                Theme.DrawText(g, name, new Rectangle(tx, dy, tw, lh2), nameC, 0);
                double used = 1.0 - (double)it.Free / it.Total;
                if (used < 0) used = 0; else if (used > 1) used = 1;
                var br = new Rectangle(tx, dy + lh2 + Theme.S(2), Math.Max(10, tw - Theme.S(6)), Theme.S(8));
                using (var br2 = new SolidBrush(Theme.Border)) Theme.FillRound(g, br2, br, Theme.Win11 ? Theme.S(3) : 0);
                int w = (int)(br.Width * used);
                if (w > 0) using (var br3 = new SolidBrush(Theme.UsageColor(used))) Theme.FillRound(g, br3, new Rectangle(br.X, br.Y, w, br.Height), Theme.Win11 ? Theme.S(3) : 0);
                TextRenderer.DrawText(g, SizeText(it), Theme.UISmall, new Rectangle(tx, br.Bottom + Theme.S(2), tw, lh2), Theme.Dim, Theme.TF);
                return;
            }
            if (content)
            {
                int ip = Theme.S(36), ix = b.X + Theme.S(14), iy = b.Y + (b.Height - ip) / 2;
                DrawIcon(g, it, ix, iy, ip, dim);
                int tx = ix + ip + Theme.S(14), tw = Math.Max(10, hl.Right - tx - Theme.S(10));
                Theme.DrawText(g, name, new Rectangle(tx, b.Y + Theme.S(8), tw, Theme.S(22)), nameC, 0);
                var parts = new List<string>();
                if (it.Kind == 1) { parts.Add(ShellIcons.TypeFor(it)); parts.Add(SizeText(it)); }
                else { if (it.Modified != DateTime.MinValue) parts.Add(Fmt.Date(it.Modified)); parts.Add(ShellIcons.TypeFor(it)); string sz = SizeText(it); if (sz.Length > 0) parts.Add(sz); }
                Theme.DrawText(g, string.Join("   •   ", parts.ToArray()), new Rectangle(tx, b.Y + Theme.S(31), tw, Theme.S(20)), Theme.Dim, 0);
                return;
            }
            if (!details)
            {
                int sp = ShellIcons.SmallPx + Theme.S(2);
                DrawIcon(g, it, b.X + Theme.S(8), b.Y + (b.Height - sp) / 2, sp, dim);
                var tr = new Rectangle(b.X + Theme.S(8) + sp + Theme.S(6), b.Y, b.Width - sp - Theme.S(20), b.Height);
                Theme.DrawText(g, name, tr, nameC, 0);
                return;
            }
            int x = b.X;
            foreach (var col in Order())
            {
                int id = (int)col.Tag; int w = col.Width;
                var cell = new Rectangle(x, b.Y, w, b.Height);
                x += w;
                if (id == 0)
                {
                    int sp = ShellIcons.SmallPx + Theme.S(2);
                    DrawIcon(g, it, cell.X + Theme.S(10), cell.Y + (cell.Height - sp) / 2, sp, dim);
                    var tr = new Rectangle(cell.X + Theme.S(10) + sp + Theme.S(7), cell.Y, Math.Max(0, w - sp - Theme.S(24)), cell.Height);
                    Theme.DrawText(g, name, tr, nameC, 0);
                    continue;
                }
                string text = "";
                switch (id)
                {
                    case 1: text = it.Kind == 1 ? "" : Fmt.Date(it.Modified); break;
                    case 2: text = ShellIcons.TypeFor(it); break;
                    case 3: text = SizeText(it); break;
                    case 4: text = Fmt.Date(it.Created); break;
                }
                var cr = new Rectangle(cell.X + Theme.S(8), cell.Y, Math.Max(0, w - Theme.S(16)), cell.Height);
                Theme.DrawText(g, text, cr, Theme.Dim, id == 3 ? TextFormatFlags.Right : 0);
            }
        }

        void OnDrawHeader(object s, DrawListViewColumnHeaderEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, e.Bounds);
            int id = (int)e.Header.Tag;
            bool sorted = id == Settings.SortCol;
            var tr = new Rectangle(e.Bounds.X + Theme.S(8), e.Bounds.Y, e.Bounds.Width - Theme.S(16), e.Bounds.Height);
            Theme.DrawText(g, e.Header.Text, tr, sorted ? Theme.Text : Theme.Dim, id == 3 ? TextFormatFlags.Right : 0);
            if (sorted)
            {
                var ar = new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width, Theme.S(11));
                Theme.DrawGlyph(g, Settings.SortDesc ? "\uE70D" : "\uE70E", ar, Theme.Dim, Theme.GlyphSmall);
            }
            if (e.Header.DisplayIndex < List.Columns.Count - 1)
                using (var pn = new Pen(Theme.Border)) g.DrawLine(pn, e.Bounds.Right - 1, e.Bounds.Y + Theme.S(6), e.Bounds.Right - 1, e.Bounds.Bottom - Theme.S(6));
        }

        // ------------------------------------------------------------ fare
        void SetHover(int i)
        {
            if (i == hover) return;
            int old = hover; hover = i;
            try { if (old >= 0 && old < view.Count) List.RedrawItems(old, old, false); if (i >= 0 && i < view.Count) List.RedrawItems(i, i, false); } catch { }
        }

        void SetDrop(int i)
        {
            if (i == dropIdx) return;
            int old = dropIdx; dropIdx = i;
            try { if (old >= 0 && old < view.Count) List.RedrawItems(old, old, false); if (i >= 0 && i < view.Count) List.RedrawItems(i, i, false); } catch { }
        }

        void OnMouseMoveList(object s, MouseEventArgs e)
        {
            var it = List.GetItemAt(e.X, e.Y);
            SetHover(it != null && it.Index < view.Count && view[it.Index].Kind != 3 ? it.Index : -1);
        }

        void OnMouseDownList(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var h = List.GetItemAt(e.X, e.Y);
                if (h != null && h.Index < view.Count && view[h.Index].Kind == 3) { int gi = h.Index; BeginInvoke((Action)(() => SelectGroup(gi))); }
            }
            if (e.Button == MouseButtons.Middle)
            {
                var it = List.GetItemAt(e.X, e.Y);
                if (it != null && it.Index < view.Count)
                {
                    var f = view[it.Index];
                    if (f.IsDir || f.Kind == 1 || f.IsArchive) Host.AddTab(ItemPath(f), null, false);
                }
            }
        }

        // ------------------------------------------------------------ açma
        public void OpenSelection(bool newTab)
        {
            var sel = SelectedItems();
            if (sel.Count == 0) return;
            if (sel.Count == 1)
            {
                var it = sel[0];
                if (it.IsDir || it.Kind == 1 || it.IsArchive)
                {
                    string p = ItemPath(it);
                    if (newTab) Host.AddTab(p, null, false); else Navigate(p);
                    return;
                }
                if (it.Kind == 0 && it.Ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    string t = FileOps.ResolveLink(it.FullPath);
                    if (t != null && Directory.Exists(t)) { if (newTab) Host.AddTab(t, null, false); else Navigate(t); return; }
                }
            }
            if (Arc != null) { Host.OpenFromArchive(this, sel.Where(x => !x.IsDir).ToList()); return; }
            int n = 0;
            foreach (var it in sel) { if (it.IsDir) continue; FileOps.OpenPath(it.FullPath); if (++n >= 15) break; }
        }

        // ------------------------------------------------------------ yeniden adlandır
        Rectangle NameRect(int i)
        {
            var r = List.GetItemRect(i, ItemBoundsPortion.Entire);
            int mode = ViewMode;
            if (mode == 2 || mode == 3 || mode == 4) return new Rectangle(r.X + Theme.S(4), r.Y + Theme.S(8) + CurrentPx() + Theme.S(2), r.Width - Theme.S(8), Theme.S(24));
            if (mode == 6)
            {
                int ip2 = ZoomPx > 0 ? Theme.S(ZoomPx) : Theme.S(48);
                return new Rectangle(r.X + Theme.S(10) + ip2 + Theme.S(10), r.Y + Theme.S(8), Math.Max(Theme.S(120), r.Width - Theme.S(80)), Theme.S(22));
            }
            if (mode == 7) return new Rectangle(r.X + Theme.S(64), r.Y + Theme.S(6), Math.Max(Theme.S(160), List.ClientSize.Width - r.X - Theme.S(90)), Theme.S(24));
            int tx = r.X + Theme.S(10) + ShellIcons.SmallPx + Theme.S(4);
            int w = mode == 0 && List.Columns.Count > 0 ? List.Columns[0].Width - (tx - r.X) - Theme.S(4) : r.Width - (tx - r.X);
            return new Rectangle(tx, r.Y + 1, Math.Max(Theme.S(140), w), Math.Max(Theme.S(22), r.Height - 2));
        }

        public void BeginRename()
        {
            if (Arc != null || CurrentFull.Length == 0) return;
            int i = -1;
            if (List.SelectedIndices.Count > 0) { int f = FocusIndex(); i = (f >= 0 && IsSel(f)) ? f : List.SelectedIndices[0]; }
            if (i < 0 || i >= view.Count) return;
            var it = view[i];
            if (it.Kind != 0) return;
            List.EnsureVisible(i);
            if (renameBox == null)
            {
                renameBox = new TextBox { BorderStyle = BorderStyle.FixedSingle, Font = Theme.UI, Visible = false };
                renameBox.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; CommitRename(); }
                    else if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; renaming = null; renameBox.Visible = false; List.Focus(); }
                };
                renameBox.LostFocus += (s, e) => CommitRename();
                List.Controls.Add(renameBox);
            }
            renameBox.BackColor = Theme.Field; renameBox.ForeColor = Theme.Text;
            renaming = it;
            string disp = DisplayName(it);
            renameBox.Text = disp;
            var r = NameRect(i);
            renameBox.SetBounds(r.X, r.Y, r.Width, renameBox.PreferredHeight);
            renameBox.Visible = true; renameBox.BringToFront(); renameBox.Focus();
            int len = (!it.IsDir && Settings.ShowExt && it.Ext.Length > 0) ? disp.Length - it.Ext.Length : disp.Length;
            renameBox.Select(0, Math.Max(0, len));
        }

        void CommitRename()
        {
            if (renaming == null) return;
            var it = renaming; renaming = null;
            string txt = renameBox.Text.Trim();
            renameBox.Visible = false;
            List.Focus();
            if (txt.Length == 0 || txt == DisplayName(it)) return;
            string newName = (!it.IsDir && !Settings.ShowExt) ? txt + it.Ext : txt;
            if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            { Dialogs.Message(Host, Theme.L("Yeniden adlandır", "Rename"), Theme.L("Ad şu karakterleri içeremez: \\ / : * ? \" < > |", "A name can't contain any of: \\ / : * ? \" < > |")); return; }
            string src = it.FullPath, dst = Path.Combine(Path.GetDirectoryName(src), newName);
            try
            {
                bool caseOnly = string.Equals(src, dst, StringComparison.OrdinalIgnoreCase);
                if (!caseOnly && (File.Exists(dst) || Directory.Exists(dst)))
                { Dialogs.Message(Host, Theme.L("Yeniden adlandır", "Rename"), Theme.L("Bu adda bir öğe zaten var.", "An item with this name already exists.")); return; }
                string via = caseOnly ? src + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp" : dst;
                if (it.IsDir) Directory.Move(src, via); else File.Move(src, via);
                if (caseOnly) { if (it.IsDir) Directory.Move(via, dst); else File.Move(via, dst); }
                FileOps.RecordRename(src, dst);
                Reload(newName, null);
            }
            catch (Exception ex) { Dialogs.Message(Host, Theme.L("Yeniden adlandırılamadı", "Rename failed"), ex.Message); }
        }

        // ------------------------------------------------------------ izleme ve arka plan
        void SetupWatcher()
        {
            if (watcher != null) { try { watcher.EnableRaisingEvents = false; watcher.Dispose(); } catch { } watcher = null; }
            if (Arc != null || CurrentFull.Length == 0) return;
            try
            {
                watcher = new FileSystemWatcher(CurrentFull)
                {
                    IncludeSubdirectories = false, InternalBufferSize = 65536,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes
                };
                FileSystemEventHandler h = (s, e) => Kick();
                watcher.Created += h; watcher.Deleted += h; watcher.Changed += h;
                watcher.Renamed += (s, e) => Kick();
                watcher.Error += (s, e) => Kick();
                watcher.EnableRaisingEvents = true;
            }
            catch { watcher = null; }
        }

        void Kick()
        {
            if (DateTime.Now < suppressWatcherUntil) return;
            DriveCache.RefreshSpace(); // klasörde değişiklik oldu: disk boş alanı güncellenir
            try { BeginInvoke((Action)(() => { if (DateTime.Now < suppressWatcherUntil) return; if (!refreshTimer.Enabled) refreshTimer.Start(); })); } catch { }
        }

        public void SuppressWatcher(int ms)
        {
            suppressWatcherUntil = DateTime.Now.AddMilliseconds(ms);
            try { if (refreshTimer != null) refreshTimer.Stop(); } catch { }
        }

        void StartBackground()
        {
            int my = gen;
            var items = all;
            var perFile = items.Where(i => !i.IsDir && i.Kind == 0 && ShellIcons.NeedsPerFile(i.Ext)).ToList();
            bool sizes = Settings.FolderSizes && Arc == null && CurrentFull.Length > 3 && !CurrentFull.StartsWith("\\\\");
            var dirs = sizes ? items.Where(i => i.IsDir && i.Kind == 0).ToList() : new List<FileItem>();
            var loc = Arc == null && CurrentFull.Length > 0 ? items.Where(i => i.IsDir && i.Kind == 0 && (i.Attr & 5) != 0).ToList() : new List<FileItem>();
            if (perFile.Count == 0 && dirs.Count == 0 && loc.Count == 0) return;
            var t = new Thread(() =>
            {
                try { Native.SetThreadPriority(Native.GetCurrentThread(), 0x10000); } catch { }
                DateTime last = DateTime.Now;
                Action poke = () => { try { BeginInvoke((Action)(() => { if (my == gen) List.Invalidate(); })); } catch { } };
                foreach (var f in perFile)
                {
                    if (my != gen) return;
                    try { f.Icon = ShellIcons.ForPath(f.FullPath); } catch { }
                    if ((DateTime.Now - last).TotalMilliseconds > 200) { poke(); last = DateTime.Now; }
                }
                foreach (var d in loc)
                {
                    if (my != gen) return;
                    string n = ShellIcons.DisplayNameOf(d.FullPath);
                    if (!string.Equals(n, d.Name, StringComparison.OrdinalIgnoreCase)) d.Label = n;
                    try { int ci = ShellIcons.ForPath(d.FullPath); if (ci != ShellIcons.FolderIcon) { d.Icon = ci; d.CustomIcon = true; } } catch { }
                }
                poke();
                bool changed = false;
                foreach (var d in dirs)
                {
                    if (my != gen) return;
                    long sz = Lister.DirSize(d.FullPath, () => my != gen);
                    if (sz < 0) return;
                    d.Size = sz; changed = true;
                    if ((DateTime.Now - last).TotalMilliseconds > 200) { poke(); last = DateTime.Now; }
                }
                poke();
                if (changed && Settings.SortCol == 3)
                    try { BeginInvoke((Action)(() => { if (my == gen) Resort(); })); } catch { }
            });
            t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        // ------------------------------------------------------------ sürükle bırak
        void OnItemDrag(object s, ItemDragEventArgs e)
        {
            var paths = SelectedPaths();
            if (paths.Count == 0) return;
            if (Arc != null)
            {
                Cursor = Cursors.WaitCursor;
                paths = Host.ExtractSelectionToTemp(this);
                Cursor = Cursors.Default;
                if (paths.Count == 0) return;
            }
            var d = new DataObject(DataFormats.FileDrop, paths.ToArray());
            dragging = true;
            try { List.DoDragDrop(d, Arc != null ? DragDropEffects.Copy : DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); }
            finally { dragging = false; SetDrop(-1); }
        }

        void OnDragOver(object s, DragEventArgs e)
        {
            e.Effect = DragDropEffects.None;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop) || Arc != null || CurrentFull.Length == 0) { SetDrop(-1); return; }
            var p = List.PointToClient(new Point(e.X, e.Y));
            var hit = List.GetItemAt(p.X, p.Y);
            string target = CurrentFull; int di = -1;
            if (hit != null && hit.Index < view.Count && view[hit.Index].IsDir && view[hit.Index].Kind == 0) { target = view[hit.Index].FullPath; di = hit.Index; }
            SetDrop(di);
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (DragUtil.Invalid(files, target)) return;
            if (dragging && di < 0) return;
            e.Effect = DragUtil.Choose(e, files, target);
        }

        void OnDragDrop(object s, DragEventArgs e)
        {
            int di = dropIdx; SetDrop(-1);
            if (e.Effect == DragDropEffects.None || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            string target = di >= 0 && di < view.Count ? view[di].FullPath : CurrentFull;
            Host.PasteInto(files.ToList(), target, e.Effect == DragDropEffects.Move);
        }

        // ------------------------------------------------------------ bağlam menüleri
        void OnContext(Point p, bool header)
        {
            var screen = List.PointToScreen(p);
            if (header) { ShowColumnMenu(screen); return; }
            var hit = List.GetItemAt(p.X, p.Y);
            if (hit == null || hit.Index >= view.Count)
            {
                if (List.SelectedIndices.Count > 0 && p.X == Theme.S(20) && p.Y == Theme.S(20)) { }
                List.SelectedIndices.Clear();
                Host.ShowBackgroundMenu(this, screen);
                return;
            }
            if (!IsSel(hit.Index)) { List.SelectedIndices.Clear(); SelectIndex(hit.Index); }
            Host.ShowItemMenu(this, screen);
        }

        void ShowColumnMenu(Point screen)
        {
            var m = Theme.NewMenu();
            foreach (var c in Settings.Columns)
            {
                if (c.Id == 0) continue;
                var cc = c;
                var it = Theme.Item(m.Items, ColName(c.Id), null, () => { cc.Visible = !cc.Visible; Settings.Save(); Host.RebuildAllColumns(); });
                it.Checked = c.Visible;
            }
            m.Show(screen);
        }

        // ------------------------------------------------------------ temizlik
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                gen++;
                if (watcher != null) { try { watcher.EnableRaisingEvents = false; watcher.Dispose(); } catch { } }
                if (Arc != null) { Arc.Dispose(); Arc = null; }
                Thumbs.Ready -= OnThumbReady;
                if (thumbTimer != null) thumbTimer.Dispose();
                if (refreshTimer != null) refreshTimer.Dispose();
                if (selTimer != null) selTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
