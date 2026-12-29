using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    static class ColumnGuard { public static bool ByUser; }

    // Ekran kapanıp açılınca Windows pencereleri taşır/boyutlandırır. Kullanıcının bıraktığı yerleşim
    // saklanır ve ekran düzeni geri geldiğinde aynen uygulanır (zamanlayıcı/bekleme yok).
    partial class MainForm
    {
        delegate bool MonitorProc(IntPtr mon, IntPtr hdc, ref Native.RECT r, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorProc proc, IntPtr data);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr hwnd, ref Guid setting, int flags);

        Rectangle userBounds; bool userMax, displayDirty, guardOn, restoring, queued, powerHooked;
        string userScreens;

        internal float UiScale { get { return formScale; } }

        static string Screens()
        {
            var sb = new StringBuilder();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr mon, IntPtr hdc, ref Native.RECT r, IntPtr d)
            {
                var c = new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
                sb.Append(r.Left).Append(',').Append(r.Top).Append(',').Append(r.Right).Append(',').Append(r.Bottom)
                  .Append('@').Append(Native.DpiScaleAt(c, 1f)).Append(';');
                return true;
            }, IntPtr.Zero);
            return sb.ToString();
        }

        void StartLayoutGuard()
        {
            guardOn = true;
            Record();
            if (powerHooked) return;
            powerHooked = true;
            var displayState = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47"); // GUID_CONSOLE_DISPLAY_STATE
            try { RegisterPowerSettingNotification(Handle, ref displayState, 0); } catch { }
        }

        void Record()
        {
            if (WindowState == FormWindowState.Minimized) return;
            userScreens = Screens();
            userMax = WindowState == FormWindowState.Maximized;
            var r = userMax ? RestoreBounds : Bounds;
            if (r.Width > 200 && r.Height > 200) userBounds = r;
        }

        // Kullanıcı pencereye dokundu: bundan sonraki yerleşim onun tercihidir.
        void UserTookOver()
        {
            if (!displayDirty || WindowState == FormWindowState.Minimized) return;
            displayDirty = false;
            Record();
        }

        void GuardBefore(ref Message m)
        {
            if (!guardOn || restoring) return;
            switch (m.Msg)
            {
                case 0x007E: displayDirty = true; break; // WM_DISPLAYCHANGE
                case 0x0218: // WM_POWERBROADCAST: uyku ya da ekran kapandı
                    int w = (int)(long)m.WParam;
                    if (w == 0x0004 || (w == 0x8013 && Marshal.ReadInt32(m.LParam, 20) == 0)) displayDirty = true;
                    break;
                case 0x0021: // WM_MOUSEACTIVATE
                case 0x00A1: // WM_NCLBUTTONDOWN
                case 0x0231: // WM_ENTERSIZEMOVE
                    UserTookOver(); break;
                case 0x0112: // WM_SYSCOMMAND: boyutlandır, taşı, büyüt, geri al
                    int sc = (int)((long)m.WParam & 0xFFF0);
                    if (sc == 0xF000 || sc == 0xF010 || sc == 0xF030 || sc == 0xF120) UserTookOver();
                    break;
            }
        }

        void GuardAfter(int msg)
        {
            if (!guardOn || restoring || (msg != 0x0047 && msg != 0x007E)) return; // WM_WINDOWPOSCHANGED
            bool winKey = (GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0;
            if (winKey) displayDirty = false; // Win+ok ile yerleştirme
            else if (!displayDirty && Screens() != userScreens) displayDirty = true;
            if (!displayDirty) { Record(); return; }
            if (queued || !IsHandleCreated) return;
            queued = true;
            BeginInvoke((Action)Restore);
        }

        void Restore()
        {
            queued = false;
            if (!displayDirty || IsDisposed || userBounds.IsEmpty || WindowState == FormWindowState.Minimized) return;
            if (Screens() != userScreens) return; // monitörler henüz geri gelmedi
            bool isMax = WindowState == FormWindowState.Maximized;
            bool same = isMax == userMax && (userMax
                ? Screen.FromHandle(Handle).DeviceName == Screen.FromRectangle(userBounds).DeviceName
                : Bounds == userBounds);
            if (same) return;
            restoring = true;
            try
            {
                if (isMax) WindowState = FormWindowState.Normal;
                Bounds = userBounds;
                if (Bounds != userBounds) Bounds = userBounds; // DPI değişimi ilk atamayı ezebilir
                if (userMax) WindowState = FormWindowState.Maximized;
            }
            finally { restoring = false; }
            RestoreColumns();
        }

        void RestoreColumns()
        {
            if (IsDisposed) return;
            var s = Theme.Scale;
            if (Math.Abs(s - formScale) > 0.001f) Theme.SetScale(formScale);
            EachPane(p => { if (p.Host == this) { p.BuildColumns(); p.List.Invalidate(); } });
        }
    }
}
