using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Dosya_Gezgini_Kurulum
{
    // Kurulum programi: dili ve vurgu rengini sistemden alir; koyu/acik temaya uyar.
    // Dosya Gezgini.exe ve bagimlilik dll'leri bu exe'nin icine gomulu gelir.
    static class Program
    {
        public static bool Tr;
        public static string L(string tr, string en) { return Tr ? tr : en; }

        [STAThread]
        static void Main(string[] args)
        {
            Tr = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";
            C.Init();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool uninstall = args.Length > 0 && (args[0] == "--uninstall" || args[0] == "/uninstall");
            if (uninstall)
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                if (MessageBoxYes(L("Dosya Gezgini kaldırılsın mı?", "Remove Dosya Gezgini?"), L("Kaldır", "Remove")))
                    Uninstall(dir);
                return;
            }
            Application.Run(new SetupForm());
        }

        static bool MessageBoxYes(string text, string title)
        {
            using (var f = new Form())
            {
                f.Text = title;
                f.BackColor = C.Bg;
                f.ForeColor = C.Text;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.ClientSize = new Size(C.S(440), C.S(170));
                f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.Font = new Font("Segoe UI", 9.5f);
                var lbl = new Label { Text = text, Left = C.S(24), Top = C.S(22), Width = C.S(392), Height = C.S(56), ForeColor = C.Text, BackColor = C.Bg, Font = new Font("Segoe UI", 9.5f) };
                int bw = C.S(108), bh = C.S(36), by = C.S(110);
                var yes = MakeBtn(L("Evet", "Yes"), C.S(440) - C.S(24) - bw - C.S(10) - bw, by, true);
                var no = MakeBtn(L("Hayır", "No"), C.S(440) - C.S(24) - bw, by, false);
                yes.Click += (s, e) => { f.DialogResult = DialogResult.Yes; f.Close(); };
                no.Click += (s, e) => { f.DialogResult = DialogResult.No; f.Close(); };
                f.Controls.Add(lbl); f.Controls.Add(yes); f.Controls.Add(no);
                f.AcceptButton = yes; f.CancelButton = no;
                f.HandleCreated += (s, e) => C.StyleTitleBar(f);
                f.Shown += (s, e) => C.StyleTitleBar(f);
                return f.ShowDialog() == DialogResult.Yes;
            }
        }

        public static Button MakeBtn(string text, int x, int y, bool primary)
        {
            var b = new Button();
            b.Text = text; b.Left = x; b.Top = y; b.Width = C.S(108); b.Height = C.S(36);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            if (primary)
            {
                b.BackColor = C.Accent; b.ForeColor = C.TextOnAccent; b.FlatAppearance.BorderColor = C.AccentDark;
            }
            else
            {
                b.BackColor = C.Panel; b.ForeColor = C.Text; b.FlatAppearance.BorderColor = C.Border;
            }
            b.Font = new Font("Segoe UI", 9.5f);
            return b;
        }

        static void Uninstall(string dir)
        {
            string exe = Path.Combine(dir, "Dosya Gezgini.exe");
            try
            {
                if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe, "--unregister") { UseShellExecute = false, CreateNoWindow = true }).WaitForExit(5000);
            }
            catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Dosya Gezgini", false); } catch { }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    if (k != null) k.DeleteValue("Dosya Gezgini", false);
            }
            catch { }
            string desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Dosya Gezgini.lnk");
            string startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), @"Programs\Dosya Gezgini.lnk");
            try { if (File.Exists(desktop)) File.Delete(desktop); } catch { }
            try { if (File.Exists(startMenu)) File.Delete(startMenu); } catch { }

            string self = Assembly.GetExecutingAssembly().Location;
            foreach (string f in Directory.GetFiles(dir))
            {
                if (string.Equals(f, self, StringComparison.OrdinalIgnoreCase)) continue;
                try { File.Delete(f); } catch { }
            }
            try
            {
                string cmd = "ping 127.0.0.1 -n 3 >nul & del /f /q \"" + self + "\" & rmdir /s /q \"" + dir + "\"";
                Process.Start(new ProcessStartInfo("cmd.exe", "/c " + cmd) { UseShellExecute = false, CreateNoWindow = true });
            }
            catch { }
        }
    }

    static class C
    {
        public static Color Bg, Panel, Panel2, Border, Text, Dim, Accent, AccentDark, AccentLight, TextOnAccent;
        public static bool Dark, Win11Style;
        public static float Scale = 1f;
        public static int S(int v) { return (int)Math.Round(v * Scale); }
        static Color Cc(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb(255, (int)(a.R * t + b.R * (1 - t)), (int)(a.G * t + b.G * (1 - t)), (int)(a.B * t + b.B * (1 - t)));
        }

        public static void Init()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f; } catch { }
            Dark = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    if (k != null) Dark = Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
            }
            catch { }
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int b;
                    if (k != null && int.TryParse(k.GetValue("CurrentBuildNumber") as string, out b)) Win11Style = b >= 22000;
                }
            }
            catch { }

            Color acc = Cc(0x0078D4);
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var pal = k != null ? k.GetValue("AccentPalette") as byte[] : null;
                    if (pal != null && pal.Length >= 20)
                        acc = Color.FromArgb(255, pal[12], pal[13], pal[14]);
                    else
                    {
                        using (var d = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                        {
                            object v = d != null ? d.GetValue("AccentColor") : null;
                            if (v != null)
                            {
                                uint u = unchecked((uint)Convert.ToInt32(v));
                                acc = Color.FromArgb(255, (int)(u & 255), (int)((u >> 8) & 255), (int)((u >> 16) & 255));
                            }
                        }
                    }
                }
            }
            catch { }
            Accent = acc;
            AccentDark = Blend(acc, Color.Black, 0.78);
            AccentLight = Blend(acc, Color.White, Dark ? 0.55 : 0.75);
            double lum = 0.299 * acc.R + 0.587 * acc.G + 0.114 * acc.B;
            TextOnAccent = lum > 150 ? Color.Black : Color.White;

            if (Dark)
            {
                Bg = Cc(0x202020); Panel = Cc(0x2B2B2B); Panel2 = Cc(0x323232);
                Border = Cc(0x4E4E4E); Text = Cc(0xF2F2F2); Dim = Cc(0xAAAAAA);
            }
            else
            {
                Bg = Cc(0xF9F9F9); Panel = Cc(0xF3F3F3); Panel2 = Cc(0xFFFFFF);
                Border = Cc(0xD1D1D1); Text = Cc(0x1B1B1B); Dim = Cc(0x5F5F5F);
            }
            try { SetPreferredAppMode_(Dark ? 2 : 3); FlushMenuThemes_(); } catch { }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode_(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes_();

        public static void StyleTitleBar(Form f)
        {
            if (f == null || !f.IsHandleCreated) return;
            try
            {
                int v = Dark ? 1 : 0;
                if (DwmSetWindowAttribute(f.Handle, 20, ref v, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref v, 4);
                int c = Win11Style ? 2 : 1;
                DwmSetWindowAttribute(f.Handle, 33, ref c, 4);
            }
            catch { }
        }
    }

    class SetupForm : Form
    {
        readonly TextBox folderBox;
        readonly Button btnBrowse;
        readonly CheckBox chkDesktop, chkStart, chkDefault;
        readonly Button btnInstall, btnCancel, btnOpen;
        readonly Panel barBg, barFill;
        readonly Label statusLbl, doneLbl;
        string targetExe;

        static readonly string[] DllNames = {
            "SharpCompress.dll", "Microsoft.Bcl.AsyncInterfaces.dll",
            "System.Threading.Tasks.Extensions.dll", "System.Text.Encoding.CodePages.dll",
            "System.Memory.dll", "System.Buffers.dll",
            "System.Runtime.CompilerServices.Unsafe.dll", "System.Numerics.Vectors.dll"
        };

        public SetupForm()
        {
            int W = C.S(620);
            int margin = C.S(28);
            int contentW = W - margin * 2;

            Text = Program.L("Dosya Gezgini - Kurulum", "Dosya Gezgini - Setup");
            BackColor = C.Bg; ForeColor = C.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(W, C.S(480));
            MaximizeBox = false; MinimizeBox = false;
            Font = new Font("Segoe UI", 9.5f);
            HandleCreated += (s, e) => C.StyleTitleBar(this);
            Shown += (s, e) => C.StyleTitleBar(this);

            var head = new Panel { Left = 0, Top = 0, Width = W, Height = C.S(100), BackColor = C.Panel };
            var titleLbl = new Label { Text = "Dosya Gezgini", Left = margin, Top = C.S(18), Width = contentW, Height = C.S(36),
                Font = new Font("Segoe UI", 18, FontStyle.Bold), ForeColor = C.Text, BackColor = Color.Transparent };
            var subLbl = new Label { Text = Program.L("Kurulum sihirbazı", "Setup wizard"), Left = margin, Top = C.S(58), Width = contentW, Height = C.S(26), ForeColor = C.Dim, BackColor = Color.Transparent };
            head.Controls.Add(titleLbl); head.Controls.Add(subLbl);
            Controls.Add(head);
            var line = new Panel { Left = 0, Top = C.S(100), Width = W, Height = 1, BackColor = C.Border };
            Controls.Add(line);

            var lblFolder = new Label { Text = Program.L("Kurulum klasörü:", "Installation folder:"), Left = margin, Top = C.S(124), Width = contentW, Height = C.S(24), ForeColor = C.Text };
            Controls.Add(lblFolder);

            int browseW = C.S(118);
            folderBox = new TextBox { Left = margin, Top = C.S(152), Width = contentW - browseW - C.S(10), Height = C.S(30), BackColor = C.Panel2, ForeColor = C.Text, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f),
                Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Dosya Gezgini") };
            Controls.Add(folderBox);
            btnBrowse = Program.MakeBtn(Program.L("Göz at", "Browse"), margin + contentW - browseW + C.S(10), C.S(149), false);
            btnBrowse.Width = browseW;
            btnBrowse.Click += (s, e) =>
            {
                using (var d = new FolderBrowserDialog())
                {
                    d.Description = Program.L("Kurulum klasörü seçin", "Select installation folder");
                    d.SelectedPath = folderBox.Text;
                    if (d.ShowDialog() == DialogResult.OK) folderBox.Text = d.SelectedPath;
                }
            };
            Controls.Add(btnBrowse);

            chkDesktop = MakeChk(Program.L("Masaüstü simgesi oluştur", "Create desktop shortcut"), true, C.S(202));
            chkStart = MakeChk(Program.L("Başlat menüsüne simge ekle", "Add Start menu shortcut"), true, C.S(236));
            chkDefault = MakeChk(Program.L("Varsayılan dosya yöneticisi yap", "Make default file manager"), true, C.S(270));
            Controls.Add(chkDesktop); Controls.Add(chkStart); Controls.Add(chkDefault);

            statusLbl = new Label { Text = Program.L("Hazır. Kurmak için Kur'a basın.", "Ready. Click Install to continue."),
                Left = margin, Top = C.S(314), Width = contentW, Height = C.S(52), ForeColor = C.Dim, Font = new Font("Segoe UI", 9.5f) };
            Controls.Add(statusLbl);

            barBg = new Panel { Left = margin, Top = C.S(372), Width = contentW, Height = C.S(12), BackColor = C.Panel2 };
            barFill = new Panel { Left = 0, Top = 0, Width = 0, Height = C.S(12), BackColor = C.Accent };
            barBg.Controls.Add(barFill);
            Controls.Add(barBg);

            doneLbl = new Label { Text = "", Left = margin, Top = C.S(394), Width = contentW, Height = C.S(26), ForeColor = C.AccentLight, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            Controls.Add(doneLbl);

            int bw = C.S(118), bh = C.S(38);
            btnCancel = Program.MakeBtn(Program.L("Vazgeç", "Cancel"), W - C.S(28) - bw - C.S(10) - bw, C.S(428), false);
            btnCancel.Width = bw; btnCancel.Height = bh;
            btnCancel.Click += (s, e) => Close();
            btnInstall = Program.MakeBtn(Program.L("Kur", "Install"), W - C.S(28) - bw, C.S(428), true);
            btnInstall.Width = bw; btnInstall.Height = bh;
            btnInstall.Click += (s, e) => DoInstall();
            btnOpen = Program.MakeBtn(Program.L("Aç", "Open"), W - C.S(28) - bw, C.S(428), true);
            btnOpen.Width = bw; btnOpen.Height = bh;
            btnOpen.Visible = false;
            btnOpen.Click += (s, e) => { try { Process.Start("explorer.exe", "\"" + targetExe + "\""); } catch { try { Process.Start(targetExe); } catch { } } Close(); };
            Controls.Add(btnCancel); Controls.Add(btnInstall); Controls.Add(btnOpen);
        }

        CheckBox MakeChk(string text, bool on, int top)
        {
            var c = new CheckBox();
            c.Text = text; c.Checked = on;
            c.Left = C.S(28); c.Top = top; c.Width = ClientSize.Width - C.S(56); c.Height = C.S(28);
            c.ForeColor = C.Text; c.BackColor = C.Bg;
            c.Font = new Font("Segoe UI", 9.5f);
            return c;
        }

        void SetBar(int pct)
        {
            barFill.Width = (int)(barBg.Width * Math.Max(0, Math.Min(100, pct)) / 100.0);
        }

        void DoInstall()
        {
            string dir = folderBox.Text.Trim();
            if (string.IsNullOrEmpty(dir)) { statusLbl.Text = Program.L("Bir kurulum klasörü seçin.", "Please select an installation folder."); return; }

            btnInstall.Enabled = false; btnBrowse.Enabled = false;
            chkDesktop.Enabled = chkStart.Enabled = chkDefault.Enabled = false;

            try
            {
                Directory.CreateDirectory(dir);
                targetExe = Path.Combine(dir, "Dosya Gezgini.exe");

                var asm = Assembly.GetExecutingAssembly();
                var names = new List<string>();
                names.Add("Dosya Gezgini.exe");
                foreach (string d in DllNames) names.Add(d);

                int i = 0;
                foreach (string name in names)
                {
                    string res = "Dosya_Gezgini_Kurulum." + name;
                    using (Stream st = asm.GetManifestResourceStream(res))
                    {
                        if (st == null)
                        {
                            foreach (string rn in asm.GetManifestResourceNames())
                                if (rn.EndsWith(name)) { using (Stream s2 = asm.GetManifestResourceStream(rn)) { WriteStream(s2, Path.Combine(dir, name)); } goto next; }
                            continue;
                        }
                        WriteStream(st, Path.Combine(dir, name));
                    }
                next:
                    i++;
                    SetBar(i * 100 / names.Count);
                    statusLbl.Text = Program.L("Yazılıyor: ", "Writing: ") + name;
                    Application.DoEvents();
                }

                if (chkDesktop.Checked)
                    MakeShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Dosya Gezgini.lnk"), targetExe, dir);
                if (chkStart.Checked)
                {
                    string dir2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
                    Directory.CreateDirectory(dir2);
                    MakeShortcut(Path.Combine(dir2, "Dosya Gezgini.lnk"), targetExe, dir);
                }

                try { File.Copy(Assembly.GetExecutingAssembly().Location, Path.Combine(dir, "Kaldir.exe"), true); } catch { }

                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Dosya Gezgini"))
                    {
                        k.SetValue("DisplayName", "Dosya Gezgini");
                        k.SetValue("DisplayVersion", "1.0");
                        k.SetValue("Publisher", "Dosya Gezgini");
                        k.SetValue("InstallLocation", dir);
                        k.SetValue("DisplayIcon", targetExe + ",0");
                        k.SetValue("UninstallString", "\"" + Path.Combine(dir, "Kaldir.exe") + "\" --uninstall");
                        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    }
                }
                catch { }

                if (chkDefault.Checked)
                {
                    try { Process.Start(new ProcessStartInfo(targetExe, "--register") { UseShellExecute = false, CreateNoWindow = true }).WaitForExit(5000); } catch { }
                }

                SetBar(100);
                statusLbl.Text = Program.L("Kurulum tamamlandı.", "Installation completed.");
                doneLbl.Text = Program.L("Tamamlandı: ", "Completed: ") + dir;
                btnOpen.Visible = true; btnInstall.Visible = false;
                btnCancel.Text = Program.L("Kapat", "Close");
            }
            catch (Exception ex)
            {
                statusLbl.Text = Program.L("Hata: ", "Error: ") + ex.Message;
                btnInstall.Enabled = true;
            }
        }

        static void WriteStream(Stream st, string dest)
        {
            using (var fs = new FileStream(dest, FileMode.Create, FileAccess.Write))
                st.CopyTo(fs);
        }

        static void MakeShortcut(string lnk, string target, string workdir)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type scType = sc.GetType();
                scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target });
                scType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { workdir });
                scType.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                scType.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { "Dosya Gezgini" });
                scType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }
    }
}
