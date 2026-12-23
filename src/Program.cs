using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Dosya_Gezgini
{
    // Bu sınıf WinForms türlerine dokunmaz: ikinci başlatmalarda yalnızca mevcut pencereye haber verip çıkar (çok hızlı).
    static class Program
    {
        public const string IpcTitle = "Dosya_Gezgini.IPC.7C3F1A";

        [StructLayout(LayoutKind.Sequential)]
        struct CDS { public IntPtr dwData; public int cbData; public IntPtr lpData; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, ref CDS l, int flags, int timeout, out IntPtr result);

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--register") return App.RegisterCli(true);
            if (args.Length > 0 && args[0] == "--unregister") return App.RegisterCli(false);

            bool background = args.Length > 0 && args[0] == "--background";
            // Tanınmayan "--xxx" bayrakları (ör. başka bir uygulamanın verdiği --admin-host) klasör yolu sayılmaz;
            // pencere açılmaz, program arka planda başlatılmış gibi davranır.
            if (!background && args.Length > 0 && args[0].StartsWith("--")) background = true;
            string payload = background ? null : BuildCommand(args);

            if (!background && TryForward(payload)) return 0;
            bool created;
            var mtx = new Mutex(true, @"Local\Dosya_Gezgini.Single.7C3F", out created);
            if (!created)
            {
                if (background) return 0;
                for (int i = 0; i < 40; i++) { if (TryForward(payload)) return 0; Thread.Sleep(100); }
                return 0;
            }
            int rc = App.Run(payload, background);
            GC.KeepAlive(mtx);
            return rc;
        }

        static string BuildCommand(string[] args)
        {
            var sb = new StringBuilder();
            foreach (var a in args) { if (sb.Length > 0) sb.Append(' '); sb.Append(a); }
            string s = sb.ToString().Trim();
            if (s.Length > 0 && !s.StartsWith("/") && !s.StartsWith("::") && !s.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                try { string t = s.Trim('"'); if (!Path.IsPathRooted(t)) s = Path.GetFullPath(t); } catch { }
            }
            return s;
        }

        static bool TryForward(string payload)
        {
            IntPtr h = FindWindow(null, IpcTitle);
            if (h == IntPtr.Zero) return false;
            int pid; GetWindowThreadProcessId(h, out pid);
            AllowSetForegroundWindow(pid);
            byte[] data = Encoding.Unicode.GetBytes((payload ?? "") + "\0");
            IntPtr mem = Marshal.AllocHGlobal(data.Length);
            try
            {
                Marshal.Copy(data, 0, mem, data.Length);
                var cds = new CDS { dwData = (IntPtr)0x4447, cbData = data.Length, lpData = mem };
                IntPtr res;
                IntPtr r = SendMessageTimeout(h, 0x004A, IntPtr.Zero, ref cds, 2, 5000, out res);
                return r != IntPtr.Zero && res == (IntPtr)1;
            }
            finally { Marshal.FreeHGlobal(mem); }
        }
    }

    static class App
    {
        public static List<MainForm> Windows = new List<MainForm>();
        public static MainForm LastActive;
        public static Icon AppIcon;
        public static readonly string ExePath = Application.ExecutablePath;
        static IpcWindow ipc;
        static Control invoker;
        static System.Windows.Forms.Timer themeTimer;
        static readonly Dictionary<string, Assembly> embCache = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        public static void Post(Action a)
        {
            try { if (invoker != null && invoker.IsHandleCreated) invoker.BeginInvoke(a); } catch { }
        }

        public static int RegisterCli(bool on)
        {
            try { if (on) Registration.Register(ExePath); else Registration.Unregister(); } catch { }
            return 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int Run(string payload, bool background)
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbedded;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => { try { MessageBox.Show(e.Exception.Message, Theme.L("Dosya Gezgini","File Explorer")); } catch { } };
            Settings.Load();
            if (background && !Settings.Resident) return 0;
            Theme.Init();
            invoker = new Control(); var hh = invoker.Handle;
            try { AppIcon = Icon.ExtractAssociatedIcon(ExePath); } catch { }
            DriveCache.Quick();
            DriveCache.RefreshAsync();
            Registration.EnsureOnStartup();
            ipc = new IpcWindow();
            Application.AddMessageFilter(new MouseNavFilter());
            themeTimer = new System.Windows.Forms.Timer { Interval = 200 };
            themeTimer.Tick += (s, e) => { themeTimer.Stop(); Theme.Reload(true); };
            if (!background) Open(payload);
            Updater.AutoCheckAsync();
            Warmup();
            Application.Run();
            FileOps.CleanTemp();
            return 0;
        }

        public static void ThemeChanged() { if (themeTimer != null) { themeTimer.Stop(); themeTimer.Start(); } }

        static Assembly ResolveEmbedded(object s, ResolveEventArgs e)
        {
            string wanted = e.Name; // ornek: "System.Threading.Tasks.Extensions, Version=..."
            int comma = wanted.IndexOf(',');
            if (comma > 0) wanted = wanted.Substring(0, comma).Trim();
            if (wanted.Length == 0) return null;
            lock (embCache)
            {
                Assembly cached;
                if (embCache.TryGetValue(wanted, out cached)) return cached;
                // 1) Once exe yanindaki dosya (Updater'in indirdigi yeni surumler ve kurulumun cikardigi kopyalar).
                try
                {
                    string side = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, wanted + ".dll");
                    if (File.Exists(side))
                    {
                        var a = Assembly.LoadFrom(side);
                        embCache[wanted] = a;
                        return a;
                    }
                }
                catch { }
                // 2) Exe icine gomulu kopya (SharpCompress ve tum bagimliliklari).
                try
                {
                    using (var st = typeof(App).Assembly.GetManifestResourceStream(wanted + ".dll"))
                    {
                        if (st == null) return null;
                        var b = new byte[st.Length]; int r = 0;
                        while (r < b.Length) { int n = st.Read(b, r, b.Length - r); if (n <= 0) break; r += n; }
                        var a = Assembly.Load(b);
                        embCache[wanted] = a;
                        return a;
                    }
                }
                catch { return null; }
            }
        }

        static void ParsePayload(string p, out string path, out string select)
        {
            path = null; select = null;
            if (string.IsNullOrEmpty(p)) return;
            p = p.Trim();
            bool sel = false;
            while (p.StartsWith("/"))
            {
                int c = p.IndexOf(',');
                string sw = (c < 0 ? p : p.Substring(0, c)).Trim().ToLowerInvariant();
                if (sw == "/select") sel = true;
                p = c < 0 ? "" : p.Substring(c + 1).Trim();
            }
            p = p.Trim().Trim('"').Trim();
            if (p.Length == 0) return;
            if (sel) { select = Path.GetFileName(p); path = Path.GetDirectoryName(p) ?? p; }
            else path = p;
            if (path.Length == 2 && path[1] == ':') path += "\\";
        }

        // Bu bilgisayar (masaüstü simgesi) ve Win+E gibi çağrılar CLSID ya da shell: yolu ile gelir.
        static bool IsThisPcPath(string p)
        {
            string s = p.Trim().Trim('"').TrimEnd('\\');
            string low = s.ToLowerInvariant();
            if (low == "{20d04fe0-3aea-1069-a2d8-08002b30309d}" || low == "{52205fd8-5dfb-447d-801a-d0b52f2e83e1}") return true;
            if (low == "::" + "{20d04fe0-3aea-1069-a2d8-08002b30309d}" || low == "::" + "{52205fd8-5dfb-447d-801a-d0b52f2e83e1}") return true;
            if (low == "shell:mycomputerfolder" || low == "shell:mycomputer" || low == "shell:drives") return true;
            return false;
        }

        public static void Open(string payload)
        {
            string path, select;
            ParsePayload(payload, out path, out select);
            if (path != null && IsThisPcPath(path)) path = "";
            if (path != null && (path.StartsWith("::") || path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)))
            {
                try { Process.Start("explorer.exe", "\"" + path + "\""); } catch { }
                return;
            }
            MainForm target = null;
            if (path != null && Settings.OpenInNewTab && LastActive != null && !LastActive.IsDisposed && Windows.Contains(LastActive)) target = LastActive;
            if (target != null)
            {
                target.AddTab(path, select, true);
                target.BringFront();
                return;
            }
            var f = new MainForm();
            if (path == null && Windows.Count == 1 && Settings.RestoreTabs && Settings.Session.Count > 0) f.RestoreSession();
            else f.AddTab(path ?? "", select, true);
            f.Show();
            Native.SetForegroundWindow(f.Handle);
        }

        public static void WindowClosed(MainForm f)
        {
            Windows.Remove(f);
            if (LastActive == f) LastActive = Windows.Count > 0 ? Windows[Windows.Count - 1] : null;
            if (Windows.Count == 0)
            {
                if (!Settings.Resident) Application.ExitThread();
                else Native.TrimMemory();
            }
        }

        // Başlangıçtan sonra yöntemleri arka planda önceden derler: pencereler sonraki açılışlarda anında görünür.
        static void Warmup()
        {
            var t = new Thread(() =>
            {
                try
                {
                    Thread.Sleep(1200);
                    var flags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
                    foreach (var type in typeof(App).Assembly.GetTypes())
                    {
                        if (type == typeof(ArchiveHandle) || type.DeclaringType == typeof(ArchiveHandle) || type.IsGenericTypeDefinition) continue;
                        foreach (var m in type.GetMethods(flags))
                        {
                            if (m.IsAbstract || m.ContainsGenericParameters || (m.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                            try { RuntimeHelpers.PrepareMethod(m.MethodHandle); } catch { }
                        }
                        foreach (var c in type.GetConstructors(flags)) { try { RuntimeHelpers.PrepareMethod(c.MethodHandle); } catch { } }
                    }
                }
                catch { }
            });
            t.IsBackground = true; t.Priority = ThreadPriority.Lowest; t.Start();
        }
    }

    class IpcWindow : NativeWindow
    {
        readonly Queue<string> q = new Queue<string>();
        [DllImport("user32.dll", SetLastError = true)] static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, int action, IntPtr pChangeFilterStruct);
        [DllImport("user32.dll", SetLastError = true)] static extern bool ChangeWindowMessageFilter(uint msg, int action);

        public IpcWindow()
        {
            var cp = new CreateParams { Caption = Program.IpcTitle, Style = unchecked((int)0x80000000), ExStyle = 0x80 };
            CreateHandle(cp);
            // Farklı yetki seviyelerinde çalışan örnekler (örn. yönetici olarak açılmış bir örnek)
            // arasında IPC mesajlarının geçmesini sağla; aksi hâlde simgeye basınca uygulama açılmaz.
            const int MSGFLT_ALLOW = 1;
            try { ChangeWindowMessageFilterEx(Handle, 0x004A, MSGFLT_ALLOW, IntPtr.Zero); } catch { }
            try { ChangeWindowMessageFilter(0x004A, MSGFLT_ALLOW); } catch { }
        }
        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_COPYDATA:
                    {
                        var cds = (Native.COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(Native.COPYDATASTRUCT));
                        string s = Marshal.PtrToStringUni(cds.lpData) ?? "";
                        lock (q) q.Enqueue(s);
                        Native.PostMessage(Handle, Native.WM_APP + 1, IntPtr.Zero, IntPtr.Zero);
                        m.Result = (IntPtr)1;
                        return;
                    }
                case Native.WM_APP + 1:
                    {
                        while (true)
                        {
                            string s;
                            lock (q) { if (q.Count == 0) break; s = q.Dequeue(); }
                            try { App.Open(s); } catch (Exception ex) { try { MessageBox.Show(ex.Message, "Dosya Gezgini"); } catch { } }
                        }
                        return;
                    }
                case Native.WM_SETTINGCHANGE:
                    {
                        string area = m.LParam != IntPtr.Zero ? Marshal.PtrToStringUni(m.LParam) : null;
                        if (area == "ImmersiveColorSet" || area == "WindowsThemeElement") App.ThemeChanged();
                        break;
                    }
                case Native.WM_DEVICECHANGE:
                    DriveCache.RefreshAsync();
                    break;
            }
            base.WndProc(ref m);
        }
    }

    class MouseNavFilter : IMessageFilter
    {
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg == Native.WM_XBUTTONUP)
            {
                var c = Control.FromHandle(m.HWnd);
                var f = c != null ? c.FindForm() as MainForm : null;
                if (f != null && f.Pane != null)
                {
                    int btn = (int)(((long)m.WParam >> 16) & 0xFFFF);
                    if (btn == 1) f.Pane.Back(); else if (btn == 2) f.Pane.Forward();
                    return true;
                }
            }
            return false;
        }
    }

    static class Registration
    {
        const string Verb = "Dosya_Gezgini";
        static readonly string[] Classes = { "Directory", "Drive", "Folder" };
        // "open" = çift tık/Aç, "opennewwindow" = yeni pencerede aç, "explore" = Gezgin'de aç
        static readonly string[] VerbNames = { "open", "opennewwindow", "explore" };
        const string ThisPc20 = @"Software\Classes\CLSID\{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        const string ThisPc52 = @"Software\Classes\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}";
        const string ThisPcArg = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";

        static string Cmd(string exe, string arg) { return "\"" + exe + "\"" + (arg != null ? " \"" + arg + "\"" : ""); }

        public static void EnsureOnStartup()
        {
            // Ilk calistirmada kurulum zaten kayit yaptiysa tekrar kayit yapma (ilk acilista takilma/çökme olusuyordu).
            if (Settings.DefaultExplorer && !IsRegistered(App.ExePath))
            {
                // Kayit (ve kabuk bildirimi) arka planda yapilsin; ilk acilista arayuzu kilitlemesin.
                var rt = new Thread(() => { try { Register(App.ExePath); } catch { } }) { IsBackground = true };
                rt.Start();
            }
            SetAutostart(Settings.Resident);
            if (!Settings.FirstRunDone) { Settings.FirstRunDone = true; Settings.Save(); }
        }

        public static void Sync()
        {
            if (Settings.DefaultExplorer) Register(App.ExePath); else Unregister();
            SetAutostart(Settings.Resident);
        }

        static bool IsRegistered(string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Folder\shell\open\command"))
                    if (k == null || !string.Equals(k.GetValue("") as string, Cmd(exe, "%1"), StringComparison.OrdinalIgnoreCase)) return false;
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Directory\shell\open\command"))
                    if (k == null || !string.Equals(k.GetValue("") as string, Cmd(exe, "%1"), StringComparison.OrdinalIgnoreCase)) return false;
                using (var k = Registry.CurrentUser.OpenSubKey(ThisPc20 + @"\shell\open\command"))
                    if (k == null || !string.Equals(k.GetValue("") as string, Cmd(exe, ThisPcArg), StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }
            catch { return false; }
        }

        static void NotifyShell()
        {
            try { Native.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        // Bir komut değeri bizim exe'mize mi bakıyor?
        static bool Ours(string keyPath, string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(keyPath))
                {
                    string v = k != null ? k.GetValue("") as string : null;
                    return v != null && v.StartsWith("\"" + exe + "\"", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        static void WriteVerb(string shell, string verbName, string exe, string arg)
        {
            string verb = shell + @"\" + verbName;
            using (var k = Registry.CurrentUser.CreateSubKey(verb + @"\command")) { k.SetValue("", Cmd(exe, arg)); k.SetValue("DelegateExecute", ""); }
            // HKLM'deki Explorer COM yönlendiricisini (DelegateExecute) ve bırakma hedefini devre dışı bırak.
            using (var k = Registry.CurrentUser.CreateSubKey(verb)) { k.SetValue("DelegateExecute", ""); k.DeleteValue("DropTarget", false); }
        }

        static void RemoveVerb(string shell, string verbName, string exe)
        {
            string verb = shell + @"\" + verbName;
            if (Ours(verb + @"\command", exe)) Registry.CurrentUser.DeleteSubKeyTree(verb, false);
            else using (var k = Registry.CurrentUser.OpenSubKey(verb, true))
                if (k != null && k.GetValue("DelegateExecute") as string == "") k.DeleteValue("DelegateExecute", false);
        }

        public static void Register(string exe)
        {
            try
            {
                foreach (var c in Classes)
                {
                    string shell = @"Software\Classes\" + c + @"\shell";
                    using (var k = Registry.CurrentUser.CreateSubKey(shell)) k.SetValue("", "open");
                    foreach (var v in VerbNames) WriteVerb(shell, v, exe, "%1");
                    // Eski sürümün "Dosya Gezgini ile aç" fiili artık gerekli değil.
                    using (var k = Registry.CurrentUser.OpenSubKey(shell, true)) if (k != null) k.DeleteSubKeyTree(Verb, false);
                }
                // Masaüstündeki Bu bilgisayar simgesi: CLSID \ shell \ open
                string shell20 = ThisPc20 + @"\shell";
                using (var k = Registry.CurrentUser.CreateSubKey(shell20)) k.SetValue("", "open");
                WriteVerb(shell20, "open", exe, ThisPcArg);
                WriteVerb(shell20, "opennewwindow", exe, ThisPcArg);
                // Win+E / yeni pencere: {52205fd8...} opennewwindow
                WriteVerb(ThisPc52 + @"\shell", "opennewwindow", exe, null);
                NotifyShell();
            }
            catch { }
        }

        static void RemoveClsid(string clsid, string exe)
        {
            string shell = clsid + @"\shell";
            foreach (var v in VerbNames) RemoveVerb(shell, v, exe);
            // Kendi oluşturduğumuz boş kabuk/CLSID anahtarlarını temizle.
            try { Registry.CurrentUser.DeleteSubKey(shell, false); } catch { }
            try { Registry.CurrentUser.DeleteSubKey(clsid, false); } catch { }
        }

        public static void Unregister()
        {
            try
            {
                string exe = App.ExePath;
                foreach (var c in Classes)
                {
                    string shell = @"Software\Classes\" + c + @"\shell";
                    foreach (var v in VerbNames) RemoveVerb(shell, v, exe);
                    using (var sh = Registry.CurrentUser.OpenSubKey(shell, true))
                    {
                        if (sh == null) continue;
                        string def = sh.GetValue("") as string;
                        if (string.Equals(def, Verb) || string.Equals(def, "open")) sh.DeleteValue("", false);
                        if (sh.OpenSubKey(Verb) != null) sh.DeleteSubKeyTree(Verb, false);
                    }
                }
                RemoveClsid(ThisPc20, exe); RemoveClsid(ThisPc52, exe);
                NotifyShell();
            }
            catch { }
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (k == null) return;
                    if (on) k.SetValue("Dosya Gezgini", "\"" + App.ExePath + "\" --background");
                    else k.DeleteValue("Dosya Gezgini", false);
                }
            }
            catch { }
        }
    }
}
