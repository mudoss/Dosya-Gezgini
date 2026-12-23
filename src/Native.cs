using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Dosya_Gezgini
{
    static class Native
    {
        public const int WM_COPYDATA = 0x004A, WM_SETTINGCHANGE = 0x001A, WM_DEVICECHANGE = 0x0219, WM_APP = 0x8000;
        public const int WM_CONTEXTMENU = 0x007B, WM_INITMENUPOPUP = 0x0117, WM_DRAWITEM = 0x002B, WM_MEASUREITEM = 0x002C, WM_MENUCHAR = 0x0120, WM_XBUTTONUP = 0x020C;
        public const int LVM_GETHEADER = 0x101F, LVM_SETITEMSTATE = 0x102B, LVM_GETITEMSTATE = 0x102C, LVM_SETCOLUMNWIDTH = 0x101E, LVM_SETICONSPACING = 0x1035;
        // Not: LVM_SETITEMSIZE diye bir ListView mesaji yoktur. 0x1029 (LVM_FIRST+41) = LVM_GETORIGIN'dir
        // ve lParam'i POINT* olarak yazar; sayi gonderilirse erisim ihlali (crash) olur. Kullanilmaz!
        // Hucre boyutu yalnizca LVM_SETICONSPACING (0x1035) ile ayarlanir.

        [StructLayout(LayoutKind.Sequential)] public struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        // Monitör başına DPI: eski Windows sürümlerinde çağrılar yoksa verilen yedek ölçek döner.
        public static float DpiScaleAt(Point p, float fallback)
        {
            try
            {
                IntPtr mon = MonitorFromPoint(new POINT { X = p.X, Y = p.Y }, 2); // en yakın monitör
                uint x, y;
                if (mon != IntPtr.Zero && GetDpiForMonitor(mon, 0, out x, out y) == 0 && x > 0) return x / 96f;
            }
            catch { }
            return fallback;
        }
        public static float DpiScaleOfWindow(IntPtr hwnd, float fallback)
        {
            try { uint d = GetDpiForWindow(hwnd); if (d > 0) return d / 96f; } catch { }
            return fallback;
        }
        public static int VScrollWidth(float scale)
        {
            try { return GetSystemMetricsForDpi(2, (uint)Math.Round(96 * scale)); } catch { return System.Windows.Forms.SystemInformation.VerticalScrollBarWidth; }
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct LVITEM
        {
            public uint mask; public int iItem; public int iSubItem; public uint state; public uint stateMask;
            public IntPtr pszText; public int cchTextMax; public int iImage; public IntPtr lParam; public int iIndent;
            public int iGroupId; public uint cColumns; public IntPtr puColumns; public IntPtr piColFmt; public int iGroup;
        }

        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref LVITEM l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool LockWindowUpdate(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("comctl32.dll")] public static extern IntPtr ImageList_GetIcon(IntPtr himl, int i, uint flags);
        [StructLayout(LayoutKind.Sequential)] public struct HDHITTESTINFO { public POINT pt; public uint flags; public int iItem; }
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref HDHITTESTINFO l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref RECT l);

        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr h, string app, string ids);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode_(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes_();

        public static void SetAppDark(bool dark)
        {
            try { SetPreferredAppMode_(dark ? 2 : 3); FlushMenuThemes_(); } catch { }
        }

        public static void StyleWindow(IntPtr h, bool dark, bool round)
        {
            try
            {
                int v = dark ? 1 : 0;
                if (DwmSetWindowAttribute(h, 20, ref v, 4) != 0) DwmSetWindowAttribute(h, 19, ref v, 4);
                int c = round ? 2 : 1;
                DwmSetWindowAttribute(h, 33, ref c, 4);
            }
            catch { }
        }

        public static void StyleMenuWindow(IntPtr h, bool round)
        {
            try { int c = round ? 3 : 1; DwmSetWindowAttribute(h, 33, ref c, 4); } catch { }
        }

        // ---- görev çubuğu ilerleme (ITaskbarList3) ----
        [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ITaskbarList3
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
            void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fFullscreen);
            void SetProgressValue(IntPtr hwnd, ulong ullCompleted, ulong ullTotal);
            void SetProgressState(IntPtr hwnd, int tbpFlags);
        }
        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
        public class TaskbarList { }

        public const int TBPF_NOPROGRESS = 0;
        public const int TBPF_INDETERMINATE = 0x1;
        public const int TBPF_NORMAL = 0x2;
        public const int TBPF_ERROR = 0x4;
        public const int TBPF_PAUSED = 0x8;

        static ITaskbarList3 taskbarList;
        static ITaskbarList3 TaskbarListInstance
        {
            get
            {
                if (taskbarList == null)
                {
                    taskbarList = (ITaskbarList3)new TaskbarList();
                    taskbarList.HrInit();
                }
                return taskbarList;
            }
        }
        public static void TaskbarSetProgressState(IntPtr hwnd, int state)
        {
            try { if (hwnd != IntPtr.Zero) TaskbarListInstance.SetProgressState(hwnd, state); } catch { }
        }
        public static void TaskbarSetProgressValue(IntPtr hwnd, ulong completed, ulong total)
        {
            try { if (hwnd != IntPtr.Zero) TaskbarListInstance.SetProgressValue(hwnd, completed, total); } catch { }
        }

        // ---- dosya sistemi ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public uint cLow, cHigh, aLow, aHigh, wLow, wHigh;
            public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileEx(string name, int infoLevel, out WIN32_FIND_DATA data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool FindNextFile(IntPtr h, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll")] public static extern bool FindClose(IntPtr h);

        public delegate uint CopyProgressRoutine(long total, long transferred, long streamSize, long streamTransferred, uint streamNo, uint reason, IntPtr hSrc, IntPtr hDst, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CopyFileEx(string src, string dst, CopyProgressRoutine cb, IntPtr data, ref int cancel, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool MoveFileEx(string src, string dst, uint flags);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] public static extern bool SetThreadPriority(IntPtr h, int p);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] public static extern int StrCmpLogicalW(string a, string b);

        public static void TrimMemory()
        {
            try { GC.Collect(); SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1)); } catch { }
        }

        public static string LongPath(string p)
        {
            if (p.Length < 248 || p.StartsWith(@"\\?\")) return p;
            return p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;
        }

        // ---- shell ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO sfi, int cb, uint flags);
        public const uint SHGFI_SYSICONINDEX = 0x4000, SHGFI_USEFILEATTRIBUTES = 0x10, SHGFI_TYPENAME = 0x400, SHGFI_SMALLICON = 1, SHGFI_DISPLAYNAME = 0x200;
        [DllImport("shell32.dll", EntryPoint = "#727")] public static extern int SHGetImageList(int iImageList, ref Guid riid, out IntPtr ppv);
        [DllImport("comctl32.dll")] public static extern bool ImageList_Draw(IntPtr himl, int i, IntPtr hdc, int x, int y, int style);
        [DllImport("comctl32.dll")] public static extern bool ImageList_GetIconSize(IntPtr himl, out int cx, out int cy);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool SHObjectProperties(IntPtr hwnd, uint type, string obj, string page);
        [DllImport("shell32.dll")] public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo; public ushort fFlags;
            public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
        public struct SHFILEOPSTRUCT32
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo; public ushort fFlags;
            public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int SHFileOperation64(ref SHFILEOPSTRUCT op);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int SHFileOperation32(ref SHFILEOPSTRUCT32 op);

        // SHFileOperation ilk kilitli dosyada tüm işlemi bırakır. Önce hepsi tek seferde denenir (hızlı yol);
        // hata olursa kalanlar tek tek, silinemeyen klasörlerin ise içi tek tek silinir.
        // Dönüş koduna güvenilmez (kilitli dosyada "iptal edildi" de dönebiliyor): ölçüt öğenin hâlâ durup durmadığı.
        public static int DeleteShell(IntPtr hwnd, string[] paths, bool recycle)
        {
            if (recycle) ShellDelete(hwnd, paths, true); // kalıcı silmede kabuk kullanılmaz
            int left = 0;
            foreach (var p in paths)
            {
                DeleteEach(hwnd, p, recycle);
                if (Exists(p)) left++;
            }
            return left;
        }

        static bool Exists(string p) { return System.IO.File.Exists(p) || System.IO.Directory.Exists(p); }

        static void DeleteEach(IntPtr hwnd, string path, bool recycle)
        {
            try
            {
                if (!Exists(path)) return;
                if (!recycle) DeleteDirect(path);
                else ShellDelete(hwnd, new[] { path }, true);
                if (!System.IO.Directory.Exists(path)) return;
                // Bağlantı klasörlerinin (junction) içine girilmez: hedefteki dosyalar silinmesin.
                if ((System.IO.File.GetAttributes(path) & System.IO.FileAttributes.ReparsePoint) != 0) return;
                var children = System.IO.Directory.GetFileSystemEntries(path);
                if (recycle && children.Length > 0) ShellDelete(hwnd, children, true); // önce toplu: dosya başına kabuk çağrısı yavaş
                foreach (var c in children) DeleteEach(hwnd, c, recycle);
                if (System.IO.Directory.GetFileSystemEntries(path).Length == 0)
                {
                    if (!recycle) DeleteDirect(path);
                    else ShellDelete(hwnd, new[] { path }, true);
                }
            }
            catch { } // erişilemeyen öğe atlanır, diğerleri devam eder
        }

        // Kalıcı silme: kabuğa bağlı kalmadan doğrudan. Klasör yalnızca boşsa veya bağlantıysa kaldırılır.
        static void DeleteDirect(string path)
        {
            try
            {
                var at = System.IO.File.GetAttributes(path);
                if ((at & System.IO.FileAttributes.ReadOnly) != 0) System.IO.File.SetAttributes(path, at & ~System.IO.FileAttributes.ReadOnly);
                if ((at & System.IO.FileAttributes.Directory) != 0) System.IO.Directory.Delete(path, false);
                else System.IO.File.Delete(path);
            }
            catch { }
        }

        static int ShellDelete(IntPtr hwnd, string[] paths, bool recycle)
        {
            string from = string.Join("\0", paths) + "\0\0";
            // NOCONFIRMATION | NOERRORUI; Geri Dönüşüm: SILENT | ALLOWUNDO | WANTNUKEWARNING
            ushort flags = (ushort)(0x10 | 0x400 | (recycle ? 0x40 | 0x4 | 0x4000 : 0));
            if (IntPtr.Size == 8)
            {
                var op = new SHFILEOPSTRUCT { hwnd = hwnd, wFunc = 3, pFrom = from, fFlags = flags };
                return SHFileOperation64(ref op);
            }
            var o2 = new SHFILEOPSTRUCT32 { hwnd = hwnd, wFunc = 3, pFrom = from, fFlags = flags };
            return SHFileOperation32(ref o2);
        }

        // ---- sağ tık menüsü ----
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHParseDisplayName(string name, IntPtr bc, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("shell32.dll")] public static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr pidlLast);
        [DllImport("shell32.dll")] public static extern IntPtr ILFindLastID(IntPtr pidl);
        [DllImport("shell32.dll")] public static extern void ILFree(IntPtr pidl);
        [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr h);
        [DllImport("user32.dll")] public static extern int TrackPopupMenuEx(IntPtr h, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool InsertMenu(IntPtr h, uint pos, uint flags, UIntPtr id, string text);
        [DllImport("user32.dll")] public static extern uint GetMenuDefaultItem(IntPtr h, uint byPos, uint flags);
    }
}
