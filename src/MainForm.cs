using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    class TabState
    {
        public Panel Host; public SplitContainer Split; public FilePane A, B, Active;
        public string Pending = "", PendingSelect, PendingB; public bool Started, Quiet;
    }

    partial class MainForm : Form
    {
        TabStrip tabs; Panel addrRow, content, line, line2, gap1, gap2; VSplit splitter;
        PreviewPane preview; VSplit previewSplitter;
        GlyphButton bBack, bFwd, bUp, bRefresh;
        AddressBox addr; TextField filterBox; CommandBar cmd; SideBar side; StatusBarX status; ToolTip tip;
        List<TabState> states = new List<TabState>(); TabState cur;
        System.Windows.Forms.Timer saveTimer;
        Stack<string> closed = new Stack<string>();
        bool syncing, archSel, pasteOk, hasSel;
        float formScale = 1f; // bu pencerenin şu an uygulanmış DPI ölçeği

        public FilePane Pane { get { return cur != null ? cur.Active : null; } }

        public MainForm()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            Rectangle b = Settings.Bounds;
            bool ok = b != Rectangle.Empty && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(b));
            // Pencere hangi monitörde açılacaksa ölçek ve yazı tipleri onun DPI'ına göre kurulur.
            var probe = ok ? new Point(b.X + b.Width / 2, b.Y + b.Height / 2) : new Point(wa.X + wa.Width / 2, wa.Y + wa.Height / 2);
            formScale = Native.DpiScaleAt(probe, Theme.Scale);
            Theme.SetScale(formScale);
            Text = Theme.L("Dosya Gezgini","File Explorer"); Font = Theme.UI; Icon = App.AppIcon; BackColor = Theme.Surface; DoubleBuffered = true;
            StartPosition = FormStartPosition.Manual;
            int w = Math.Min(wa.Width, Theme.S(1120)), h = Math.Min(wa.Height, Theme.S(720));
            if (ok) { b.Offset(Theme.S(28) * App.Windows.Count, Theme.S(28) * App.Windows.Count); Bounds = b; }
            else Bounds = new Rectangle(wa.X + (wa.Width - w) / 2 + Theme.S(24) * App.Windows.Count, wa.Y + (wa.Height - h) / 2 + Theme.S(24) * App.Windows.Count, w, h);
            if (ok && Settings.Maximized && App.Windows.Count == 0) WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(Theme.S(560), Theme.S(380));
            BuildUI();
            Theme.Changed += OnTheme;
            DriveCache.Changed += OnDrives;
            App.Windows.Add(this);
            App.LastActive = this;
        }

        // ---------------------------------------------------------------- arayüz
        void BuildUI()
        {
            tip = new ToolTip();
            tabs = new TabStrip();
            addrRow = new Panel { Dock = DockStyle.Top, Height = Theme.S(54), Padding = new Padding(Theme.S(8), Theme.S(8), Theme.S(8), Theme.S(8)), BackColor = Theme.Surface };
            bBack = new GlyphButton("qa-arrow-left") { Dock = DockStyle.Left, Nav = true };
            bFwd = new GlyphButton("qa-arrow-right") { Dock = DockStyle.Left, Nav = true };
            bUp = new GlyphButton("qa-arrow-up") { Dock = DockStyle.Left, Nav = true };
            bRefresh = new GlyphButton("qa-rotate-cw") { Dock = DockStyle.Left, Nav = true };
            gap1 = new Panel { Dock = DockStyle.Left, Width = Theme.S(6), BackColor = Theme.Surface };
            gap2 = new Panel { Dock = DockStyle.Right, Width = Theme.S(8), BackColor = Theme.Surface };
            filterBox = new TextField("\uE721", Theme.L("Bu klasörde ara", "Filter this folder")) { Dock = DockStyle.Right, Width = Theme.S(250) };
            addr = new AddressBox { Dock = DockStyle.Fill };
            addrRow.Controls.Add(addr); addrRow.Controls.Add(gap2); addrRow.Controls.Add(filterBox); addrRow.Controls.Add(gap1);
            addrRow.Controls.Add(bRefresh); addrRow.Controls.Add(bUp); addrRow.Controls.Add(bFwd); addrRow.Controls.Add(bBack);
            tip.SetToolTip(bBack, Theme.L("Geri (Alt+←)", "Back (Alt+Left)")); tip.SetToolTip(bFwd, Theme.L("İleri (Alt+→)", "Forward (Alt+Right)"));
            tip.SetToolTip(bUp, Theme.L("Yukarı (Alt+↑)", "Up (Alt+Up)")); tip.SetToolTip(bRefresh, Theme.L("Yenile (F5)", "Refresh (F5)"));
            cmd = new CommandBar();
            cmd.AlignX = () => side != null && side.Visible ? side.Width : 0;
            BuildCommands();
            line = new Panel { Dock = DockStyle.Top, Height = Theme.LineW, BackColor = Theme.Border };
            line2 = new Panel { Dock = DockStyle.Top, Height = Theme.LineW, BackColor = Theme.Border };
            side = new SideBar { Dock = DockStyle.Left };
            splitter = new VSplit { Dock = DockStyle.Left, Target = side };
            side.Resize += (s, e) => { cmd.Invalidate(); cmd.Update(); }; // kenar çubuğu genişleyip daralınca düğmeler hizasını korur
            previewSplitter = new VSplit { Dock = DockStyle.Right, Visible = Settings.ShowPreview };
            preview = new PreviewPane { Dock = DockStyle.Right, Width = Theme.S(Settings.PreviewWidth), Visible = Settings.ShowPreview };
            content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            status = new StatusBarX { Dock = DockStyle.Bottom };
            Controls.Add(content); Controls.Add(previewSplitter); Controls.Add(preview); Controls.Add(splitter); Controls.Add(side); Controls.Add(status);
            Controls.Add(line); Controls.Add(cmd); Controls.Add(line2); Controls.Add(addrRow); Controls.Add(tabs);

            tabs.Selected += SelectTab; tabs.CloseRequested += CloseTab;
            tabs.NewRequested += () => AddTab("", null, true);
            tabs.Moved += MoveTab; tabs.TabRightClick += TabMenu;
            side.Navigate += (p, nt) => { if (nt) AddTab(p, null, false); else if (Pane != null) Pane.Navigate(p); };
            side.Unpin += p => { Settings.Pinned.RemoveAll(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase)); Settings.Save(); RebuildAllSides(); };
            side.MovePin += (p, d) =>
            {
                int i = Settings.Pinned.FindIndex(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase)), j = i + d;
                if (i < 0 || j < 0 || j >= Settings.Pinned.Count) return;
                var t = Settings.Pinned[i]; Settings.Pinned[i] = Settings.Pinned[j]; Settings.Pinned[j] = t; Settings.Save(); RebuildAllSides();
            };
            side.DropOn += (target, files, eff) =>
            {
                if (target == null) { foreach (var f in files) if (Directory.Exists(f)) Pin(f); return; }
                PasteInto(files.ToList(), target, eff == DragDropEffects.Move, false);
            };
            splitter.DragStarted += () => SetComposited(true);
            splitter.Moved += () => { SetComposited(false); Settings.SidebarWidth = (int)(side.Width / Theme.Scale); Settings.Save(); };
            previewSplitter.MouseDown += (sd, ed) => { if (ed.Button == MouseButtons.Left && preview.Visible) { SetComposited(true); preview.Tag = new Point(Cursor.Position.X, preview.Width); preview.Capture = true; } };
            previewSplitter.MouseMove += (sd, ed) => { if (preview.Tag != null && preview.Capture) { var tp = (Point)preview.Tag; int nw = tp.Y - (Cursor.Position.X - tp.X); preview.Width = Math.Max(Theme.S(180), Math.Min(Theme.S(520), nw)); } };
            previewSplitter.MouseUp += (sd, ed) => { SetComposited(false); if (preview.Tag != null) { preview.Tag = null; preview.Capture = false; Settings.PreviewWidth = (int)(preview.Width / Theme.Scale); Settings.Save(); } };
            filterBox.Box.TextChanged += (s, e) => { if (!syncing && Pane != null) Pane.SetFilter(filterBox.Value); };
            filterBox.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; filterBox.Value = ""; if (Pane != null) Pane.FocusList(); }
                else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) { e.Handled = e.SuppressKeyPress = true; if (Pane != null) Pane.FocusList(); }
            };
            addr.Navigate += t =>
            {
                if (Pane == null) return;
                if (FileOps.TryShellCommand(t, Pane.InArchive || Pane.IsThisPc ? "" : Pane.CurrentFull)) return;
                Pane.Navigate(t);
            };
            addr.DropOn += (target, files, eff) => PasteInto(files.ToList(), target, eff == DragDropEffects.Move, false);
            addr.EditEnded += () => { if (Pane != null) Pane.FocusList(); };
            bBack.Click += (s, e) => { if (Pane != null) Pane.Back(); };
            bFwd.Click += (s, e) => { if (Pane != null) Pane.Forward(); };
            bUp.Click += (s, e) => { if (Pane != null) Pane.Up(); };
            bRefresh.Click += (s, e) => { if (Pane != null) Pane.Refresh2(); };
            status.ViewClick += SetView;
            status.DualClick += ToggleSplit;
            status.DualChecked = () => cur != null && cur.B != null;
            status.CurrentView = () => Pane != null ? Pane.EffectiveView() : Settings.ViewMode;
            Activated += (s, e) =>
            {
                App.LastActive = this; UpdateCmd();
                DriveCache.RefreshSpace(); // başka uygulamada dosya silinmiş/eklenmiş olabilir
                // Başka DPI'lı monitördeki pencere ölçeği değiştirmiş olabilir: bu pencerenin ölçeğine dön.
                if (Math.Abs(Theme.Scale - formScale) > 0.001f) { Theme.SetScale(formScale); Invalidate(true); }
            };
            Load += (s, e) => { side.Width = Theme.S(Settings.SidebarWidth); side.Rebuild();
                saveTimer = new System.Windows.Forms.Timer { Interval = 15000 };
                saveTimer.Tick += (ss, ee) => { if (!IsDisposed) SaveSession(); };
                saveTimer.Start(); };
        }

        // WS_EX_COMPOSITED yalnızca açılıştaki beyaz yanıp sönmeyi engellemek için kullanılır.
        // Açık kalırsa alt pencereleri de etkiler ve dosya listesindeki seçim kutusu titrer.
        bool composited = true;

        // Ayraç sürüklenirken tüm pencere çift tamponlanır: içerik kayarken hayalet (ghosting) ve gecikme olmaz.
        // Sürükleme bitince kapanır; açık kalırsa dosya listesindeki seçim kutusu titrer.
        void SetComposited(bool on)
        {
            if (composited == on || IsDisposed || !IsHandleCreated) return;
            composited = on; UpdateStyles();
            if (!on) Invalidate(true);
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; if (composited) cp.ExStyle |= 0x02000000; return cp; }
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            StartLayoutGuard();
            BeginInvoke((Action)(() => { composited = false; UpdateStyles(); Invalidate(true); }));
            // Pencere beklenenden farklı DPI'lı monitörde açıldıysa (ör. büyütülmüş açılış) ölçeği düzelt.
            float act = Native.DpiScaleOfWindow(Handle, formScale);
            if (Math.Abs(act - formScale) > 0.01f) ApplyScale(act, null);
        }

        // ---------------------------------------------------------------- DPI (monitör başına)
        static int Rs(int v, float r) { return (int)Math.Round(v * r); }

        void CollectFonts(Control c, List<KeyValuePair<Control, Font>> list)
        {
            foreach (Control ch in c.Controls) { list.Add(new KeyValuePair<Control, Font>(ch, ch.Font)); CollectFonts(ch, list); }
        }

        // Elle verilmiş boyutları (Dock'lu yükseklik/genişlik, kenar boşlukları) r oranında büyütür.
        void RescaleControls(Control parent, float r)
        {
            foreach (Control c in parent.Controls)
            {
                bool inSplit = parent is SplitContainer; // SplitterPanel boyutunu SplitContainer verir
                if (!inSplit && !c.AutoSize)
                {
                    switch (c.Dock)
                    {
                        case DockStyle.Top: case DockStyle.Bottom: c.Height = Rs(c.Height, r); break;
                        case DockStyle.Left: case DockStyle.Right: c.Width = Rs(c.Width, r); break;
                        case DockStyle.None: c.Bounds = new Rectangle(Rs(c.Left, r), Rs(c.Top, r), Rs(c.Width, r), Rs(c.Height, r)); break;
                    }
                }
                if (c.Padding != Padding.Empty) c.Padding = new Padding(Rs(c.Padding.Left, r), Rs(c.Padding.Top, r), Rs(c.Padding.Right, r), Rs(c.Padding.Bottom, r));
                if (c.MinimumSize != Size.Empty) c.MinimumSize = new Size(Rs(c.MinimumSize.Width, r), Rs(c.MinimumSize.Height, r));
                var sc = c as SplitContainer;
                if (sc != null)
                {
                    int dist = sc.SplitterDistance;
                    sc.Panel1MinSize = Rs(sc.Panel1MinSize, r); sc.Panel2MinSize = Rs(sc.Panel2MinSize, r);
                    sc.SplitterWidth = Math.Max(1, Rs(sc.SplitterWidth, r));
                    try { sc.SplitterDistance = Rs(dist, r); } catch { }
                }
                RescaleControls(c, r);
            }
        }

        void ApplyScale(float target, Rectangle? bounds)
        {
            if (IsDisposed) return;
            if (Math.Abs(target - formScale) < 0.001f)
            {
                if (bounds.HasValue && WindowState == FormWindowState.Normal) Bounds = bounds.Value;
                return;
            }
            float r = target / formScale;
            Theme.Scale = formScale; // sütun genişlikleri eski ölçekle 96 DPI birimine çevrilip kaydedilir
            ColumnGuard.ByUser = false; // Windows'un ölçeklediği genişlikler kaydedilmez; ayarlardaki değerler geçerli
            SuspendLayout();
            try
            {
                var fonts = new List<KeyValuePair<Control, Font>>();
                CollectFonts(this, fonts);
                Theme.SetScale(target);
                Font = Theme.UI;
                foreach (var kv in fonts)
                {
                    float want = kv.Value.Size * r;
                    if (Math.Abs(kv.Key.Font.Size - want) > 0.05f)
                        try { kv.Key.Font = new Font(kv.Value.FontFamily, want, kv.Value.Style, kv.Value.Unit); } catch { }
                }
                RescaleControls(this, r);
                MinimumSize = new Size(Rs(MinimumSize.Width, r), Rs(MinimumSize.Height, r));
                formScale = target;
                if (bounds.HasValue && WindowState == FormWindowState.Normal) Bounds = bounds.Value;
                EachPane(p => { if (p.Host == this) p.OnScaleChanged(); });
                side.Rebuild();
            }
            finally { ResumeLayout(true); }
            Invalidate(true);
        }

        void BuildCommands()
        {
            Func<bool> edit = () => Pane != null && !Pane.InArchive && !Pane.IsThisPc;
            Func<bool> editSel = () => edit() && hasSel;
            // Kenar çubuğu sütununu dolduran düğme: Bu bilgisayar. Ayraçtan sonra Yeni, ardından Kes/Kopyala... gelir.
            cmd.Add("qa-pc", Theme.L("Bu bilgisayar", "This PC"), Theme.L("Bu bilgisayar'a git", "Go to This PC"), (c, r) => { if (Pane != null) Pane.Navigate(""); });
            cmd.AddSep();
            var nw = cmd.Add("qa-new", Theme.L("Yeni", "New"), Theme.L("Yeni oluştur", "Create new"), (c, r) => NewMenu(c, r)); nw.Enabled = edit;
            cmd.AddSep();
            cmd.Add("\uE8C6", null, Theme.L("Kes (Ctrl+X)", "Cut (Ctrl+X)"), (c, r) => DoCopy(true)).Enabled = editSel;
            cmd.Add("\uE8C8", null, Theme.L("Kopyala (Ctrl+C)", "Copy (Ctrl+C)"), (c, r) => DoCopy(false)).Enabled = () => hasSel && Pane != null && !Pane.IsThisPc;
            cmd.Add(Theme.PasteGlyph, null, Theme.L("Yapıştır (Ctrl+V)", "Paste (Ctrl+V)"), (c, r) => DoPaste()).Enabled = () => edit() && pasteOk;
            cmd.Add("\uE8AC", null, Theme.L("Yeniden adlandır (F2)", "Rename (F2)"), (c, r) => DoRename()).Enabled = editSel;
            cmd.Add("\uE74D", null, Theme.L("Sil (Del)", "Delete (Del)"), (c, r) => DoDelete(false)).Enabled = editSel;
            cmd.AddSep();
            var ex = cmd.Add("qa-extract", null, Theme.L("Klasöre ayıkla", "Extract to folder"), (c, r) => ExtractDefault());
            ex.Visible = () => archSel || (Pane != null && Pane.InArchive);
            cmd.Items.Add(new CmdItem { Separator = true, Right = true });
            var more = cmd.Add("\uE712", null, Theme.L("Diğer", "More"), (c, r) => ShowAt(c, r, MoreMenu())); more.Right = true;
        }

        void ShowAt(Control c, Rectangle r, ContextMenuStrip m) { m.Show(c.PointToScreen(new Point(r.X, r.Bottom + 2))); }

        // ---------------------------------------------------------------- menüler
        ContextMenuStrip NewMenu(Control c, Rectangle r)
        {
            var m = Theme.NewMenu();
            Theme.Item(m.Items, Theme.L("Klasör", "Folder"), "\uE8F4", () => NewItem(true));
            Theme.Item(m.Items, Theme.L("Metin belgesi", "Text document"), "\uE8A5", () => NewItem(false));
            ShowAt(c, r, m);
            return m;
        }

        // ---- ortak menü parçaları (komut çubuğu ve boş alan sağ tık menüsü aynı listeyi kullanır) ----
        void AddViewItems(ToolStripItemCollection items)
        {
            string[] names = { Theme.L("Çok büyük simgeler", "Extra large icons"), Theme.L("Büyük simgeler", "Large icons"), Theme.L("Orta boyutlu simgeler", "Medium icons"),
                Theme.L("Küçük simgeler", "Small icons"), Theme.L("Liste", "List"), Theme.L("Ayrıntılar", "Details"), Theme.L("Kutucuklar", "Tiles"), Theme.L("İçerik", "Content") };
            int[] modes = { 3, 4, 2, 5, 1, 0, 6, 7 };
            for (int k = 0; k < names.Length; k++) { int md = modes[k]; Theme.Item(items, names[k], null, () => SetView(md)).Checked = (Pane != null ? Pane.EffectiveView() : Settings.ViewMode) == md; }
        }

        void AddSortItems(ToolStripItemCollection items)
        {
            foreach (var id in new[] { 0, 1, 2, 3, 4 })
            {
                int cid = id;
                Theme.Item(items, FilePane.ColName(id), null, () => { Settings.SortCol = cid; Settings.Save(); ResortAll(); }).Checked = Settings.SortCol == id;
            }
            Theme.Sep(items);
            Theme.Item(items, Theme.L("Artan", "Ascending"), null, () => { Settings.SortDesc = false; Settings.Save(); ResortAll(); }).Checked = !Settings.SortDesc;
            Theme.Item(items, Theme.L("Azalan", "Descending"), null, () => { Settings.SortDesc = true; Settings.Save(); ResortAll(); }).Checked = Settings.SortDesc;
        }

        void SetGroup(int g)
        {
            Settings.GroupBy = g;
            if (g != 0 && Pane != null && Pane.EffectiveView() != 0 && Pane.EffectiveView() != 7) SetView(0);   // gruplar yalnızca Ayrıntılar ve İçerik görünümünde
            Settings.Save(); ResortAll();
        }

        void AddGroupItems(ToolStripItemCollection items)
        {
            string[] names = { Theme.L("Ad", "Name"), Theme.L("Boyut", "Size"), Theme.L("Tür", "Type"), Theme.L("Değiştirme tarihi", "Date modified"), Theme.L("Oluşturma tarihi", "Date created") };
            for (int k = 0; k < names.Length; k++) { int g = k + 1; Theme.Item(items, names[k], null, () => SetGroup(g)).Checked = Settings.GroupBy == g; }
            Theme.Sep(items);
            Theme.Item(items, Theme.L("(Yok)", "(None)"), null, () => SetGroup(0)).Checked = Settings.GroupBy == 0;
            Theme.Sep(items);
            Theme.Item(items, Theme.L("Artan", "Ascending"), null, () => { Settings.GroupDesc = false; Settings.Save(); ResortAll(); }).Checked = !Settings.GroupDesc;
            Theme.Item(items, Theme.L("Azalan", "Descending"), null, () => { Settings.GroupDesc = true; Settings.Save(); ResortAll(); }).Checked = Settings.GroupDesc;
        }

        ContextMenuStrip MoreMenu()
        {
            var m = Theme.NewMenu();
            var p = Pane;
            bool fs = p != null && !p.InArchive && !p.IsThisPc;
            Theme.Item(m.Items, Theme.L("ZIP olarak sıkıştır", "Compress to ZIP"), "qa-archive", () => DoZip(p.SelectedPaths())).Enabled = fs && hasSel;
            Theme.Item(m.Items, Theme.L("Toplu yeniden adlandır", "Batch rename"), "\uE8AC", BatchRename).Enabled = fs && p.List.SelectedIndices.Count > 1;
            var term = Theme.Sub(m.Items, Theme.L("Terminalde aç", "Open in terminal"), "\uE756"); term.Enabled = fs;
            Theme.Item(term.DropDownItems, Theme.L("PowerShell ile aç", "Open with PowerShell"), "\uE756", () => FileOps.OpenTerminal(p.CurrentFull, "powershell"));
            Theme.Item(term.DropDownItems, Theme.L("Komut İstemi ile aç", "Open with Command Prompt"), "\uE756", () => FileOps.OpenTerminal(p.CurrentFull, "cmd"));
            Theme.Item(m.Items, Theme.L("Hızlı erişime sabitle", "Pin to Quick access"), "\uE718", () => PinSelection()).Enabled = fs;
            Theme.Sep(m.Items);
            Theme.Item(m.Items, Theme.L(FileOps.UndoLabel.Length > 0 ? FileOps.UndoLabel + " (Ctrl+Z)" : "Geri al (Ctrl+Z)", FileOps.UndoLabel.Length > 0 ? FileOps.UndoLabel + " (Ctrl+Z)" : "Undo (Ctrl+Z)"), "qa-undo", DoUndo).Enabled = FileOps.CanUndo;
            Theme.Item(m.Items, Theme.L("Yeni pencere", "New window"), "\uE78B", () => App.Open(p != null ? p.CurrentFull : ""));
            Theme.Item(m.Items, Theme.L("Özellikler", "Properties"), "\uE946", DoProperties).Enabled = fs;
            Theme.Sep(m.Items);
            Theme.Item(m.Items, Theme.L("Ayarlar", "Settings"), "\uE713", ShowSettings);
            return m;
        }

        void TabMenu(int i, Point pt)
        {
            var m = Theme.NewMenu();
            var t = (TabState)tabs.Tabs[i].Tag;
            Theme.Item(m.Items, Theme.L("Yeni sekme", "New tab"), "\uE8A7", () => AddTab("", null, true));
            Theme.Item(m.Items, Theme.L("Sekmeyi çoğalt", "Duplicate tab"), "\uE8C8", () => AddTab(t.Active.CurrentFull, null, true));
            Theme.Sep(m.Items);
            Theme.Item(m.Items, Theme.L("Sekmeyi kapat", "Close tab"), "qa-close", () => CloseTab(tabs.Tabs.FindIndex(x => x.Tag == t)));
            Theme.Item(m.Items, Theme.L("Diğer sekmeleri kapat", "Close other tabs"), "qa-closeothers", () =>
            {
                for (int k = tabs.Tabs.Count - 1; k >= 0; k--) if (tabs.Tabs[k].Tag != t) CloseTab(k);
            }).Enabled = tabs.Tabs.Count > 1;
            m.Show(tabs, pt);
        }

        public void ShowItemMenu(FilePane pane, Point screen)
        {
            if (pane.InArchive) { ShowArchiveMenu(pane, screen); return; }
            var items = pane.SelectedItems();
            if (items.Count == 0) return;
            bool native = !Settings.CleanShellMenu || (Control.ModifierKeys & Keys.Shift) != 0;
            if (native) ShowNativeItemMenu(pane, screen); else ShowCustomItemMenu(pane, items, screen);
        }

        void PasteIntoFolder(string folder)
        {
            List<string> files; bool cut;
            if (FileOps.ClipGet(out files, out cut)) PasteInto(files, folder, cut, true);
        }

        void ShowCustomItemMenu(FilePane pane, List<FileItem> items, Point screen)
        {
            var m = Theme.NewMenu();
            var paths = items.Select(pane.ItemPath).ToList();
            var it0 = items[0];
            bool single = items.Count == 1;
            bool drives = items.Any(i => i.Kind == 1);
            bool isDir = single && (it0.IsDir || it0.Kind == 1);
            var open = Theme.Item(m.Items, Theme.L("Aç", "Open"), "\uE8E5", () => pane.OpenSelection(false));
            open.Font = new Font(Theme.UI, FontStyle.Bold);
            if (isDir)
            {
                string path = paths[0];
                Theme.Item(m.Items, Theme.L("Yeni sekmede aç", "Open in new tab"), "\uE8A7", () => AddTab(path, null, false));
                if (it0.Kind == 0) Theme.Item(m.Items, Theme.L("Hızlı erişime sabitle", "Pin to Quick access"), "\uE718", () => Pin(path));
            }
            if (single && !it0.IsDir && it0.Kind == 0)
            {
                string ext = it0.Ext.ToLowerInvariant(); string f0 = it0.FullPath;
                if (ext == ".exe" || ext == ".bat" || ext == ".cmd" || ext == ".msi")
                    Theme.Item(m.Items, Theme.L("Yönetici olarak çalıştır", "Run as administrator"), "\uF001", () => FileOps.RunAsAdmin(f0));
            }
            var arcs = items.Where(i => i.IsArchive || (items.Count <= 8 && i.IsSfx)).Select(i => i.FullPath).ToList();
            if (single && !it0.IsDir && it0.Kind == 0 && !it0.IsArchive && arcs.Count == 1) { string fx = it0.FullPath; Theme.Item(m.Items, Theme.L("Arşiv olarak aç", "Open as archive"), "qa-archive", () => AddTab(fx, null, true)); }
            if (arcs.Count > 0)
            {
                string n = Path.GetFileNameWithoutExtension(arcs[0]);
                Theme.Item(m.Items, arcs.Count == 1 ? Theme.L("\"" + n + "\" klasörüne ayıkla", "Extract to \"" + n + "\"") : Theme.L("Ayrı klasörlere ayıkla", "Extract to separate folders"), "qa-extract", () => ExtractFiles(arcs, 1));
                Theme.Item(m.Items, Theme.L("Buraya ayıkla", "Extract here"), "qa-extract", () => ExtractFiles(arcs, 0));
            }
            if (!drives) Theme.Item(m.Items, Theme.L("ZIP olarak sıkıştır", "Compress to ZIP"), "qa-archive", () => DoZip(paths));
            if (single && !it0.IsDir && it0.Kind == 0) { string f1 = it0.FullPath; Theme.Item(m.Items, Theme.L("Birlikte aç...", "Open with..."), "qa-openwith", () => FileOps.OpenWith(f1)); }
            if (!drives)
            {
                Theme.Sep(m.Items);
                Theme.Item(m.Items, Theme.L("Kes", "Cut"), "\uE8C6", () => DoCopy(true));
                Theme.Item(m.Items, Theme.L("Kopyala", "Copy"), "\uE8C8", () => DoCopy(false));
                if (isDir && pasteOk) { string pf = paths[0]; Theme.Item(m.Items, Theme.L("Yapıştır", "Paste"), Theme.PasteGlyph, () => PasteIntoFolder(pf)); }
                Theme.Sep(m.Items);
                Theme.Item(m.Items, Theme.L("Sil", "Delete"), "\uE74D", () => DoDelete((Control.ModifierKeys & Keys.Shift) != 0));
                Theme.Item(m.Items, Theme.L("Yeniden adlandır", "Rename"), "\uE8AC", DoRename);
                Theme.Item(m.Items, Theme.L("Kısayol oluştur", "Create shortcut"), "qa-shortcut", () => { foreach (var p in paths) FileOps.CreateDesktopShortcut(p); });
            }
            Theme.Sep(m.Items);
            Theme.Item(m.Items, Theme.L("Özellikler", "Properties"), "\uE946", DoProperties);
            m.Show(screen);
        }

        void ShowNativeItemMenu(FilePane pane, Point screen)
        {
            var items = pane.SelectedItems();
            if (items.Count == 0) return;
            var paths = items.Select(pane.ItemPath).ToList();
            var extras = new List<ShellMenu.Extra>();
            if (items.Count == 1 && (items[0].IsDir || items[0].Kind == 1))
            {
                string path = paths[0];
                extras.Add(new ShellMenu.Extra(Theme.L("Yeni sekmede aç", "Open in new tab"), "\uE8A7", () => AddTab(path, null, false)));
                if (items[0].Kind == 0) extras.Add(new ShellMenu.Extra(Theme.L("Hızlı erişime sabitle", "Pin to Quick access"), "\uE718", () => Pin(path)));
            }
            var arcs = items.Where(i => i.IsArchive || (items.Count <= 8 && i.IsSfx)).Select(i => i.FullPath).ToList();
            if (arcs.Count == 1 && items.Count == 1 && !items[0].IsArchive) { string fx = arcs[0]; extras.Add(new ShellMenu.Extra(Theme.L("Arşiv olarak aç", "Open as archive"), "qa-archive", () => AddTab(fx, null, true))); }
            if (arcs.Count > 0)
            {
                string n = Path.GetFileNameWithoutExtension(arcs[0]);
                extras.Add(new ShellMenu.Extra(arcs.Count == 1 ? Theme.L("\"" + n + "\" klasörüne ayıkla", "Extract to \"" + n + "\"") : Theme.L("Ayrı klasörlere ayıkla", "Extract to separate folders"), "qa-extract", () => ExtractFiles(arcs, 1)));
                extras.Add(new ShellMenu.Extra(Theme.L("Buraya ayıkla", "Extract here"), "qa-extract", () => ExtractFiles(arcs, 0)));
            }
            if (items.All(i => i.Kind == 0)) extras.Add(new ShellMenu.Extra(Theme.L("ZIP olarak sıkıştır", "Compress to ZIP"), "qa-archive", () => DoZip(paths)));
            extras.Add(new ShellMenu.Extra(Theme.L("Kısayol oluştur", "Create shortcut"), "qa-shortcut", () => { foreach (var p in paths) FileOps.CreateDesktopShortcut(p); }));
            ShellMenu.Show(this, paths, screen, extras, verb =>
            {
                switch (verb)
                {
                    case "rename": DoRename(); return true;
                    case "open":
                        if (items.Count == 1 && (items[0].IsDir || items[0].Kind == 1 || items[0].IsArchive)) { pane.Navigate(paths[0]); return true; }
                        return false;
                    case "copy": DoCopy(false); return true;
                    case "cut": DoCopy(true); return true;
                    case "delete": DoDelete((Control.ModifierKeys & Keys.Shift) != 0); return true;
                }
                return false;
            }, pane.CurrentFull);
        }

        void ShowArchiveMenu(FilePane p, Point screen)
        {
            var m = Theme.NewMenu();
            Theme.Item(m.Items, Theme.L("Aç", "Open"), "\uE8E5", () => p.OpenSelection(false));
            Theme.Sep(m.Items);
            Theme.Item(m.Items, Theme.L("Kopyala", "Copy"), "\uE8C8", () => DoCopy(false));
            Theme.Item(m.Items, Theme.L("Seçilenleri arşivin yanına ayıkla", "Extract selection next to the archive"), "\uE896", () => ExtractFromArchive(false, 0));
            Theme.Item(m.Items, Theme.L("Konum seç...", "Choose location..."), "\uE8B7", () => ExtractFromArchive(false, 2));
            m.Show(screen);
        }

        public void ShowBackgroundMenu(FilePane pane, Point screen)
        {
            var m = Theme.NewMenu();
            var vs = Theme.Sub(m.Items, Theme.L("Görünüm", "View"), "\uE8A9");
            AddViewItems(vs.DropDownItems);
            var ss = Theme.Sub(m.Items, Theme.L("Sıralama ölçütü", "Sort by"), "\uE8CB");
            AddSortItems(ss.DropDownItems);
            var gs = Theme.Sub(m.Items, Theme.L("Gruplandırma ölçütü", "Group by"), "\uE8FD");
            AddGroupItems(gs.DropDownItems);
            Theme.Sep(m.Items);
            Theme.Item(m.Items, Theme.L("Yenile", "Refresh"), "\uE72C", () => pane.Refresh2());
            bool fs = !pane.InArchive && !pane.IsThisPc;
            Theme.Sep(m.Items);
            Theme.Item(m.Items, Theme.L("Yapıştır", "Paste"), Theme.PasteGlyph, DoPaste).Enabled = fs && pasteOk;
            var nw = Theme.Sub(m.Items, Theme.L("Yeni", "New"), "qa-new"); nw.Enabled = fs;
            Theme.Item(nw.DropDownItems, Theme.L("Klasör", "Folder"), "\uE8F4", () => NewItem(true));
            Theme.Item(nw.DropDownItems, Theme.L("Metin belgesi", "Text document"), "\uE8A5", () => NewItem(false));
            Theme.Sep(m.Items);
            var term = Theme.Sub(m.Items, Theme.L("Terminalde aç", "Open in terminal"), "\uE756"); term.Enabled = fs;
            Theme.Item(term.DropDownItems, Theme.L("PowerShell ile aç", "Open with PowerShell"), "\uE756", () => FileOps.OpenTerminal(pane.CurrentFull, "powershell"));
            Theme.Item(term.DropDownItems, Theme.L("Komut İstemi ile aç", "Open with Command Prompt"), "\uE756", () => FileOps.OpenTerminal(pane.CurrentFull, "cmd"));
            Theme.Item(m.Items, Theme.L("Hızlı erişime sabitle", "Pin to Quick access"), "\uE718", () => Pin(pane.CurrentFull)).Enabled = fs;
            Theme.Item(m.Items, Theme.L("Özellikler", "Properties"), "\uE946", DoProperties).Enabled = fs;
            m.Show(screen);
        }

        // ---------------------------------------------------------------- sekmeler
        public TabState AddTab(string path, string select, bool activate)
        {
            var t = new TabState { Pending = path ?? "", PendingSelect = select };
            t.Host = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = Theme.Bg };
            t.A = CreatePane(t); t.A.Dock = DockStyle.Fill; t.Active = t.A;
            t.Host.Controls.Add(t.A);
            content.Controls.Add(t.Host);
            states.Add(t);
            tabs.Tabs.Add(new TabStrip.Tab { Title = TitleFor(t.Pending), Path = t.Pending, Tag = t });
            if (activate || cur == null) SelectTab(tabs.Tabs.Count - 1); else tabs.Invalidate();
            return t;
        }

        FilePane CreatePane(TabState t)
        {
            var p = new FilePane(this);
            p.PathChanged += (s, e) => OnPanePath(t, p);
            p.SelectionChanged2 += (s, e) => { if (t == cur && t.Active == p) { UpdateCmd(); UpdatePreview(); } };
            p.Activated2 += (s, e) => { t.Active = p; if (t == cur) { SyncChrome(); UpdateMarks(t); } };
            return p;
        }

        void SelectTab(int i)
        {
            if (i < 0 || i >= tabs.Tabs.Count) return;
            var t = (TabState)tabs.Tabs[i].Tag;
            tabs.Active = i;
            if (cur == t) { tabs.Invalidate(); return; }
            if (cur != null) cur.Host.Visible = false;
            cur = t;
            t.Host.Visible = true; t.Host.BringToFront();
            if (!t.Started)
            {
                t.Started = true;
                t.A.QuietFirst = t.Quiet;
                t.A.Navigate(t.Pending, t.PendingSelect);
                if (!string.IsNullOrEmpty(t.PendingB)) EnableSplit(t, t.PendingB);
            }
            SyncChrome(); UpdateMarks(t);
            t.Active.FocusList();
            tabs.Invalidate();
        }

        public void CloseTab(int i)
        {
            if (i < 0 || i >= tabs.Tabs.Count) return;
            if (tabs.Tabs.Count == 1) { Close(); return; }
            var t = (TabState)tabs.Tabs[i].Tag;
            if (t.Started && t.A.CurrentFull.Length > 0) closed.Push(t.A.CurrentFull);
            bool wasCur = t == cur;
            tabs.Tabs.RemoveAt(i); states.Remove(t);
            content.Controls.Remove(t.Host); t.Host.Dispose();
            if (wasCur) { cur = null; SelectTab(Math.Min(i, tabs.Tabs.Count - 1)); }
            else { tabs.Active = tabs.Tabs.FindIndex(x => x.Tag == cur); tabs.Invalidate(); }
        }

        void MoveTab(int from, int to)
        {
            var tt = tabs.Tabs[from]; tabs.Tabs.RemoveAt(from); tabs.Tabs.Insert(to, tt);
            var st = states[from]; states.RemoveAt(from); states.Insert(to, st);
            tabs.Active = tabs.Tabs.FindIndex(x => x.Tag == cur);
            tabs.Invalidate();
        }

        void NextTab(int d)
        {
            if (tabs.Tabs.Count < 2) return;
            SelectTab((tabs.Active + d + tabs.Tabs.Count) % tabs.Tabs.Count);
        }

        void ReopenClosed() { if (closed.Count > 0) AddTab(closed.Pop(), null, true); }

        string TitleFor(string path)
        {
            if (string.IsNullOrEmpty(path)) return Theme.L("Bu bilgisayar", "This PC");
            string p = path.TrimEnd('\\');
            if (p.Length <= 2 || string.IsNullOrEmpty(Path.GetFileName(p))) return DriveCache.LabelFor(path.EndsWith("\\") ? path : path + "\\");
            return ShellIcons.DisplayNameOf(p);
        }

        void OnPanePath(TabState t, FilePane p)
        {
            int idx = states.IndexOf(t);
            if (idx >= 0 && p == t.Active) { tabs.Tabs[idx].Title = TitleFor(p.CurrentFull); tabs.Tabs[idx].Path = p.CurrentFull; tabs.Invalidate(); }
            if (t == cur && p == t.Active) { SyncChrome(); ComputeFree(); }
        }

        public void SaveSession()
        {
            var l = new List<string>();
            foreach (var t in states)
            {
                string a = t.Started ? t.A.CurrentFull : t.Pending;
                string b = t.B != null ? t.B.CurrentFull : (t.PendingB ?? "");
                l.Add(a + "|" + b);
            }
            Settings.Session = l; Settings.SessionActive = Math.Max(0, tabs.Active);
            Settings.Maximized = WindowState == FormWindowState.Maximized;
            var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (displayDirty && !userBounds.IsEmpty) { r = userBounds; Settings.Maximized = userMax; }
            if (r.Width > 200 && r.Height > 200) Settings.Bounds = r;
            Settings.Save();
        }

        public void RestoreSession()
        {
            if (Settings.Session.Count == 0) { AddTab("", null, true); return; }
            foreach (var s in Settings.Session.ToList())
            {
                var parts = s.Split('|');
                var t = AddTab(parts[0], null, false);
                t.Quiet = true;
                if (parts.Length > 1 && parts[1].Length > 0) t.PendingB = parts[1];
            }
            SelectTab(Math.Max(0, Math.Min(Settings.SessionActive, tabs.Tabs.Count - 1)));
        }

        // ---------------------------------------------------------------- çift panel
        void ToggleSplit()
        {
            var t = cur; if (t == null) return;
            if (t.B == null) EnableSplit(t, t.Active.CurrentFull);
            else DisableSplit(t);
            cmd.Invalidate(); status.Invalidate();
        }

        // Panel eklenip kaldırılırken ara durumlar (boş alan, dar sol liste) ekrana çizilmesin:
        // çizimi durdur, yerleşimi bitir, sonra tek seferde boya.
        static void Frozen(Control host, Action change)
        {
            // WM_SETREDRAW(TRUE) gizli pencereyi görünür yapar; yalnızca görünen sekmede kullanılır.
            bool freeze = host.IsHandleCreated && host.Visible;
            if (freeze) Native.SendMessage(host.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
            try { change(); }
            finally
            {
                if (freeze)
                {
                    Native.SendMessage(host.Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
                    host.Invalidate(true);
                    host.Update();
                }
            }
        }

        void EnableSplit(TabState t, string pathB)
        {
            Frozen(t.Host, () => BuildSplit(t, pathB));
        }

        void BuildSplit(TabState t, string pathB)
        {
            t.Host.SuspendLayout();
            t.Host.Controls.Remove(t.A);
            t.Split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = Theme.S(4), BackColor = Theme.Bg };
            t.Split.Paint += (s, e) => { var sp = (SplitContainer)s; var r = sp.SplitterRectangle; Theme.VLine(e.Graphics, r.X, 0, sp.Height); };
            t.Split.SplitterMoved += (s, e) => ((Control)s).Invalidate();
            // Sol panel eklenmeden önce bölücü yerine otursun: liste önce dar, sonra geniş çizilmesin.
            t.Split.Size = t.Host.ClientSize;
            try { t.Split.SplitterDistance = Math.Max(80, t.Host.ClientSize.Width / 2); } catch { }
            t.Split.Panel1.Controls.Add(t.A); t.A.Dock = DockStyle.Fill;
            t.B = CreatePane(t); t.B.Dock = DockStyle.Fill;
            t.Split.Panel2.Controls.Add(t.B);
            t.Host.Controls.Add(t.Split);
            t.Host.ResumeLayout(true);
            t.B.QuietFirst = true;
            t.B.Navigate(pathB);
            UpdateMarks(t);
        }

        void DisableSplit(TabState t)
        {
            Frozen(t.Host, () => RemoveSplit(t));
        }

        void RemoveSplit(TabState t)
        {
            var keep = t.Active;
            t.Host.SuspendLayout();
            t.Split.Panel1.Controls.Remove(t.A); t.Split.Panel2.Controls.Remove(t.B);
            var other = keep == t.A ? t.B : t.A;
            t.Host.Controls.Remove(t.Split); t.Split.Dispose();
            other.Dispose();
            t.A = keep; t.A.Dock = DockStyle.Fill; t.Host.Controls.Add(t.A);
            t.B = null; t.Split = null; t.Active = t.A;
            t.Host.ResumeLayout(true);
            UpdateMarks(t); SyncChrome();
        }

        void UpdateMarks(TabState t)
        {
            bool split = t.B != null;
            t.A.SetMark(split, t.Active == t.A);
            if (split) t.B.SetMark(true, t.Active == t.B);
        }

        // ---------------------------------------------------------------- ortak durum
        List<KeyValuePair<string, string>> Segments(string full)
        {
            var l = new List<KeyValuePair<string, string>>();
            l.Add(new KeyValuePair<string, string>(Theme.L("Bu bilgisayar", "This PC"), ""));
            if (full.Length == 0) return l;
            if (full.StartsWith("\\\\"))
            {
                var parts = full.TrimStart('\\').Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                string acc = "\\";
                foreach (var part in parts) { acc += "\\" + part; l.Add(new KeyValuePair<string, string>(part, acc)); }
            }
            else
            {
                string root = Path.GetPathRoot(full);
                l.Add(new KeyValuePair<string, string>(DriveCache.LabelFor(root), root));
                string acc = root.TrimEnd('\\');
                foreach (var part in full.Substring(root.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
                { acc += "\\" + part; l.Add(new KeyValuePair<string, string>(ShellIcons.DisplayNameOf(acc), acc)); }
            }
            return l;
        }

        void SyncChrome()
        {
            var p = Pane; if (p == null) return;
            syncing = true;
            addr.SetSegments(Segments(p.CurrentFull), p.CurrentFull);
            bBack.Enabled = p.CanBack; bFwd.Enabled = p.CanFwd; bUp.Enabled = !p.IsThisPc;
            bBack.Invalidate(); bFwd.Invalidate(); bUp.Invalidate();
            if (filterBox.Value != p.Filter) filterBox.Value = p.Filter;
            UpdatePreview();
            side.Current = p.CurrentFull; side.Invalidate();
            status.Invalidate();
            Text = TitleFor(p.CurrentFull) + " - " + Theme.L("Dosya Gezgini","File Explorer");
            syncing = false;
            UpdateCmd();
        }

        void ComputeFree()
        {
            UpdateStatus();
        }

        void OnDrives()
        {
            if (IsDisposed) return;
            side.Rebuild();
            var p = Pane;
            if (p != null && p.IsThisPc) p.Refresh2();
            addr.Invalidate();
        }

        public void UpdateStatus()
        {
            var p = Pane; if (p == null) return;
            int c, sc; long ss;
            p.GetStats(out c, out sc, out ss);
            string s = c + " " + Theme.L("öğe", "items");
            if (sc > 0) s += "     " + sc + " " + Theme.L("öğe seçildi", "selected") + (ss > 0 ? "   " + Fmt.Size(ss) : "");
            status.LeftText = s; status.RightText = "";
            status.Invalidate();
        }

        void UpdateCmd()
        {
            var p = Pane;
            hasSel = p != null && p.List.SelectedIndices.Count > 0;
            archSel = false;
            if (p != null && !p.InArchive && hasSel && p.List.SelectedIndices.Count <= 50) archSel = p.SelectedItems().Any(i => i.IsArchive);
            pasteOk = FileOps.ClipHasFiles();
            UpdateStatus();
            cmd.Invalidate();
        }

        public static void EachPane(Action<FilePane> a)
        {
            foreach (var w in App.Windows.ToArray())
                foreach (var t in w.states.ToArray())
                {
                    if (t.A != null) a(t.A);
                    if (t.B != null) a(t.B);
                }
        }

        public void ResortAll() { EachPane(p => { if (p.Started) p.Resort(); }); }
        public void RebuildAllColumns() { EachPane(p => { p.BuildColumns(); p.List.Invalidate(); }); }
        public void RebuildAllSides() { foreach (var w in App.Windows.ToArray()) w.side.Rebuild(); }

        // Görünüm artık global değil: yalnızca etkin panelin (sekme/bölme) görünümünü ve o anki klasörün kaydını değiştirir.
        // Yeni panel açılınca varsayılan (Settings.ViewMode) ya da o klasörün kayıtlı görünümü kullanılır.
        void SetView(int mode)
        {
            var p = Pane;
            if (p != null) p.SetViewMode(mode);
            Settings.Save();
            status.Invalidate();
        }

        void OnTheme(object s, EventArgs e)
        {
            if (IsDisposed) return;
            BackColor = Theme.Surface; addrRow.BackColor = Theme.Surface; gap1.BackColor = Theme.Surface; gap2.BackColor = Theme.Surface;
            content.BackColor = Theme.Bg; line.BackColor = Theme.Border; line2.BackColor = Theme.Border; splitter.Invalidate(); preview.Invalidate(); previewSplitter.Invalidate();
            Theme.StyleWindow(this);
            filterBox.ApplyTheme();
            foreach (var t in states) { t.Host.BackColor = Theme.Bg; if (t.Split != null) { t.Split.BackColor = Theme.Bg; t.Split.Invalidate(); } }
            EachPane(p => { if (p.Host == this) p.ApplyTheme(); });
            foreach (var t in states) UpdateMarks(t);
            side.Rebuild(); tabs.Invalidate(); cmd.Invalidate(); status.Invalidate(); addr.Invalidate(); addrRow.Invalidate();
            foreach (Control c in addrRow.Controls) c.Invalidate();
        }

        // ---------------------------------------------------------------- işlemler
        void DoCopy(bool cut)
        {
            var p = Pane; if (p == null || p.IsThisPc) return;
            if (p.InArchive)
            {
                if (cut) return;
                var l = ExtractSelectionToTemp(p);
                if (l.Count > 0) FileOps.ClipSet(l, false);
                UpdateCmd();
                return;
            }
            var paths = p.SelectedPaths();
            if (paths.Count == 0) return;
            FileOps.ClipSet(paths, cut);
            EachPane(x => x.List.Invalidate());
            UpdateCmd();
        }

        void DoPaste()
        {
            var p = Pane;
            if (p == null || p.InArchive || p.IsThisPc) return;
            List<string> files; bool cut;
            if (!FileOps.ClipGet(out files, out cut)) return;
            PasteInto(files, p.CurrentFull, cut, true);
        }

        public void PasteInto(List<string> files, string target, bool move, bool fromClipboard = false)
        {
            if (files.Count == 0 || string.IsNullOrEmpty(target)) return;
            FileOps.CopyMove(this, files, target, move, (ok, ctx) =>
            {
                if (move && fromClipboard) { FileOps.CutPaths.Clear(); if (ok) { try { Clipboard.Clear(); } catch { } } }
                var p = Pane;
                if (p != null && !p.InArchive && string.Equals(p.CurrentFull.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    p.Reload(ctx.Results.Count > 0 ? ctx.Results[0] : null, null);
                EachPane(x => x.List.Invalidate());
                UpdateCmd();
            });
        }

        void DoDelete(bool permanent)
        {
            var p = Pane;
            if (p == null || p.InArchive || p.IsThisPc) return;
            var paths = p.SelectedPaths();
            if (paths.Count == 0) return;
            p.SuppressWatcher(2000);
            FileOps.Delete(this, paths, permanent, () => { p.SuppressWatcher(0); p.Refresh2(); });
        }

        void DoRename()
        {
            var p = Pane;
            if (p == null || p.InArchive || p.IsThisPc) return;
            if (p.List.SelectedIndices.Count > 1) BatchRename();
            else p.BeginRename();
        }

        void BatchRename()
        {
            var p = Pane; if (p == null) return;
            var paths = p.SelectedPaths();
            if (paths.Count < 2) return;
            using (var f = new BatchRenameForm(paths)) { f.ShowDialog(this); if (f.Applied) p.Refresh2(); }
        }

        void NewItem(bool folder)
        {
            var p = Pane;
            if (p == null || p.InArchive || p.IsThisPc) return;
            string name = folder ? Theme.L("Yeni klasör", "New folder") : Theme.L("Yeni Metin Belgesi.txt", "New Text Document.txt");
            string path = Path.Combine(p.CurrentFull, name);
            if (File.Exists(path) || Directory.Exists(path)) path = FileOps.UniqueName(path);
            try { if (folder) Directory.CreateDirectory(path); else File.Create(path).Dispose(); }
            catch (Exception ex) { Dialogs.Message(this, Theme.L("Oluşturulamadı", "Cannot create"), ex.Message); return; }
            string leaf = Path.GetFileName(path);
            p.Reload(leaf, () => p.BeginRename());
        }

        void DoProperties()
        {
            var p = Pane;
            if (p == null || p.InArchive) return;
            var sel = p.SelectedPaths(true);
            if (sel.Count == 0) { if (!p.IsThisPc) Native.SHObjectProperties(Handle, 2, p.CurrentFull, null); return; }
            if (sel.Count == 1) Native.SHObjectProperties(Handle, 2, sel[0], null);
            else ShellMenu.InvokeVerb(this, sel, "properties");
        }

        public void Pin(string path)
        {
            if (!Directory.Exists(path)) return;
            if (!Settings.Pinned.Any(x => string.Equals(x.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) Settings.Pinned.Add(path);
            Settings.Save(); RebuildAllSides();
        }

        void PinSelection()
        {
            var p = Pane; if (p == null) return;
            var d = p.SelectedItems().Where(i => i.IsDir && i.Kind == 0).ToList();
            if (d.Count == 0) Pin(p.CurrentFull); else foreach (var i in d) Pin(i.FullPath);
        }

        void DoZip(List<string> paths)
        {
            var p = Pane;
            if (p == null || paths.Count == 0 || p.InArchive || p.IsThisPc) return;
            string baseName = paths.Count == 1 ? Path.GetFileNameWithoutExtension(paths[0].TrimEnd('\\')) : Path.GetFileName(p.CurrentFull.TrimEnd('\\'));
            if (string.IsNullOrEmpty(baseName)) baseName = Theme.L("Arsiv","Archive");
            string zip = Path.Combine(p.CurrentFull, baseName + ".zip");
            if (File.Exists(zip)) zip = FileOps.UniqueName(zip);
            FileOps.CreateZip(this, paths, zip, (ok, c) => { if (ok && Pane == p) p.Reload(Path.GetFileName(zip), null); });
        }

        static string FolderNameFor(string archive)
        {
            string n = Path.GetFileNameWithoutExtension(archive);
            if (n.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            return n;
        }

        string PickFolder()
        {
            var p = Pane;
            using (var d = new FolderPicker(p != null && !p.InArchive ? p.CurrentFull : ""))
                return d.ShowDialog(this) == DialogResult.OK ? d.Selected : null;
        }

        void ExtractDefault()
        {
            var p = Pane; if (p == null) return;
            if (p.InArchive) { ExtractFromArchive(!hasSel, 1); return; }
            var arcs = p.SelectedItems().Where(i => i.IsArchive).Select(i => i.FullPath).ToList();
            if (arcs.Count > 0) ExtractFiles(arcs, 1);
        }

        // mode: 0 = yanına/buraya, 1 = adlı klasöre, 2 = konum seç
        void ExtractFiles(List<string> archives, int mode)
        {
            var p = Pane; if (p == null) return;
            string chosen = mode == 2 ? PickFolder() : null;
            if (mode == 2 && chosen == null) return;
            var queue = new Queue<string>(archives);
            Action next = null;
            next = () =>
            {
                if (queue.Count == 0) { if (Pane == p && !p.InArchive) p.Refresh2(); return; }
                string a = queue.Dequeue();
                string dest = mode == 0 ? Path.GetDirectoryName(a) : mode == 2 ? chosen : Path.Combine(Path.GetDirectoryName(a), FolderNameFor(a));
                if (mode == 1 && Directory.Exists(dest)) dest = FileOps.UniqueName(dest);
                FileOps.ExtractArchive(this, a, null, null, "", dest, (ok, c) => { if (ok) next(); });
            };
            next();
        }

        // allIn: tümü / seçilenler; mode: 0 = arşivin yanına, 1 = adlı klasör, 2 = konum seç
        void ExtractFromArchive(bool all, int mode)
        {
            var p = Pane;
            if (p == null || !p.InArchive) return;
            string arc = p.Arc.FilePath, pw = p.Arc.Password;
            var sel = p.SelectedItems();
            List<string> keys = (all || sel.Count == 0) ? null : sel.Select(i => i.ArcKey).ToList();
            string bd = keys == null ? "" : p.ArcInner;
            string dest;
            if (mode == 2) { dest = PickFolder(); if (dest == null) return; }
            else if (mode == 1) { dest = Path.Combine(Path.GetDirectoryName(arc), FolderNameFor(arc)); if (Directory.Exists(dest)) dest = FileOps.UniqueName(dest); }
            else dest = Path.GetDirectoryName(arc);
            FileOps.ExtractArchive(this, arc, pw, keys, bd, dest, null);
        }

        public List<string> ExtractSelectionToTemp(FilePane p)
        {
            var res = new List<string>();
            if (p.Arc == null) return res;
            var sel = p.SelectedItems();
            if (sel.Count == 0) return res;
            try
            {
                string root = FileOps.TempRootFor(p.Arc.FilePath);
                Directory.CreateDirectory(root);
                using (var h = ArchiveHandle.Open(p.Arc.FilePath, p.Arc.Password))
                {
                    var ctx = new JobCtx(null, this) { ConflictAll = Conflict.Overwrite };
                    h.Extract(sel.Select(i => i.ArcKey).ToList(), p.ArcInner, root, ctx);
                }
                foreach (var i in sel) res.Add(Path.Combine(root, i.Name));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Dialogs.Message(this, Theme.L("Ayıklanamadı", "Extraction failed"), ex.Message); }
            return res;
        }

        public void OpenFromArchive(FilePane p, List<FileItem> files)
        {
            if (p.Arc == null || files.Count == 0) return;
            string arc = p.Arc.FilePath, pw = p.Arc.Password, inner = p.ArcInner;
            string root = FileOps.TempRootFor(arc);
            var keys = files.Take(10).Select(f => f.ArcKey).ToList();
            var names = files.Take(10).Select(f => f.Name).ToList();
            FileOps.ExtractArchive(this, arc, pw, keys, inner, root, (ok, c) =>
            {
                if (ok) foreach (var n in names) FileOps.OpenPath(Path.Combine(root, n));
            }, Conflict.Overwrite);
        }

        void ShowSettings()
        {
            using (var f = new SettingsForm())
            {
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    Theme.Reload(true);
                    EachPane(p => { if (p.Started) p.Refresh2(); });
                }
            }
        }

        // ---------------------------------------------------------------- pencere
        public void BringFront()
        {
            if (WindowState == FormWindowState.Minimized) Native.ShowWindow(Handle, 9);
            Show(); Activate();
            Native.SetForegroundWindow(Handle);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleWindow(this); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            SaveSession();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { if (saveTimer != null) { saveTimer.Stop(); saveTimer.Dispose(); } } catch { }
            Theme.Changed -= OnTheme; DriveCache.Changed -= OnDrives;
            base.OnFormClosed(e);
            App.WindowClosed(this);
        }

        protected override void WndProc(ref Message m)
        {
            GuardBefore(ref m);
            if (m.Msg == 0x02E0) // WM_DPICHANGED: başka DPI'lı monitöre taşındı; Windows önerilen konumu lParam'da verir
            {
                float ns = ((int)((long)m.WParam & 0xFFFF)) / 96f;
                var rc = (Native.RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                ApplyScale(ns, Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom));
                m.Result = IntPtr.Zero;
                // Liste denetimi DPI değişiminde sütunları kendi de ölçekler; kayıtlı genişlikleri yeniden uygula.
                BeginInvoke((Action)RestoreColumns);
                GuardAfter(0x0047);
                return;
            }
            if (m.Msg == 0x0014) // WM_ERASEBKGND: beyaz yanıp sönmeyi engelle
            {
                using (var g = Graphics.FromHdc(m.WParam))
                    g.Clear(Theme.Surface);
                m.Result = (IntPtr)1;
                return;
            }
            if (m.Msg == Native.WM_INITMENUPOPUP || m.Msg == Native.WM_DRAWITEM || m.Msg == Native.WM_MEASUREITEM || m.Msg == Native.WM_MENUCHAR)
                if (ShellMenu.HandleMsg(ref m)) return;
            base.WndProc(ref m);
            GuardAfter(m.Msg);
        }

        bool TextFocused()
        {
            Control c = ActiveControl;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            return c is TextBox;
        }

        void TogglePreview(object sender)
        {
            Settings.ShowPreview = !Settings.ShowPreview;
            preview.Visible = Settings.ShowPreview;
            previewSplitter.Visible = Settings.ShowPreview;
            Settings.Save();
            if (Settings.ShowPreview) UpdatePreview();
        }

        void UpdatePreview()
        {
            if (preview == null || !preview.Visible) return;
            var p = Pane;
            if (p == null) { preview.SetItem(null, null); return; }
            var sel = p.SelectedItems();
            preview.SetItem(sel.Count > 0 ? sel[0] : null, sel);
        }

        void DoUndo()
        {
            if (!FileOps.CanUndo) return;
            int failed = FileOps.Undo();
            EachPane(x => x.Refresh2());
            UpdateCmd();
            if (failed > 0) Dialogs.Message(this, Theme.L("Geri al", "Undo"), failed + Theme.L(" öğe geri alınamadı.", " item(s) could not be undone."));
        }


        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            var p = Pane;
            switch (k)
            {
                case Keys.Control | Keys.T: AddTab("", null, true); return true;
                case Keys.Control | Keys.W: CloseTab(tabs.Active); return true;
                case Keys.Control | Keys.Tab: NextTab(1); return true;
                case Keys.Control | Keys.Shift | Keys.Tab: NextTab(-1); return true;
                case Keys.Control | Keys.Shift | Keys.T: ReopenClosed(); return true;
                case Keys.Control | Keys.N: App.Open(p != null ? p.CurrentFull : ""); return true;
                case Keys.Alt | Keys.Left: if (p != null) p.Back(); return true;
                case Keys.Alt | Keys.Right: if (p != null) p.Forward(); return true;
                case Keys.Alt | Keys.Up: if (p != null) p.Up(); return true;
                case Keys.F5: if (p != null) p.Refresh2(); return true;
                case Keys.Control | Keys.L:
                case Keys.Alt | Keys.D:
                case Keys.F4: addr.BeginEdit(); return true;
                case Keys.Control | Keys.F:
                case Keys.Control | Keys.E:
                case Keys.F3: filterBox.Box.Focus(); filterBox.Box.SelectAll(); return true;
                case Keys.Control | Keys.Shift | Keys.N: NewItem(true); return true;
                case Keys.Control | Keys.Shift | Keys.D: ToggleSplit(); return true;
                case Keys.Control | Keys.D1: case Keys.Control | Keys.D2: case Keys.Control | Keys.D3: case Keys.Control | Keys.D4: case Keys.Control | Keys.D5:
                case Keys.Control | Keys.D6: case Keys.Control | Keys.D7: case Keys.Control | Keys.D8:
                    SelectTab((int)(k & Keys.KeyCode) - (int)Keys.D1); return true;
                case Keys.Control | Keys.D9: SelectTab(tabs.Tabs.Count - 1); return true;
                case Keys.Control | Keys.Z:
                    if (TextFocused()) return base.ProcessCmdKey(ref msg, k); // yazı kutusunda yazıyı geri al
                    DoUndo(); return true;
                case Keys.Alt | Keys.P: TogglePreview(null); return true;
            }
            if (!TextFocused())
            {
                switch (k)
                {
                    case Keys.Back: if (p != null) p.Up(); return true;
                    case Keys.F2: DoRename(); return true;
                    case Keys.Delete: DoDelete(false); return true;
                    case Keys.Shift | Keys.Delete: DoDelete(true); return true;
                    case Keys.Control | Keys.C: DoCopy(false); return true;
                    case Keys.Control | Keys.X: DoCopy(true); return true;
                    case Keys.Control | Keys.V: DoPaste(); return true;
                    case Keys.Control | Keys.A: if (p != null) p.SelectAll(); return true;
                    case Keys.Alt | Keys.Enter: DoProperties(); return true;
                }
            }
            return base.ProcessCmdKey(ref msg, k);
        }
    }
}
