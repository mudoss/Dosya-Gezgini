using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    class BaseDialog : Form
    {
        public BaseDialog(string title, int w)
        {
            Text = title; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; Font = Theme.UI; BackColor = Theme.Surface; ForeColor = Theme.Text;
            ClientSize = new Size(Theme.S(w), Theme.S(120));
            Icon = App.AppIcon;
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleWindow(this); }
    }

    static class Dialogs
    {
        static Form Safe(Form f) { return (f != null && !f.IsDisposed && f.Visible) ? f : null; }

        // Düğme sırası: dizi indeksi döner, kapatılırsa -1
        public static int Choice(Form owner, string title, string msg, string[] buttons, int defIndex, string checkText, out bool isChecked)
        {
            int result = -1; bool chk = false;
            using (var d = new BaseDialog(title, 460))
            {
                int m = Theme.S(20);
                var lbl = new Label { Left = m, Top = m, AutoSize = true, MaximumSize = new Size(d.ClientSize.Width - 2 * m, 0), Text = msg, ForeColor = Theme.Text, UseMnemonic = false };
                d.Controls.Add(lbl);
                int y = lbl.PreferredHeight + m + Theme.S(14);
                CheckRow cr = null;
                if (checkText != null) { cr = new CheckRow { Left = m, Top = y, Width = d.ClientSize.Width - 2 * m, Text = checkText }; d.Controls.Add(cr); y += cr.Height + Theme.S(6); }
                y += Theme.S(6);
                int x = d.ClientSize.Width - m;
                PushButton defBtn = null;
                for (int i = buttons.Length - 1; i >= 0; i--)
                {
                    int idx = i;
                    int w = PushButton.WidthFor(buttons[i]);
                    var b = new PushButton { Text = buttons[i], Width = w, Left = x - w, Top = y, Primary = i == defIndex };
                    b.Click += (s, e) => { result = idx; d.Close(); };
                    d.Controls.Add(b); x -= w + Theme.S(8);
                    if (i == defIndex) defBtn = b;
                }
                d.ClientSize = new Size(d.ClientSize.Width, y + Theme.S(32) + m);
                if (defBtn != null) { d.AcceptButton = defBtn; defBtn.Select(); }
                d.KeyPreview = true;
                d.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { result = -1; d.Close(); } };
                var o = Safe(owner);
                if (o != null) d.ShowDialog(o); else { d.StartPosition = FormStartPosition.CenterScreen; d.ShowDialog(); }
                if (cr != null) chk = cr.Checked;
            }
            isChecked = chk;
            return result;
        }

        public static void Message(Form owner, string title, string msg)
        {
            bool c;
            Choice(owner, title, msg, new[] { Theme.L("Tamam", "OK") }, 0, null, out c);
        }

        public static Conflict AskConflict(Form owner, string src, string dst, out bool all)
        {
            string si = "", di = "";
            try
            {
                if (File.Exists(src)) { var f = new FileInfo(src); si = Fmt.Size(f.Length) + ", " + f.LastWriteTime.ToString("g"); }
                if (File.Exists(dst)) { var f = new FileInfo(dst); di = Fmt.Size(f.Length) + ", " + f.LastWriteTime.ToString("g"); }
            }
            catch { }
            string msg = Theme.L("Hedefte \"" + Path.GetFileName(dst) + "\" adlı bir öğe zaten var.", "An item named \"" + Path.GetFileName(dst) + "\" already exists in the destination.");
            if (si.Length > 0 || di.Length > 0) msg += "\n\n" + Theme.L("Kaynak: ", "Source: ") + si + "\n" + Theme.L("Hedef:  ", "Target: ") + di;
            int r = Choice(owner, Theme.L("Çakışma", "Conflict"), msg,
                new[] { Theme.L("Üzerine yaz", "Replace"), Theme.L("Atla", "Skip"), Theme.L("İkisini de tut", "Keep both"), Theme.L("İptal", "Cancel") }, 1,
                Theme.L("Sonraki tüm çakışmalar için uygula", "Apply to all remaining conflicts"), out all);
            switch (r) { case 0: return Conflict.Overwrite; case 1: return Conflict.Skip; case 2: return Conflict.KeepBoth; default: all = false; return Conflict.Ask; }
        }

        public static string Input(Form owner, string title, string prompt, string initial, bool password)
        {
            string result = null;
            using (var d = new BaseDialog(title, 420))
            {
                int m = Theme.S(20);
                var lbl = new Label { Left = m, Top = m, AutoSize = true, MaximumSize = new Size(d.ClientSize.Width - 2 * m, 0), Text = prompt };
                d.Controls.Add(lbl);
                var tf = new TextField(null, null) { Left = m, Top = lbl.PreferredHeight + m + Theme.S(10), Width = d.ClientSize.Width - 2 * m };
                tf.Box.UseSystemPasswordChar = password; tf.Value = initial ?? "";
                d.Controls.Add(tf);
                int y = tf.Bottom + Theme.S(16);
                string okT = Theme.L("Tamam", "OK"), canT = Theme.L("İptal", "Cancel");
                int wOk = PushButton.WidthFor(okT), wCan = PushButton.WidthFor(canT);
                var ok = new PushButton { Text = okT, Width = wOk, Left = d.ClientSize.Width - m - wOk, Top = y, Primary = true };
                var cancel = new PushButton { Text = canT, Width = wCan, Left = ok.Left - Theme.S(8) - wCan, Top = y };
                ok.Click += (s, e) => { result = tf.Value; d.Close(); };
                cancel.Click += (s, e) => d.Close();
                d.Controls.Add(ok); d.Controls.Add(cancel);
                d.AcceptButton = ok; d.CancelButton = cancel;
                d.ClientSize = new Size(d.ClientSize.Width, y + Theme.S(32) + m);
                d.Shown += (s, e) => { tf.Box.Focus(); tf.Box.SelectAll(); };
                var o = Safe(owner);
                if (o != null) d.ShowDialog(o); else { d.StartPosition = FormStartPosition.CenterScreen; d.ShowDialog(); }
            }
            return result;
        }
    }

    // ------------------------------------------------------------------ klasör seçici (uygulamanın kendi teması)
    class FolderPicker : BaseDialog
    {
        class Ent { public string Text, Path, Glyph; public override string ToString() { return Text; } }
        string cur = "";
        TextField path; ListBox list; GlyphButton up;
        public string Selected;

        public FolderPicker(string start) : base(Theme.L("Klasör seç", "Choose folder"), 560)
        {
            int m = Theme.S(18), w = Theme.S(560) - 2 * m;
            ClientSize = new Size(Theme.S(560), Theme.S(480));
            up = new GlyphButton("\uE74A") { Left = m, Top = m };
            path = new TextField("\uE8B7", null) { Left = m + Theme.S(46), Top = m + Theme.S(3), Width = w - Theme.S(46) };
            list = new ListBox { Left = m, Top = m + Theme.S(52), Width = w, Height = Theme.S(480) - 2 * m - Theme.S(52) - Theme.S(48), DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Theme.S(34), BorderStyle = BorderStyle.None, BackColor = Theme.Bg, ForeColor = Theme.Text, IntegralHeight = false };
            list.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                var it = (Ent)list.Items[e.Index];
                var g = e.Graphics; bool sel = (e.State & DrawItemState.Selected) != 0;
                using (var b = new SolidBrush(sel ? Theme.Sel : Theme.Bg)) g.FillRectangle(b, e.Bounds);
                Theme.DrawGlyph(g, it.Glyph, new Rectangle(e.Bounds.X + Theme.S(8), e.Bounds.Y, Theme.S(28), e.Bounds.Height), Theme.AccentText, Theme.GlyphMid);
                Theme.DrawText(g, it.Text, new Rectangle(e.Bounds.X + Theme.S(44), e.Bounds.Y, e.Bounds.Width - Theme.S(52), e.Bounds.Height), Theme.Text, 0);
            };
            list.DoubleClick += (s, e) => { var it = list.SelectedItem as Ent; if (it != null) Go(it.Path); };
            list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { var it = list.SelectedItem as Ent; if (it != null) Go(it.Path); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Back) { GoUp(); e.Handled = true; }
            };
            path.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; string t = path.Value.Trim().Trim('"'); if (Directory.Exists(t)) Go(t); }
            };
            up.Click += (s, e) => GoUp();
            int by = ClientSize.Height - m - Theme.S(28);
            string okT = Theme.L("Klasörü seç", "Select folder"), canT = Theme.L("İptal", "Cancel"), nfT = Theme.L("Yeni klasör", "New folder");
            int wOk = PushButton.WidthFor(okT), wCan = PushButton.WidthFor(canT), wNf = PushButton.WidthFor(nfT);
            var ok = new PushButton { Text = okT, Width = wOk, Left = ClientSize.Width - m - wOk, Top = by, Primary = true };
            var cancel = new PushButton { Text = canT, Width = wCan, Left = ok.Left - Theme.S(8) - wCan, Top = by };
            var nf = new PushButton { Text = nfT, Width = wNf, Left = m, Top = by };
            ok.Click += (s, e) =>
            {
                var it = list.SelectedItem as Ent;
                Selected = it != null ? it.Path : (cur.Length > 0 ? cur : null);
                if (Selected != null) { DialogResult = DialogResult.OK; Close(); }
            };
            cancel.Click += (s, e) => Close();
            nf.Click += (s, e) =>
            {
                if (cur.Length == 0) return;
                string n = Dialogs.Input(this, Theme.L("Yeni klasör", "New folder"), Theme.L("Klasör adı:", "Folder name:"), Theme.L("Yeni klasör", "New folder"), false);
                if (string.IsNullOrWhiteSpace(n)) return;
                try { string p = Path.Combine(cur, n.Trim()); Directory.CreateDirectory(p); Go(cur); SelectPath(p); }
                catch (Exception ex) { Dialogs.Message(this, Theme.L("Oluşturulamadı", "Cannot create"), ex.Message); }
            };
            Controls.Add(up); Controls.Add(path); Controls.Add(list); Controls.Add(nf); Controls.Add(cancel); Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;
            Go(!string.IsNullOrEmpty(start) && Directory.Exists(start) ? start : "");
        }

        void SelectPath(string p)
        {
            for (int i = 0; i < list.Items.Count; i++) if (string.Equals(((Ent)list.Items[i]).Path, p, StringComparison.OrdinalIgnoreCase)) { list.SelectedIndex = i; break; }
        }

        void GoUp()
        {
            if (cur.Length == 0) return;
            string parent = Path.GetDirectoryName(cur.TrimEnd('\\'));
            Go(parent ?? "");
        }

        void Go(string p)
        {
            cur = p; path.Value = p;
            list.BeginUpdate(); list.Items.Clear();
            try
            {
                if (p.Length == 0)
                    foreach (var d in DriveCache.Snapshot()) list.Items.Add(new Ent { Text = d.Label, Path = d.Root, Glyph = "\uEDA2" });
                else
                {
                    var dirs = new List<string>();
                    foreach (var f in Lister.List(p, Settings.ShowHidden, false)) if (f.IsDir) dirs.Add(f.FullPath);
                    dirs.Sort((a, b) => Native.StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b)));
                    foreach (var f in dirs) list.Items.Add(new Ent { Text = Path.GetFileName(f), Path = f, Glyph = "\uE8B7" });
                }
            }
            catch { }
            list.EndUpdate();
            up.Enabled = p.Length > 0; up.Invalidate();
        }
    }

    // ------------------------------------------------------------------ toplu yeniden adlandırma
    class BatchRenameForm : BaseDialog
    {
        List<string> paths; SegmentPicker mode; TextField find, repl, tmpl, start; CheckRow keepExt; ListView prev;
        PushButton ok;
        public bool Applied;

        public BatchRenameForm(List<string> paths) : base(Theme.L("Toplu yeniden adlandır", "Batch rename"), 560)
        {
            this.paths = paths;
            int m = Theme.S(20), w = ClientSize.Width - 2 * m, y = m;
            mode = new SegmentPicker { Left = m, Top = y, Width = w, Options = new[] { Theme.L("Bul ve değiştir", "Find and replace"), Theme.L("Numaralandır", "Number") } };
            Controls.Add(mode); y += mode.Height + Theme.S(14);
            find = Row(Theme.L("Bul", "Find"), ref y, m, w); repl = Row(Theme.L("Şununla değiştir", "Replace with"), ref y, m, w);
            tmpl = Row(Theme.L("Şablon  ({ad} = eski ad, {n} = sıra)", "Template  ({ad} = old name, {n} = number)"), ref y, m, w);
            tmpl.Value = "{ad} ({n})";
            start = Row(Theme.L("Başlangıç numarası", "Start number"), ref y, m, w); start.Value = "1";
            keepExt = new CheckRow { Left = m, Top = y, Width = w, Text = Theme.L("Uzantıyı koru", "Keep extension"), Checked = true };
            Controls.Add(keepExt); y += keepExt.Height + Theme.S(8);
            prev = new ListView { Left = m, Top = y, Width = w, Height = Theme.S(170), View = View.Details, FullRowSelect = true, BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable, BackColor = Theme.Bg, ForeColor = Theme.Text };
            prev.Columns.Add(Theme.L("Eski ad", "Old name"), w / 2 - Theme.S(8)); prev.Columns.Add(Theme.L("Yeni ad", "New name"), w / 2 - Theme.S(8));
            Controls.Add(prev); y += prev.Height + Theme.S(14);
            string okT = Theme.L("Yeniden adlandır", "Rename"), canT = Theme.L("İptal", "Cancel");
            int wOk = PushButton.WidthFor(okT), wCan = PushButton.WidthFor(canT);
            ok = new PushButton { Text = okT, Width = wOk, Left = ClientSize.Width - m - wOk, Top = y, Primary = true };
            var cancel = new PushButton { Text = canT, Width = wCan, Left = ok.Left - Theme.S(8) - wCan, Top = y };
            ok.Click += (s, e) => Apply(); cancel.Click += (s, e) => Close();
            Controls.Add(ok); Controls.Add(cancel); CancelButton = cancel;
            ClientSize = new Size(ClientSize.Width, y + Theme.S(32) + m);
            mode.SelectedChanged += (s, e) => Refresh2();
            foreach (var t in new[] { find, repl, tmpl, start }) t.Box.TextChanged += (s, e) => Refresh2();
            keepExt.CheckedChanged += (s, e) => Refresh2();
            Refresh2();
        }

        TextField Row(string label, ref int y, int m, int w)
        {
            var l = new Label { Left = m, Top = y, AutoSize = true, Text = label, ForeColor = Theme.Dim };
            Controls.Add(l); y += Theme.S(20);
            var t = new TextField(null, null) { Left = m, Top = y, Width = w };
            Controls.Add(t); y += t.Height + Theme.S(8);
            return t;
        }

        List<string> NewNames()
        {
            var res = new List<string>();
            bool num = mode.Selected == 1;
            int n0; if (!int.TryParse(start.Value, out n0)) n0 = 1;
            for (int i = 0; i < paths.Count; i++)
            {
                string name = Path.GetFileName(paths[i]);
                bool isDir = Directory.Exists(paths[i]);
                string ext = "", stem = name;
                if (keepExt.Checked && !isDir) { ext = Path.GetExtension(name); stem = Path.GetFileNameWithoutExtension(name); }
                string ns;
                if (num) ns = tmpl.Value.Replace("{ad}", stem).Replace("{n}", (n0 + i).ToString());
                else ns = find.Value.Length > 0 ? stem.Replace(find.Value, repl.Value) : stem;
                res.Add(ns + ext);
            }
            return res;
        }

        void Refresh2()
        {
            bool num = mode.Selected == 1;
            find.Visible = repl.Visible = !num;
            foreach (Control c in Controls) { }
            tmpl.Visible = start.Visible = num;
            prev.BeginUpdate(); prev.Items.Clear();
            var nn = NewNames();
            for (int i = 0; i < paths.Count; i++) { var it = new ListViewItem(Path.GetFileName(paths[i])); it.SubItems.Add(nn[i]); prev.Items.Add(it); }
            prev.EndUpdate();
        }

        void Apply()
        {
            var nn = NewNames();
            var bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < nn.Count; i++)
                if (nn[i].Length == 0 || nn[i].IndexOfAny(bad) >= 0) { Dialogs.Message(this, Text, Theme.L("Geçersiz bir ad oluşuyor: ", "Invalid name: ") + nn[i]); return; }
            if (nn.Distinct(StringComparer.OrdinalIgnoreCase).Count() != nn.Count) { Dialogs.Message(this, Text, Theme.L("Bazı yeni adlar birbiriyle aynı.", "Some new names are identical.")); return; }
            var tmp = new List<string>();
            var final = new string[paths.Count];
            try
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    string old = Path.GetFileName(paths[i]);
                    if (old == nn[i]) { tmp.Add(null); continue; }
                    string t = Path.Combine(Path.GetDirectoryName(paths[i]), "~dg" + i + "~" + Guid.NewGuid().ToString("N").Substring(0, 6));
                    if (Directory.Exists(paths[i])) Directory.Move(paths[i], t); else File.Move(paths[i], t);
                    tmp.Add(t);
                }
                for (int i = 0; i < paths.Count; i++)
                {
                    if (tmp[i] == null) continue;
                    string dst = Path.Combine(Path.GetDirectoryName(paths[i]), nn[i]);
                    if (File.Exists(dst) || Directory.Exists(dst)) dst = FileOps.UniqueName(dst);
                    if (Directory.Exists(tmp[i])) Directory.Move(tmp[i], dst); else File.Move(tmp[i], dst);
                    final[i] = dst;
                }
                if (tmp.Any(x => x != null))
                {
                    var ue = new FileOps.UndoEntry { Kind = FileOps.UndoKind.Rename };
                    for (int i = 0; i < paths.Count; i++)
                    {
                        if (tmp[i] == null) continue;
                        ue.Pairs.Add(final[i] + "|" + paths[i]);
                    }
                    FileOps.PushUndo(ue);
                }
                Applied = true; Close();
            }
            catch (Exception ex)
            {
                // Yarıda kalırsa dosyalar geçici "~dg..." adlarıyla kalmasın: eski adlarına döndür.
                // Önce yeni adını almış olanlar geçici ada çekilir, sonra hepsi eski adına.
                for (int i = 0; i < tmp.Count; i++)
                    if (final[i] != null) { try { if (Directory.Exists(final[i])) Directory.Move(final[i], tmp[i]); else File.Move(final[i], tmp[i]); } catch { } }
                for (int i = 0; i < tmp.Count; i++)
                    if (tmp[i] != null) { try { if (Directory.Exists(tmp[i])) Directory.Move(tmp[i], paths[i]); else File.Move(tmp[i], paths[i]); } catch { } }
                Dialogs.Message(this, Text, ex.Message);
            }
        }
    }

    // ------------------------------------------------------------------ ayarlar
    class SettingsForm : BaseDialog
    {
        public SettingsForm() : base(Theme.L("Ayarlar", "Settings"), 480)
        {
            int m = Theme.S(22), w = ClientSize.Width - 2 * m, y = m;
            Controls.Add(new Label { Left = m, Top = y, AutoSize = true, Text = Theme.L("Pencere stili", "Window style"), ForeColor = Theme.Dim }); y += Theme.S(22);
            var style = new SegmentPicker { Left = m, Top = y, Width = w, Options = new[] { Theme.L("Otomatik", "Automatic"), "Windows 10", "Windows 11" }, Selected = Settings.Style };
            Controls.Add(style); y += style.Height + Theme.S(6);
            Controls.Add(new Label { Left = m, Top = y, AutoSize = true, Text = Theme.L("Dil", "Language"), ForeColor = Theme.Dim }); y += Theme.S(22);
            var lang = new SegmentPicker { Left = m, Top = y, Width = w, Options = new[] { Theme.L("Otomatik", "Automatic"), Theme.L("Türkçe", "Turkish"), Theme.L("İngilizce", "English") }, Selected = Settings.Language };
            Controls.Add(lang); y += lang.Height + Theme.S(6);
            Controls.Add(new Label { Left = m, Top = y, Width = w, Height = Theme.S(36), Text = Theme.L("Renk modu ve vurgu rengi Windows ayarlarından alınır.", "Colour mode and accent colour follow Windows."), ForeColor = Theme.Dim });
            y += Theme.S(40);
            Func<string, bool, CheckRow> chk = (t, v) => { var c = new CheckRow { Left = m, Top = y, Width = w, Text = t, Checked = v }; Controls.Add(c); y += c.Height; return c; };
            var cHidden = chk(Theme.L("Gizli dosya ve klasörleri göster", "Show hidden files and folders"), Settings.ShowHidden);
            var cExt = chk(Theme.L("Dosya uzantılarını göster", "Show file extensions"), Settings.ShowExt);
            var cSize = chk(Theme.L("Klasör boyutlarını hesapla", "Calculate folder sizes"), Settings.FolderSizes);
            var cRestore = chk(Theme.L("Açılışta son sekmeleri geri yükle", "Restore last tabs on start"), Settings.RestoreTabs);
            var cTab = chk(Theme.L("Dışarıdan açılan klasörleri yeni sekmede aç", "Open folders from other apps in a new tab"), Settings.OpenInNewTab);
            var cRes = chk(Theme.L("Hızlı açılış için arka planda hazır bekle", "Stay ready in background for instant start"), Settings.Resident);
            var cDef = chk(Theme.L("Varsayılan dosya yöneticisi olarak kullan", "Use as default file manager"), Settings.DefaultExplorer);
            var cIcons = chk(Theme.L("Windows kabuk simgelerini kullan (rustyfiles gibi)", "Use Windows shell icons (like rustyfiles)"), !Settings.AppIcons);
            var cThumb = chk(Theme.L("Resim, video ve müzik küçük resimlerini göster", "Show image, video and music thumbnails"), Settings.Thumbnails);
            var cMenu = chk(Theme.L("Gezgin'in kendi sağ tık menüsünü kullan (Shift: Windows menüsü)", "Use built-in right-click menu (Shift: Windows menu)"), Settings.CleanShellMenu);
            var cSc = chk(Theme.L("SharpCompress için açılışta otomatik güncelleme denetle", "Auto-check for SharpCompress updates on start"), Settings.ScAuto);
            // Düğme satırı biraz aşağıda durur; alttaki boşluk azaltılarak pencere boyu aynı kalır.
            int shift = Theme.S(22);
            y += Theme.S(14) + shift;
            // Düğmelerin hepsi aynı satırda ve aynı yükseklikte: solda Güncelle, sağda İptal ve Kaydet.
            // Sürüm yazısı bu satırın hemen altında, pencerenin sol alt köşesinde durur.
            string saveT = Theme.L("Kaydet", "Save"), canT = Theme.L("İptal", "Cancel");
            int wSave = PushButton.WidthFor(saveT), wCan = PushButton.WidthFor(canT);
            string updT = Theme.L("Güncelle", "Update"), waitT = Theme.L("Denetleniyor...", "Checking...");
            string verCap = Theme.L("Sürüm: ", "Version: ");
            int verFullW = Theme.TextW(verCap) + Theme.S(2) + Theme.TextW(Updater.CurrentVersion());
            Func<int, int> centerVer = bw => Math.Max(Theme.S(4), m + (verFullW - bw) / 2);
            var scBtn = new PushButton { Text = updT, Width = PushButton.WidthFor(updT), Left = centerVer(PushButton.WidthFor(updT)), Top = y };
            var ok = new PushButton { Text = saveT, Width = wSave, Left = ClientSize.Width - m - wSave, Top = y, Primary = true };
            var cancel = new PushButton { Text = canT, Width = wCan, Left = ok.Left - Theme.S(8) - wCan, Top = y };
            Controls.Add(scBtn);
            y += ok.Height + Theme.S(2);
            var scLbl = new Label { Left = m, Top = y, Width = Theme.TextW(verCap) + Theme.S(2), Height = Theme.S(18), Text = verCap, ForeColor = Theme.Dim };
            var verLbl = new Label { Left = m + Theme.TextW(verCap) + Theme.S(2), Top = y, Width = Theme.S(160), Height = Theme.S(18), Text = Updater.CurrentVersion(), ForeColor = Theme.Dark ? Color.FromArgb(255, 90, 170, 255) : Color.FromArgb(255, 0, 102, 204) };
            Controls.Add(scLbl); Controls.Add(verLbl);
            scBtn.Click += (s2, e2) =>
            {
                scBtn.Enabled = false; scBtn.Text = waitT; scBtn.Width = PushButton.WidthFor(waitT); scBtn.Left = centerVer(scBtn.Width);
                var owner = this;
                Updater.CheckNow(owner, (msg, ok2) =>
                {
                    scBtn.Enabled = true; scBtn.Text = updT; scBtn.Width = PushButton.WidthFor(updT);
                    verLbl.Text = Updater.CurrentVersion();
                    verFullW = Theme.TextW(verCap) + Theme.S(2) + Theme.TextW(verLbl.Text);
                    scBtn.Left = centerVer(scBtn.Width);
                    Dialogs.Message(owner, Theme.L("Güncelleme", "Update"), msg);
                });
            };
            cancel.Click += (s, e) => Close();
            int oldLang = Settings.Language;
            ok.Click += (s, e) =>
            {
                Settings.Style = style.Selected; Settings.Language = lang.Selected; Settings.ShowHidden = cHidden.Checked; Settings.ShowExt = cExt.Checked;
                Settings.FolderSizes = cSize.Checked; Settings.RestoreTabs = cRestore.Checked; Settings.OpenInNewTab = cTab.Checked;
                Settings.Resident = cRes.Checked; Settings.DefaultExplorer = cDef.Checked; Settings.CleanShellMenu = cMenu.Checked; Settings.ScAuto = cSc.Checked;                 Settings.AppIcons = !cIcons.Checked; Settings.Thumbnails = cThumb.Checked;
                Settings.Save();
                Registration.Sync();
                if (Settings.Language != oldLang) { Application.Restart(); return; }
                DialogResult = DialogResult.OK; Close();
            };
            Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
            ClientSize = new Size(ClientSize.Width, y + Theme.S(24) + m - shift);
        }
    }
}
