using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    enum Conflict { Ask, Overwrite, Skip, KeepBoth }

    static class Fmt
    {
        public static string Size(long b)
        {
            if (b < 0) return "";
            if (b < 1024) return b + " B";
            double v = b / 1024.0; string[] u = { "KB", "MB", "GB", "TB" };
            int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return (v >= 100 ? v.ToString("0") : v >= 10 ? v.ToString("0.#") : v.ToString("0.##")) + " " + u[i];
        }
        public static string Time(double sec)
        {
            if (sec < 0 || double.IsInfinity(sec) || double.IsNaN(sec)) return "";
            int s = (int)Math.Ceiling(sec);
            if (s < 60) return s + " " + Theme.L("sn", "sec");
            if (s < 3600) return (s / 60) + " " + Theme.L("dk", "min") + " " + (s % 60) + " " + Theme.L("sn", "sec");
            return (s / 3600) + " " + Theme.L("sa", "h") + " " + ((s % 3600) / 60) + " " + Theme.L("dk", "min");
        }
        public static string Date(DateTime d) { return d == DateTime.MinValue ? "" : d.ToString("g"); }
    }

    class JobCtx
    {
        public ProgressForm UI; public Form Owner;
        long total, done; int filesDone;
        public string Current = "";
        public volatile bool Cancel, Scanning = true;
        public ManualResetEvent Run = new ManualResetEvent(true);
        public Conflict ConflictAll = Conflict.Ask;
        public List<string> Results = new List<string>();
        // Geri alma kaydı: yalnızca bu işlemin gerçekten yaptıkları
        public List<string> Moved = new List<string>();    // yeni|eski
        public List<string> Created = new List<string>();  // kopyalamada yeni oluşan dosyalar
        public List<string> NewDirs = new List<string>();  // hedefte yeni açılan klasörler
        public List<string> GoneDirs = new List<string>(); // taşımada kaynaktan kaldırılan klasörler
        public JobCtx(ProgressForm ui, Form owner) { UI = ui; Owner = owner; }

        public long Total { get { return Interlocked.Read(ref total); } }
        public long Done { get { return Interlocked.Read(ref done); } set { Interlocked.Exchange(ref done, value); } }
        public void SetTotals(long t, int c) { Interlocked.Exchange(ref total, t); }
        public void AddDone(long n) { Interlocked.Add(ref done, n); }
        public void FileDone() { Interlocked.Increment(ref filesDone); }
        public void Wait()
        {
            Run.WaitOne();
            if (Cancel) throw new OperationCanceledException();
        }

        Form DlgOwner() { UI.EnsureShown(); return UI; }

        public Conflict AskConflict(string src, string dst)
        {
            if (ConflictAll != Conflict.Ask) return ConflictAll;
            if (UI == null) return Conflict.Overwrite;
            Conflict r = Conflict.Skip;
            UI.Invoke((Action)(() =>
            {
                bool all;
                r = Dialogs.AskConflict(DlgOwner(), src, dst, out all);
                if (r == Conflict.Ask) { Cancel = true; r = Conflict.Skip; }
                else if (all) ConflictAll = r;
            }));
            if (Cancel) throw new OperationCanceledException();
            return r;
        }

        // 0 yeniden dene, 1 atla, 2 iptal
        public int AskError(string file, string msg)
        {
            if (UI == null) return 2;
            int r = 2;
            UI.Invoke((Action)(() =>
            {
                bool chk;
                r = Dialogs.Choice(DlgOwner(), Theme.L("Hata", "Error"), file + "\n\n" + msg,
                    new[] { Theme.L("Yeniden dene", "Retry"), Theme.L("Atla", "Skip"), Theme.L("İptal", "Cancel") }, 0, null, out chk);
            }));
            if (r < 0) r = 2;
            return r;
        }

        public string AskPassword(string name)
        {
            if (UI == null) return null;
            string r = null;
            UI.Invoke((Action)(() => { r = Dialogs.Input(DlgOwner(), Theme.L("Parola gerekli", "Password required"), name, "", true); }));
            return r;
        }

        public void Report(string msg)
        {
            if (UI == null) return;
            try { UI.Invoke((Action)(() => Dialogs.Message(DlgOwner(), Theme.L("İşlem tamamlanamadı", "Operation failed"), msg))); } catch { }
        }
    }

    class ProgressForm : Form
    {
        public JobCtx Ctx;
        Label lblTitle, lblCur, lblStat;
        Bar bar; PushButton bPause, bCancel;
        System.Windows.Forms.Timer tick, delay;
        bool shown, finished, paused;
        long lastDone; DateTime lastT = DateTime.Now; double speed;
        string title;

        class Bar : Control
        {
            public double Value;
            public Bar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.Clear(Parent.BackColor);
                var r = new Rectangle(0, (Height - Theme.S(8)) / 2, Width, Theme.S(8));
                using (var b = new SolidBrush(Theme.Border)) Theme.FillRound(g, b, r, Theme.Win11 ? Theme.S(4) : 0);
                int w = (int)(r.Width * Math.Max(0, Math.Min(1, Value)));
                if (w > 1) using (var b = new SolidBrush(Theme.AccentText)) Theme.FillRound(g, b, new Rectangle(r.X, r.Y, w, r.Height), Theme.Win11 ? Theme.S(4) : 0);
            }
        }

        public ProgressForm(string t)
        {
            title = t;
            Text = t; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen; Font = Theme.UI; BackColor = Theme.Surface; ForeColor = Theme.Text;
            ClientSize = new Size(Theme.S(480), Theme.S(168)); ShowInTaskbar = true;
            Icon = App.AppIcon;
            int m = Theme.S(18);
            lblTitle = new Label { Left = m, Top = m, Width = ClientSize.Width - 2 * m, Height = Theme.S(22), Text = t, ForeColor = Theme.Text, AutoEllipsis = true, Font = new Font(Theme.UI, FontStyle.Bold) };
            lblCur = new Label { Left = m, Top = Theme.S(44), Width = ClientSize.Width - 2 * m, Height = Theme.S(20), ForeColor = Theme.Dim, AutoEllipsis = true };
            bar = new Bar { Left = m, Top = Theme.S(70), Width = ClientSize.Width - 2 * m, Height = Theme.S(20) };
            lblStat = new Label { Left = m, Top = Theme.S(96), Width = ClientSize.Width - 2 * m, Height = Theme.S(20), ForeColor = Theme.Dim };
            string canT = Theme.L("İptal", "Cancel"), pauseT = Theme.L("Duraklat", "Pause"), resumeT = Theme.L("Devam", "Resume");
            bCancel = new PushButton { Text = canT, Width = PushButton.WidthFor(canT) };
            // Duraklat/Devam yazilari ayni genislikte dursun diye ikisinden genis olani kullanilir.
            bPause = new PushButton { Text = pauseT, Width = Math.Max(PushButton.WidthFor(pauseT), PushButton.WidthFor(resumeT)) };
            bCancel.Left = ClientSize.Width - m - bCancel.Width; bCancel.Top = ClientSize.Height - m - bCancel.Height + Theme.S(4);
            bPause.Left = bCancel.Left - Theme.S(8) - bPause.Width; bPause.Top = bCancel.Top;
            bCancel.Click += (s, e) => { Ctx.Cancel = true; Ctx.Run.Set(); bCancel.Enabled = false; };
            bPause.Click += (s, e) =>
            {
                paused = !paused;
                if (paused) Ctx.Run.Reset(); else Ctx.Run.Set();
                bPause.Text = paused ? Theme.L("Devam", "Resume") : Theme.L("Duraklat", "Pause");
            };
            Controls.AddRange(new Control[] { lblTitle, lblCur, bar, lblStat, bPause, bCancel });
            tick = new System.Windows.Forms.Timer { Interval = 200 }; tick.Tick += (s, e) => UpdateUI();
            delay = new System.Windows.Forms.Timer { Interval = 500 };
            delay.Tick += (s, e) => { delay.Stop(); if (!finished) EnsureShown(); };
            delay.Start();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleWindow(this); }

        public void EnsureShown()
        {
            if (shown || finished) return;
            shown = true;
            Show();
            tick.Start();
        }

        void UpdateUI()
        {
            if (Ctx == null) return;
            double tot = Ctx.Total, d = Ctx.Done;
            var now = DateTime.Now; double dt = (now - lastT).TotalSeconds;
            if (dt > 0.15)
            {
                double inst = (d - lastDone) / dt;
                speed = speed <= 0 ? inst : speed * 0.7 + inst * 0.3;
                lastDone = (long)d; lastT = now;
            }
            lblCur.Text = Ctx.Current;
            if (Ctx.Scanning) { lblStat.Text = Theme.L("Hesaplanıyor...", "Calculating..."); bar.Value = 0; }
            else
            {
                double pct = tot > 0 ? d / tot : 0;
                bar.Value = pct;
                string s = "%" + (int)(pct * 100);
                if (paused) s += "   " + Theme.L("Duraklatıldı", "Paused");
                else if (speed > 0) s += "   " + Fmt.Size((long)speed) + "/" + Theme.L("sn", "s") + "   " + Fmt.Time((tot - d) / speed) + " " + Theme.L("kaldı", "left");
                s += "   (" + Fmt.Size((long)d) + " / " + Fmt.Size((long)tot) + ")";
                lblStat.Text = s;
                Text = "%" + (int)(pct * 100) + " - " + title;
            }
            try
            {
                if (Ctx.Scanning)
                    Native.TaskbarSetProgressState(Handle, Native.TBPF_INDETERMINATE);
                else if (paused)
                {
                    Native.TaskbarSetProgressState(Handle, Native.TBPF_PAUSED);
                    if (tot > 0) Native.TaskbarSetProgressValue(Handle, (ulong)Math.Max(0, Math.Min(tot, d)), (ulong)tot);
                }
                else if (tot > 0)
                {
                    Native.TaskbarSetProgressState(Handle, Native.TBPF_NORMAL);
                    Native.TaskbarSetProgressValue(Handle, (ulong)Math.Max(0, Math.Min(tot, d)), (ulong)tot);
                }
                else
                    Native.TaskbarSetProgressState(Handle, Native.TBPF_INDETERMINATE);
            }
            catch { }
            bar.Invalidate();
        }

        public void Finish()
        {
            finished = true; tick.Stop(); delay.Stop();
            try { Native.TaskbarSetProgressState(Handle, Native.TBPF_NOPROGRESS); } catch { }
            try { Close(); } catch { }
            Dispose();
        }
    }

    static class Jobs
    {
        public static void Start(Form owner, string title, Action<JobCtx> work, Action<bool, JobCtx> done)
        {
            var pf = new ProgressForm(title);
            var ctx = new JobCtx(pf, owner);
            pf.Ctx = ctx;
            var h = pf.Handle;
            var t = new Thread(() =>
            {
                bool ok = true;
                try { work(ctx); }
                catch (OperationCanceledException) { ok = false; }
                catch (Exception ex) { ok = false; ctx.Report(ex.Message); }
                DriveCache.RefreshSpace(); // iş bitti: sürücülerin boş alanı değişmiş olabilir
                try { pf.BeginInvoke((Action)(() => { pf.Finish(); if (done != null) done(ok, ctx); })); } catch { }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
    }

    static class FileOps
    {
        public static string UniqueName(string full)
        {
            string dir = Path.GetDirectoryName(full), n = Path.GetFileNameWithoutExtension(full), e = Path.GetExtension(full);
            for (int i = 2; i < 10000; i++)
            {
                string c = Path.Combine(dir, n + " (" + i + ")" + e);
                if (!File.Exists(c) && !Directory.Exists(c)) return c;
            }
            return full;
        }

        public static string UniqueCopyName(string full)
        {
            string dir = Path.GetDirectoryName(full), n = Path.GetFileNameWithoutExtension(full), e = Path.GetExtension(full);
            bool isDir = Directory.Exists(full);
            if (isDir) { n = Path.GetFileName(full); e = ""; }
            string word = Theme.L(" - Kopya", " - Copy");
            string c = Path.Combine(dir, n + word + e);
            for (int i = 2; (File.Exists(c) || Directory.Exists(c)) && i < 10000; i++) c = Path.Combine(dir, n + word + " (" + i + ")" + e);
            return c;
        }

        static bool SameVolume(string a, string b)
        {
            return string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSubPath(string child, string parent)
        {
            return (child.TrimEnd('\\') + "\\").StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static void Scan(string path, ref long size, ref int count, JobCtx c)
        {
            c.Wait();
            if (Directory.Exists(path))
            {
                List<FileItem> l;
                try { l = Lister.List(path, true, true); } catch { return; }
                foreach (var it in l)
                {
                    if (it.IsDir) { if ((it.Attr & 0x400) == 0) Scan(it.FullPath, ref size, ref count, c); }
                    else { size += it.Size; count++; }
                }
            }
            else
            {
                try { size += new FileInfo(path).Length; count++; } catch { }
            }
        }

        // ---- geri alma (Ctrl+Z) -------------------------------------------------
        public enum UndoKind { Move, Copy, Rename }
        public class UndoEntry
        {
            public UndoKind Kind;
            public List<string> Pairs = new List<string>(); // kaynak|hedef çiftleri (pipe ile)
            public List<string> Created = new List<string>(); // Copy: yeni oluşan dosyalar
            public List<string> NewDirs = new List<string>();
            public List<string> GoneDirs = new List<string>();
        }
        static readonly Stack<UndoEntry> undoStack = new Stack<UndoEntry>();
        public static bool CanUndo { get { return undoStack.Count > 0; } }
        public static string UndoLabel
        {
            get
            {
                if (undoStack.Count == 0) return "";
                var e = undoStack.Peek();
                switch (e.Kind)
                {
                    case UndoKind.Move: return Theme.L("Taşımayı geri al", "Undo move");
                    case UndoKind.Copy: return Theme.L("Kopyalamayı geri al", "Undo copy");
                    case UndoKind.Rename: return Theme.L("Yeniden adlandırmayı geri al", "Undo rename");
                    default: return Theme.L("Geri al", "Undo");
                }
            }
        }
        static string Pair(string a, string b) { return a + "|" + b; }
        static void Unpair(string s, out string a, out string b) { int i = s.IndexOf('|'); a = i < 0 ? s : s.Substring(0, i); b = i < 0 ? "" : s.Substring(i + 1); }

        static void MoveSync(string src, string dst)
        {
            if (!File.Exists(src) && !Directory.Exists(src)) return;
            string parent = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            if (File.Exists(dst) || Directory.Exists(dst)) dst = UniqueName(dst);
            if (Directory.Exists(src)) Directory.Move(src, dst);
            else File.Move(src, dst);
        }

        public static void PushUndo(UndoEntry e) { if (e != null) { undoStack.Push(e); while (undoStack.Count > 50) { var arr = undoStack.ToArray(); undoStack.Clear(); for (int i = Math.Min(49, arr.Length - 1); i >= 0; i--) undoStack.Push(arr[i]); } } }
        public static void RecordRename(string oldPath, string newPath)
        {
            if (string.IsNullOrEmpty(oldPath) || string.IsNullOrEmpty(newPath) || string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase)) return;
            var e = new UndoEntry { Kind = UndoKind.Rename };
            e.Pairs.Add(Pair(newPath, oldPath));
            PushUndo(e);
        }
        // Geri alınamayan öğe sayısını döndürür.
        public static int Undo()
        {
            if (undoStack.Count == 0) return 0;
            var e = undoStack.Pop();
            int failed = 0;
            foreach (var d in e.GoneDirs) { try { Directory.CreateDirectory(d); } catch { failed++; } }
            if (e.Kind == UndoKind.Rename)
            {
                // Önce hepsini geçici ada al: ad takası (a<->b) ve yalnızca harf büyüklüğü değişimi bozulmasın.
                var temps = new List<string[]>();
                foreach (var pr in e.Pairs)
                {
                    string cur, orig; Unpair(pr, out cur, out orig);
                    string tmp = Path.Combine(Path.GetDirectoryName(cur), "~dg" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    try { if (!File.Exists(cur) && !Directory.Exists(cur)) { failed++; continue; } MoveSync(cur, tmp); temps.Add(new[] { tmp, orig }); }
                    catch { failed++; }
                }
                foreach (var t in temps) { try { MoveSync(t[0], t[1]); } catch { failed++; } }
            }
            else if (e.Kind == UndoKind.Move)
            {
                for (int i = e.Pairs.Count - 1; i >= 0; i--)
                {
                    string cur, orig; Unpair(e.Pairs[i], out cur, out orig);
                    try { if (!File.Exists(cur) && !Directory.Exists(cur)) failed++; else MoveSync(cur, orig); }
                    catch { failed++; }
                }
            }
            else
            {
                // Kopyalar kalıcı silinmez, Geri Dönüşüm Kutusu'na gider.
                var files = e.Created.Where(File.Exists).ToArray();
                if (files.Length > 0 && Native.DeleteShell(IntPtr.Zero, files, true) != 0) failed += files.Count(File.Exists);
            }
            // Bu işlemin açtığı klasörler yalnızca boşsa kaldırılır (içten dışa).
            for (int i = e.NewDirs.Count - 1; i >= 0; i--)
            {
                try { if (Directory.Exists(e.NewDirs[i]) && !Directory.EnumerateFileSystemEntries(e.NewDirs[i]).Any()) Directory.Delete(e.NewDirs[i]); }
                catch { }
            }
            return failed;
        }

        public static void CopyMove(Form owner, List<string> sources, string dest, bool move, Action<bool, JobCtx> done)
        {
            string title = (sources.Count == 1 ? Path.GetFileName(sources[0].TrimEnd('\\')) : sources.Count + " " + Theme.L("öğe", "items")) + " " +
                (move ? Theme.L("taşınıyor", "moving") : Theme.L("kopyalanıyor", "copying"));
            Jobs.Start(owner, title, c => CopyWork(c, sources, dest, move), (ok, ctx) =>
            {
                if (ok)
                {
                    var e = new UndoEntry { Kind = move ? UndoKind.Move : UndoKind.Copy };
                    e.Pairs.AddRange(ctx.Moved); e.Created.AddRange(ctx.Created);
                    e.NewDirs.AddRange(ctx.NewDirs); e.GoneDirs.AddRange(ctx.GoneDirs);
                    if (e.Pairs.Count + e.Created.Count + e.NewDirs.Count + e.GoneDirs.Count > 0) PushUndo(e);
                }
                if (done != null) done(ok, ctx);
            });
        }

        static void CopyWork(JobCtx c, List<string> sources, string dest, bool move)
        {
            long total = 0; int count = 0;
            var sizes = new Dictionary<string, long>();
            foreach (var s in sources) { long before = total; Scan(s, ref total, ref count, c); sizes[s] = total - before; }
            c.SetTotals(total, count); c.Scanning = false;
            foreach (var s0 in sources)
            {
                c.Wait();
                string s = s0.TrimEnd('\\');
                string name = Path.GetFileName(s);
                if (string.IsNullOrEmpty(name)) name = s.Replace(":", "").Replace("\\", "");
                string target = Path.Combine(dest, name);
                bool same = string.Equals(Path.GetDirectoryName(s) ?? "", dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                if (same)
                {
                    if (move) { c.AddDone(sizes[s0]); continue; }
                    target = UniqueCopyName(target);
                }
                try
                {
                    if (Directory.Exists(s))
                    {
                        if (IsSubPath(dest, s)) { c.Report(Theme.L("Bir klasör kendi içine kopyalanamaz: ", "A folder cannot be copied into itself: ") + s); c.AddDone(sizes[s0]); continue; }
                        if (move && SameVolume(s, dest) && !Directory.Exists(target) && !File.Exists(target))
                        {
                            try { Directory.Move(s, target); c.AddDone(sizes[s0]); lock (c.Results) c.Results.Add(Path.GetFileName(target)); c.Moved.Add(Pair(target, s)); continue; } catch { }
                        }
                        CopyDir(c, s, target, move);
                    }
                    else CopyFile(c, s, target, move, SafeLen(s));
                    lock (c.Results) c.Results.Add(Path.GetFileName(target));
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    int a = c.AskError(s, ex.Message);
                    if (a == 2) throw new OperationCanceledException();
                }
            }
        }

        static long SafeLen(string f) { try { return new FileInfo(f).Length; } catch { return 0; } }

        static void CopyDir(JobCtx c, string src, string dst, bool move)
        {
            c.Wait();
            bool existed = Directory.Exists(dst);
            Directory.CreateDirectory(dst);
            if (!existed) c.NewDirs.Add(dst);
            foreach (var it in Lister.List(src, true, true))
            {
                c.Wait();
                string t = Path.Combine(dst, it.Name);
                if (it.IsDir)
                {
                    if ((it.Attr & 0x400) != 0) continue;
                    CopyDir(c, it.FullPath, t, move);
                }
                else
                {
                    try { CopyFile(c, it.FullPath, t, move, it.Size); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { int a = c.AskError(it.FullPath, ex.Message); if (a == 2) throw new OperationCanceledException(); }
                }
            }
            if (move)
            {
                try { if (!Directory.EnumerateFileSystemEntries(src).Any()) { File.SetAttributes(src, FileAttributes.Normal); Directory.Delete(src); c.GoneDirs.Add(src); } } catch { }
            }
            try { Directory.SetCreationTime(dst, Directory.GetCreationTime(src)); Directory.SetLastWriteTime(dst, Directory.GetLastWriteTime(src)); } catch { }
        }

        static Native.CopyProgressRoutine keep;

        static void CopyFile(JobCtx c, string src, string dst, bool move, long size)
        {
            c.Wait();
            if (File.Exists(dst) || Directory.Exists(dst))
            {
                var r = c.AskConflict(src, dst);
                if (r == Conflict.Skip) { c.AddDone(size); return; }
                if (r == Conflict.KeepBoth) dst = UniqueName(dst);
                else { try { File.SetAttributes(dst, FileAttributes.Normal); } catch { } }
            }
            bool existed = File.Exists(dst);
            c.Current = Path.GetFileName(src);
            if (move && SameVolume(src, dst))
            {
                if (!Native.MoveFileEx(Native.LongPath(src), Native.LongPath(dst), 1 | 2)) throw new Win32Exception(Marshal.GetLastWin32Error());
                c.AddDone(size); c.FileDone();
                c.Moved.Add(Pair(dst, src));
                return;
            }
            long before = c.Done;
            int cancel = 0;
            Native.CopyProgressRoutine cb = (tot, tr, ss, st, sn, reason, hs, hd, data) =>
            {
                c.Done = before + tr;
                c.Run.WaitOne();
                return c.Cancel ? 1u : 0u;
            };
            keep = cb;
            // Üzerine yazarken önce geçici dosyaya kopyala: iptal ya da hata olursa eski dosya sağlam kalır.
            string work = existed ? dst + ".dg" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp" : dst;
            uint flags = size > (256L << 20) ? 0x1000u : 0u;
            while (true)
            {
                if (Native.CopyFileEx(Native.LongPath(src), Native.LongPath(work), cb, IntPtr.Zero, ref cancel, flags)) break;
                int err = Marshal.GetLastWin32Error();
                if (err == 1235 || c.Cancel) { try { File.Delete(work); } catch { } throw new OperationCanceledException(); }
                int a = c.AskError(src, new Win32Exception(err).Message);
                if (a == 0) continue;
                if (a != 1 && work != dst) { try { File.Delete(work); } catch { } }
                if (a == 1) { c.Done = before + size; if (work != dst) { try { File.Delete(work); } catch { } } return; }
                throw new OperationCanceledException();
            }
            if (work != dst && !Native.MoveFileEx(Native.LongPath(work), Native.LongPath(dst), 1))
            {
                int err = Marshal.GetLastWin32Error();
                try { File.SetAttributes(work, FileAttributes.Normal); File.Delete(work); } catch { }
                throw new Win32Exception(err);
            }
            c.Done = before + size; c.FileDone();
            if (move) { try { File.SetAttributes(src, FileAttributes.Normal); File.Delete(src); } catch { } }
            if (move && !File.Exists(src)) c.Moved.Add(Pair(dst, src));
            else if (!existed) c.Created.Add(dst);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool GetVolumeNameForVolumeMountPoint(string mount, StringBuilder name, int len);

        // Sürücüde Geri Dönüşüm yoksa/kapalıysa silme zaten kalıcıdır; kabuğa hiç uğramadan doğrudan silinir.
        static bool RecycleOff(string path)
        {
            try
            {
                const string explorer = @"Software\Microsoft\Windows\CurrentVersion\";
                foreach (var hive in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
                    using (var k = hive.OpenSubKey(explorer + @"Policies\Explorer"))
                        if (k != null && Convert.ToInt32(k.GetValue("NoRecycleFiles", 0)) == 1) return true;
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                var name = new StringBuilder(64);
                if (!GetVolumeNameForVolumeMountPoint(root, name, name.Capacity)) return false;
                string v = name.ToString(); // \\?\Volume{guid}\
                int i = v.IndexOf('{'), j = v.IndexOf('}');
                if (i < 0 || j < i) return false;
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(explorer + @"Explorer\BitBucket\Volume\" + v.Substring(i, j - i + 1)))
                    return k != null && Convert.ToInt32(k.GetValue("NukeOnDelete", 0)) == 1;
            }
            catch { return false; }
        }

        public static void Delete(Form owner, List<string> paths, bool permanent, Action done)
        {
            if (paths.Count == 0) return;
            if (paths.All(RecycleOff)) permanent = true;
            // Silme arka planda yapılır; arayüz kilitlenmez. Yedek kopya alınmaz.
            string[] arr = paths.ToArray();
            var t = new Thread(() =>
            {
                // Sahip pencere verilmez: kabuk, başka iş parçacığındaki ana pencereyi devre dışı bırakıp odağını alıyordu.
                try { Native.DeleteShell(IntPtr.Zero, arr, !permanent); } catch { }
                DriveCache.RefreshSpace();
                try
                {
                    owner.BeginInvoke((Action)(() =>
                    {
                        if (done != null) done();
                        int left = arr.Count(p => File.Exists(p) || Directory.Exists(p));
                        if (left == 0) return;
                        bool chk;
                        Dialogs.Choice(owner, Theme.L("Silme", "Delete"),
                            Theme.L(left + " öğe silinemedi (kullanımda olabilir veya izin yok).", left + " items could not be deleted (in use or access denied)."),
                            new[] { Theme.L("Tamam", "OK") }, 0, null, out chk);
                    }));
                }
                catch { }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        public static void CreateZip(Form owner, List<string> sources, string zipPath, Action<bool, JobCtx> done)
        {
            Jobs.Start(owner, Theme.L("Sıkıştırılıyor: ", "Compressing: ") + Path.GetFileName(zipPath), c =>
            {
                long total = 0; int count = 0;
                foreach (var s in sources) Scan(s, ref total, ref count, c);
                c.SetTotals(total, count); c.Scanning = false;
                bool ok = false;
                try
                {
                    using (var fs = new FileStream(zipPath, FileMode.CreateNew, FileAccess.ReadWrite))
                    using (var z = new ZipArchive(fs, ZipArchiveMode.Create, false, Encoding.UTF8))
                    {
                        foreach (var s0 in sources)
                        {
                            string s = s0.TrimEnd('\\');
                            string baseName = Path.GetFileName(s);
                            if (Directory.Exists(s)) ZipDir(c, z, s, baseName);
                            else ZipFile(c, z, s, baseName);
                        }
                    }
                    ok = true;
                    lock (c.Results) c.Results.Add(Path.GetFileName(zipPath));
                }
                finally { if (!ok) { try { File.Delete(zipPath); } catch { } } }
            }, done);
        }

        static void ZipDir(JobCtx c, ZipArchive z, string dir, string entry)
        {
            c.Wait();
            var list = Lister.List(dir, true, true);
            if (list.Count == 0) { z.CreateEntry(entry.Replace('\\', '/') + "/"); return; }
            foreach (var it in list)
            {
                string e = entry + "/" + it.Name;
                if (it.IsDir) { if ((it.Attr & 0x400) == 0) ZipDir(c, z, it.FullPath, e); }
                else ZipFile(c, z, it.FullPath, e);
            }
        }

        static void ZipFile(JobCtx c, ZipArchive z, string file, string entry)
        {
            c.Wait();
            c.Current = Path.GetFileName(file);
            var e = z.CreateEntry(entry.Replace('\\', '/'), CompressionLevel.Optimal);
            try { e.LastWriteTime = File.GetLastWriteTime(file); } catch { }
            using (var o = e.Open())
            using (var i = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
            {
                var buf = new byte[1 << 20]; int n;
                while ((n = i.Read(buf, 0, buf.Length)) > 0) { c.Wait(); o.Write(buf, 0, n); c.AddDone(n); }
            }
            c.FileDone();
        }

        public static void ExtractArchive(Form owner, string archivePath, string password, List<string> keys, string baseDir, string destDir, Action<bool, JobCtx> done, Conflict preset = Conflict.Ask)
        {
            Jobs.Start(owner, Theme.L("Ayıklanıyor: ", "Extracting: ") + Path.GetFileName(archivePath), c =>
            {
                c.ConflictAll = preset;
                Directory.CreateDirectory(destDir);
                using (var h = ArchiveHandle.Open(archivePath, password))
                    h.Extract(keys, baseDir, destDir, c);
            }, done);
        }

        // ---- panoya kopyala / yapıştır ----
        public static readonly HashSet<string> CutPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void ClipSet(List<string> paths, bool cut)
        {
            try
            {
                var d = new DataObject();
                var sc = new StringCollection(); sc.AddRange(paths.ToArray());
                d.SetFileDropList(sc);
                d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
                Clipboard.SetDataObject(d, true, 5, 100);
                CutPaths.Clear();
                if (cut) foreach (var p in paths) CutPaths.Add(p);
            }
            catch { }
        }

        public static bool ClipGet(out List<string> paths, out bool cut)
        {
            paths = new List<string>(); cut = false;
            try
            {
                if (!Clipboard.ContainsFileDropList()) return false;
                foreach (string s in Clipboard.GetFileDropList()) paths.Add(s);
                var o = Clipboard.GetDataObject();
                var ms = o != null ? o.GetData("Preferred DropEffect") as MemoryStream : null;
                if (ms != null) { var b = ms.ToArray(); if (b.Length >= 4) cut = (BitConverter.ToInt32(b, 0) & 2) != 0; }
                return paths.Count > 0;
            }
            catch { return false; }
        }

        public static bool ClipHasFiles()
        {
            try { return Clipboard.ContainsFileDropList(); } catch { return false; }
        }

        // ---- açma ----
        public static void OpenPath(string path)
        {
            try
            {
                var psi = new ProcessStartInfo(path) { UseShellExecute = true };
                try { psi.WorkingDirectory = Path.GetDirectoryName(path); } catch { }
                Process.Start(psi);
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1155 || ex.NativeErrorCode == 1156)
                {
                    try { Process.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + path); } catch { }
                }
                else if (ex.NativeErrorCode != 1223) Dialogs.Message(null, Theme.L("Açılamadı", "Cannot open"), ex.Message);
            }
            catch (Exception ex) { Dialogs.Message(null, Theme.L("Açılamadı", "Cannot open"), ex.Message); }
        }

        public static void OpenWith(string path)
        {
            try { Process.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + path); } catch { }
        }

        public static void RunAsAdmin(string path)
        {
            try
            {
                var psi = new ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas" };
                try { psi.WorkingDirectory = Path.GetDirectoryName(path); } catch { }
                Process.Start(psi);
            }
            catch (Win32Exception ex) { if (ex.NativeErrorCode != 1223) Dialogs.Message(null, Theme.L("Çalıştırılamadı", "Cannot run"), ex.Message); }
            catch { }
        }

        // shell: "powershell", "cmd" veya null (Windows Terminal'in varsayılan profili)
        public static void OpenTerminal(string dir, string shell = "powershell")
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            try
            {
                string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
                if (File.Exists(wt))
                {
                    string d = dir.Length > 3 ? dir.TrimEnd('\\') : dir;
                    if (d.EndsWith("\\")) d += "\\"; // sürücü kökü: kapanış tırnağı kaçmasın
                    Process.Start(new ProcessStartInfo(wt, "-d \"" + d + "\"" + (shell == null ? "" : " " + shell)) { UseShellExecute = false, WorkingDirectory = dir });
                    return;
                }
            }
            catch { }
            try { Process.Start(new ProcessStartInfo(shell == "cmd" ? "cmd.exe" : "powershell.exe") { UseShellExecute = false, WorkingDirectory = dir }); }
            catch { try { Process.Start(new ProcessStartInfo("cmd.exe") { UseShellExecute = false, WorkingDirectory = dir }); } catch { } }
        }

        // Adres çubuğuna cmd / powershell / pwsh / wt yazılınca (Explorer gibi) açık klasörde o kabuğu açar.
        public static bool TryShellCommand(string text, string dir)
        {
            string t = (text ?? "").Trim().Trim('"').ToLowerInvariant();
            if (t.EndsWith(".exe")) t = t.Substring(0, t.Length - 4);
            string shell;
            if (t == "cmd") shell = "cmd";
            else if (t == "powershell" || t == "pwsh") shell = "powershell";
            else if (t == "wt") shell = null;
            else return false;
            if (Directory.Exists(text.Trim().Trim('"'))) return false; // bu adda gerçek klasör varsa klasöre git
            OpenTerminal(dir, shell);
            return true;
        }

        // .lnk hedefi
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLinkCo { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int cch, IntPtr pfd, uint flags);
        }

        public static string ResolveLink(string lnk)
        {
            try
            {
                var link = new ShellLinkCo();
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(lnk, 0);
                var sb = new StringBuilder(520);
                ((IShellLinkW)link).GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                Marshal.ReleaseComObject(link);
                return sb.Length > 0 ? sb.ToString() : null;
            }
            catch { return null; }
        }

        public static string TempRootFor(string archive)
        {
            string h = ((uint)archive.ToLowerInvariant().GetHashCode()).ToString("x8");
            return Path.Combine(Path.GetTempPath(), "Dosya Gezgini", h);
        }

        public static void CreateDesktopShortcut(string target)
        {
            if (string.IsNullOrEmpty(target)) return;
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string name = Path.GetFileName(target.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(name)) name = Theme.L("Kisayol","Shortcut");
                string lnk = Path.Combine(desktop, name + ".lnk");
                int n = 2;
                while (File.Exists(lnk)) { lnk = Path.Combine(desktop, name + " (" + n + ").lnk"); n++; }
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type scType = sc.GetType();
                string dir = Path.GetDirectoryName(target.TrimEnd('\\', '/'));
                scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target });
                scType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { string.IsNullOrEmpty(dir) ? desktop : dir });
                try { scType.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target + ",0" }); } catch { }
                try { scType.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { name }); } catch { }
                scType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }

        public static void CleanTemp()
        {
            try { string d = Path.Combine(Path.GetTempPath(), "Dosya Gezgini"); if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
        }
    }
}
