using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    // Silinemeyen öğenin nedenini bulur: kilitleyen program (Restart Manager), izin ya da Windows hatası.
    static class DeleteReason
    {
        [StructLayout(LayoutKind.Sequential)]
        struct UniqueProcess { public int Pid; public System.Runtime.InteropServices.ComTypes.FILETIME Start; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ProcessInfo
        {
            public UniqueProcess Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
            public int Type; public uint Status, Session;
            [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint session, int flags, StringBuilder key);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint session);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmRegisterResources(uint session, uint nFiles, string[] files, uint nApps, IntPtr apps, uint nServices, string[] services);
        [DllImport("rstrtmgr.dll")] static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] ProcessInfo[] apps, ref uint reasons);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        const int MaxFiles = 3000, MaxGroups = 5;

        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

        class App { public string Name, Exe; }

        // Aynı nedenle silinemeyen öğeler tek başlık altında toplanır.
        public class Group
        {
            public string Title;
            public bool Locked;
            public Bitmap Icon;
            public List<string> Items = new List<string>();
        }

        public static List<Group> Analyze(List<string> left)
        {
            var groups = new List<Group>();
            foreach (var path in left)
            {
                string title, exe = null;
                try { title = Reason(path, out exe); }
                catch (Exception ex) { title = ex.Message; }
                Group g = null; // her dosya ayrı satır: hangisini neyin kullandığı net görünsün
                if (g == null)
                {
                    g = new Group { Title = title, Locked = exe != null || title.StartsWith(Theme.L("Kullanılıyor : ", "In use : ")) };
                    if (exe != null) try { using (var ic = System.Drawing.Icon.ExtractAssociatedIcon(exe)) g.Icon = ic.ToBitmap(); } catch { }
                    groups.Add(g);
                }
                g.Items.Add(Path.GetFileName(path.TrimEnd('\\')));
            }
            return groups;
        }

        public static void Show(Form owner, int count, List<Group> groups)
        {
            using (var d = new BaseDialog(Theme.L("Silme", "Delete"), 420))
            using (var bold = new Font(Theme.UI, FontStyle.Bold))
            using (var warn = SystemIcons.Warning.ToBitmap())
            {
                int m = Theme.S(18), ico = Theme.S(32), tx = m + ico + Theme.S(12), tw = d.ClientSize.Width - tx - m, y = m;
                Func<string, int, int, Font, Color, Label> text = (t, x, w, font, color) =>
                {
                    var l = new Label { Left = x, Top = y, AutoSize = true, MaximumSize = new Size(w, 0), Font = font, Text = t, ForeColor = color, UseMnemonic = false };
                    d.Controls.Add(l);
                    y += l.PreferredHeight;
                    return l;
                };
                text(Theme.L(count + " öğe silinemedi", count + " item(s) could not be deleted"), m, d.ClientSize.Width - 2 * m, Theme.UI, Theme.Dim);
                foreach (var g in groups.Take(MaxGroups))
                {
                    y += Theme.S(14);
                    int top = y;
                    d.Controls.Add(new PictureBox { Left = m, Top = top, Width = ico, Height = ico, SizeMode = PictureBoxSizeMode.Zoom, Image = g.Icon ?? warn });
                    text(g.Items[0], tx, tw, bold, Theme.Text);
                    y += Theme.S(3);
                    text(g.Title, tx, tw, Theme.UI, g.Locked ? Color.FromArgb(255, 205, 60) : Theme.Dim);
                    y = Math.Max(y, top + ico);
                }
                if (groups.Count > MaxGroups) { y += Theme.S(10); text("+" + (groups.Count - MaxGroups) + Theme.L(" öğe daha", " more"), tx, tw, Theme.UI, Theme.Dim); }
                y += Theme.S(14);
                string okText = Theme.L("Tamam", "OK");
                int bw = PushButton.WidthFor(okText);
                var ok = new PushButton { Text = okText, Width = bw, Left = d.ClientSize.Width - m - bw, Top = y, Primary = true };
                ok.Click += (s, e) => d.Close();
                d.Controls.Add(ok);
                d.ClientSize = new Size(d.ClientSize.Width, y + Theme.S(32) + m);
                d.AcceptButton = ok; ok.Select();
                d.KeyPreview = true;
                d.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) d.Close(); };
                if (owner != null && !owner.IsDisposed && owner.Visible) d.ShowDialog(owner);
                else { d.StartPosition = FormStartPosition.CenterScreen; d.ShowDialog(); }
            }
            foreach (var g in groups) if (g.Icon != null) g.Icon.Dispose();
        }

        // Başlık olarak gösterilecek neden; kilitleyen program varsa exe yolu da döner (simge için).
        static string Reason(string path, out string exe)
        {
            exe = null;
            bool isDir = Directory.Exists(path);
            var files = new List<string>();
            var dirs = new List<string>();
            if (isDir) Collect(path, files, dirs); else files.Add(path);

            var apps = Lockers(files.ToArray());
            if (apps.Count > 0)
            {
                exe = apps[0].Exe;
                if (apps.Count == 1 && string.Equals(exe, path, StringComparison.OrdinalIgnoreCase))
                    return Theme.L("Bu program şu anda açık, önce kapatın", "This program is running, close it first");
                return Theme.L("Kullanılıyor : ", "In use : ") + string.Join(", ", apps.Select(a => a.Exe != null ? Path.GetFileName(a.Exe) : a.Name).Distinct().Take(3).ToArray());
            }

            // Program bulunamadı: silme erişimi denenerek Windows'un verdiği hata gösterilir.
            foreach (var p in files.Concat(dirs))
            {
                int err = TryDelete(p);
                if (err == 32) return Theme.L("Bir program açık tutuyor (adı belirlenemedi)", "Held open by an unidentified program");
                if (err == 5) return Theme.L("İzin yok", "Access denied") + Owner(p);
                if (err != 0 && err != 2 && err != 3) return new Win32Exception(err).Message;
            }
            return Theme.L("Neden belirlenemedi, tekrar deneyin", "Cause unknown, try again");
        }

        static void Collect(string root, List<string> files, List<string> dirs)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0 && files.Count < MaxFiles && dirs.Count < MaxFiles)
            {
                string d = stack.Pop();
                dirs.Add(d);
                try
                {
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    files.AddRange(Directory.GetFiles(d).Take(MaxFiles - files.Count));
                    foreach (var s in Directory.GetDirectories(d)) stack.Push(s);
                }
                catch { }
            }
        }

        // Silme izniyle açmayı dener (hiçbir şey silinmez). 0 = açıldı, aksi halde Windows hata kodu.
        static int TryDelete(string path)
        {
            IntPtr h = CreateFile(Native.LongPath(path), 0x00010000, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
            if (h == new IntPtr(-1)) return Marshal.GetLastWin32Error();
            CloseHandle(h);
            return 0;
        }

        static List<App> Lockers(string[] files)
        {
            var result = new List<App>();
            if (files.Length == 0) return result;
            uint session;
            if (RmStartSession(out session, 0, new StringBuilder(64)) != 0) return result;
            try
            {
                if (RmRegisterResources(session, (uint)files.Length, files, 0, IntPtr.Zero, 0, null) != 0) return result;
                uint needed = 0, count = 0, reasons = 0;
                int r = RmGetList(session, out needed, ref count, null, ref reasons);
                ProcessInfo[] info = null;
                for (int i = 0; i < 3 && r == 234; i++) // ERROR_MORE_DATA
                {
                    info = new ProcessInfo[needed];
                    count = needed;
                    r = RmGetList(session, out needed, ref count, info, ref reasons);
                }
                if (r != 0 || info == null) return result;
                for (int i = 0; i < count; i++)
                {
                    string path = ImagePath(info[i].Process.Pid);
                    string name = info[i].AppName;
                    if (string.IsNullOrEmpty(name)) name = path != null ? Path.GetFileName(path) : Theme.L("Bilinmeyen program", "Unknown program");
                    result.Add(new App { Name = name, Exe = path });
                }
            }
            finally { RmEndSession(session); }
            return result;
        }

        static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        static string Owner(string path)
        {
            try
            {
                FileSystemSecurity sec = Directory.Exists(path) ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path);
                return Theme.L(" (sahibi: ", " (owner: ") + sec.GetOwner(typeof(NTAccount)).Value + ")";
            }
            catch { return ""; }
        }
    }
}
