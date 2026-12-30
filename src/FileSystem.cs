using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    class FileItem
    {
        public string Name, FullPath, Ext = "", ArcKey;
        public bool IsDir;
        public long Size = -1;
        public DateTime Modified, Created;
        public uint Attr;
        public int Icon = -1;
        public bool CustomIcon;
        public bool IsSystemDrive;
        public int DriveKind;   // 0 sabit, 1 çıkarılabilir, 2 CD/DVD, 3 ağ
        public int Kind;           // 0 dosya sistemi, 1 sürücü, 2 arşiv içi
        public long Free = -1, Total = -1;
        public string Label, TypeLabel;
        public bool IsHidden { get { return (Attr & 2) != 0; } }
        public bool IsArchive { get { return !IsDir && Kind == 0 && Archives.IsArchiveExt(Ext); } }
        // İçinde 7z/RAR gömülü kurulum .exe'si (ör. AMD sürücüsü); yalnızca menü açılırken denetlenir.
        public bool IsSfx { get { return !IsDir && Kind == 0 && string.Equals(Ext, ".exe", StringComparison.OrdinalIgnoreCase) && ArchiveHandle.FindEmbedded(FullPath) >= 0; } }
    }

    static class Archives
    {
        static readonly HashSet<string> exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".tbz", ".tbz2", ".xz", ".txz", ".cbz", ".cbr", ".lz" };
        public static bool IsArchiveExt(string ext) { return exts.Contains(ext ?? ""); }

        // "C:\a\b.zip\x\y" -> arşiv = C:\a\b.zip, iç = x/y
        public static bool Resolve(string path, out string arc, out string inner)
        {
            arc = null; inner = "";
            string p = path.TrimEnd('\\');
            string rest = "";
            int guard = 0;
            while (!string.IsNullOrEmpty(p) && guard++ < 64)
            {
                bool isFile = false;
                try { isFile = File.Exists(p); } catch { }
                if (isFile)
                {
                    if (IsArchiveExt(Path.GetExtension(p)) || (string.Equals(Path.GetExtension(p), ".exe", StringComparison.OrdinalIgnoreCase) && ArchiveHandle.FindEmbedded(p) >= 0)) { arc = p; inner = rest.Trim('/'); return true; }
                    return false;
                }
                string name = Path.GetFileName(p);
                string parent = Path.GetDirectoryName(p);
                if (parent == null) return false;
                rest = name + (rest.Length > 0 ? "/" + rest : "");
                p = parent;
            }
            return false;
        }
    }

    static class Lister
    {
        const int FIND_FIRST_EX_LARGE_FETCH = 2;

        static DateTime FT(uint lo, uint hi)
        {
            try { long t = ((long)hi << 32) | lo; return t <= 0 ? DateTime.MinValue : DateTime.FromFileTime(t); } catch { return DateTime.MinValue; }
        }

        public static List<FileItem> List(string dir, bool hidden, bool system)
        {
            var res = new List<FileItem>();
            string pat = Native.LongPath(dir.EndsWith("\\") ? dir + "*" : dir + "\\*");
            Native.WIN32_FIND_DATA d;
            IntPtr h = Native.FindFirstFileEx(pat, 1, out d, 0, IntPtr.Zero, FIND_FIRST_EX_LARGE_FETCH);
            if (h == (IntPtr)(-1))
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 2 || err == 3) throw new DirectoryNotFoundException();
                if (err == 5) throw new UnauthorizedAccessException();
                if (err == 18) return res;
                throw new System.ComponentModel.Win32Exception(err);
            }
            try
            {
                do
                {
                    string n = d.cFileName;
                    if (n == "." || n == "..") continue;
                    uint a = d.dwFileAttributes;
                    bool isH = (a & 2) != 0, isS = (a & 4) != 0;
                    if (isH && isS && !system) continue;
                    if (isH && !hidden) continue;
                    var it = new FileItem();
                    it.Name = n; it.FullPath = dir.EndsWith("\\") ? dir + n : dir + "\\" + n; it.Attr = a;
                    it.IsDir = (a & 0x10) != 0;
                    it.Modified = FT(d.wLow, d.wHigh); it.Created = FT(d.cLow, d.cHigh);
                    if (!it.IsDir)
                    {
                        it.Size = ((long)d.nFileSizeHigh << 32) | d.nFileSizeLow;
                        int dot = n.LastIndexOf('.');
                        if (dot > 0) it.Ext = n.Substring(dot);
                    }
                    else { long c; if (SizeCache.TryGetValue(it.FullPath, out c)) it.Size = c; }
                    res.Add(it);
                } while (Native.FindNextFile(h, out d));
            }
            finally { Native.FindClose(h); }
            return res;
        }

        public static readonly Dictionary<string, long> SizeCache = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public static long DirSize(string dir, Func<bool> cancelled)
        {
            long total = 0;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0)
            {
                if (cancelled()) return -1;
                string cur = stack.Pop();
                Native.WIN32_FIND_DATA d;
                IntPtr h = Native.FindFirstFileEx(Native.LongPath(cur + "\\*"), 1, out d, 0, IntPtr.Zero, FIND_FIRST_EX_LARGE_FETCH);
                if (h == (IntPtr)(-1)) continue;
                try
                {
                    do
                    {
                        string n = d.cFileName;
                        if (n == "." || n == "..") continue;
                        if ((d.dwFileAttributes & 0x10) != 0)
                        {
                            if ((d.dwFileAttributes & 0x400) != 0) continue; // bağlantı noktalarını izleme
                            stack.Push(cur + "\\" + n);
                        }
                        else total += ((long)d.nFileSizeHigh << 32) | d.nFileSizeLow;
                    } while (Native.FindNextFile(h, out d));
                }
                finally { Native.FindClose(h); }
            }
            lock (SizeCache) SizeCache[dir] = total;
            return total;
        }

        public static List<FileItem> Drives()
        {
            var res = new List<FileItem>();
            foreach (var d in DriveCache.Snapshot())
            {
                var it = new FileItem();
                it.Kind = 1; it.IsDir = true; it.FullPath = d.Root; it.Name = d.Root.TrimEnd('\\');
                it.DriveKind = d.Type == DriveType.Removable ? 1 : d.Type == DriveType.CDRom ? 2 : d.Type == DriveType.Network ? 3 : 0;
                try { it.IsSystemDrive = string.Equals(d.Root, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase); } catch { }
                it.Label = d.Label; it.Free = d.Free; it.Total = d.Total; it.TypeLabel = d.TypeName;
                it.Size = d.Total;
                it.Modified = DateTime.MinValue;
                res.Add(it);
            }
            return res;
        }
    }

    static class DriveCache
    {
        public class D { public string Root, Label, TypeName; public long Free = -1, Total = -1; public DriveType Type; }
        static List<D> list = new List<D>();
        public static event Action Changed;
        static int busy;

        public static List<D> Snapshot() { lock (list) return new List<D>(list); }

        public static void Quick()
        {
            var nl = new List<D>();
            foreach (var di in DriveInfo.GetDrives())
            {
                D old = null;
                lock (list) old = list.FirstOrDefault(x => x.Root == di.Name);
                var d = old ?? new D { Root = di.Name, Label = di.Name.TrimEnd('\\') };
                d.Type = di.DriveType;
                nl.Add(d);
            }
            lock (list) list = nl;
        }

        public static void RefreshAsync()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            var t = new Thread(() =>
            {
                try
                {
                    Quick();
                    foreach (var d in Snapshot())
                    {
                        try
                        {
                            var fi = new Native.SHFILEINFO();
                            Native.SHGetFileInfo(d.Root, 0, ref fi, Marshal.SizeOf(typeof(Native.SHFILEINFO)), Native.SHGFI_DISPLAYNAME | Native.SHGFI_TYPENAME);
                            if (!string.IsNullOrEmpty(fi.szDisplayName)) d.Label = fi.szDisplayName;
                            d.TypeName = fi.szTypeName;
                            if (d.Type != DriveType.CDRom || true)
                            {
                                var di = new DriveInfo(d.Root);
                                if (di.IsReady) { d.Total = di.TotalSize; d.Free = di.AvailableFreeSpace; } else { d.Total = -1; d.Free = -1; }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref busy, 0); }
                App.Post(() => { if (Changed != null) Changed(); });
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        // Yalnızca boş/toplam alanı yeniler (ucuz); değişen varsa Changed tetiklenir (kenar çubuğu, Bu bilgisayar).
        // Peş peşe istekler birleştirilir: ilk istek hemen çalışır, sıradaki istekler arka planda 0,7 sn aralıkla.
        static int spaceBusy, spaceAgain;
        public static void RefreshSpace()
        {
            if (Interlocked.Exchange(ref spaceBusy, 1) == 1) { Interlocked.Exchange(ref spaceAgain, 1); return; }
            var t = new Thread(() =>
            {
                try
                {
                    do
                    {
                        Interlocked.Exchange(ref spaceAgain, 0);
                        bool changed = false;
                        foreach (var d in Snapshot())
                        {
                            try
                            {
                                var di = new DriveInfo(d.Root);
                                long tot = -1, fr = -1;
                                if (di.IsReady) { tot = di.TotalSize; fr = di.AvailableFreeSpace; }
                                if (tot != d.Total || fr != d.Free) { d.Total = tot; d.Free = fr; changed = true; }
                            }
                            catch { }
                        }
                        if (changed) App.Post(() => { if (Changed != null) Changed(); });
                        if (Thread.VolatileRead(ref spaceAgain) == 1) Thread.Sleep(700);
                    } while (Thread.VolatileRead(ref spaceAgain) == 1);
                }
                catch { }
                finally { Interlocked.Exchange(ref spaceBusy, 0); }
                if (Thread.VolatileRead(ref spaceAgain) == 1) RefreshSpace();
            });
            t.IsBackground = true;
            t.Start();
        }

        public static string LabelFor(string root)
        {
            lock (list) { var d = list.FirstOrDefault(x => string.Equals(x.Root, root, StringComparison.OrdinalIgnoreCase)); return d != null ? DisplayLabel(d) : root.TrimEnd('\\'); }
        }

        public static string DisplayLabel(D d)
        {
            if (d == null) return "";
            if (Theme.Tr) return d.Label;
            string s = d.Label ?? "";
            // Yaygın Türkçe sürücü adlarını İngilizceye çevir.
            if (s.StartsWith("Yerel Disk", StringComparison.OrdinalIgnoreCase)) return "Local Disk" + s.Substring("Yerel Disk".Length);
            if (s.Equals("CD Sürücüsü", StringComparison.OrdinalIgnoreCase)) return "CD Drive";
            if (s.Equals("Çıkarılabilir Disk", StringComparison.OrdinalIgnoreCase)) return "Removable Disk";
            if (s.Equals("Ağ Sürücüsü", StringComparison.OrdinalIgnoreCase)) return "Network Drive";
            return s;
        }
    }

    static class ShellIcons
    {
        static IntPtr small, large, jumbo;
        public static int SmallPx = 16, LargePx = 48;
        static readonly Dictionary<string, int> extIcon = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> extType = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static int folderIcon = -1; static string folderType = "";
        static readonly HashSet<string> perFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".exe", ".lnk", ".ico", ".url", ".cur", ".ani", ".msc", ".scr", ".appref-ms" };

        static void Init()
        {
            Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
            Native.SHGetImageList(1, ref iid, out small);
            Native.SHGetImageList(2, ref iid, out large);
            try { Native.SHGetImageList(4, ref iid, out jumbo); } catch { jumbo = IntPtr.Zero; }
            int cx, cy;
            if (small != IntPtr.Zero && Native.ImageList_GetIconSize(small, out cx, out cy)) SmallPx = cx;
            if (large != IntPtr.Zero && Native.ImageList_GetIconSize(large, out cx, out cy)) LargePx = cx;
        }

        static Native.SHFILEINFO Query(string path, uint attr, uint flags)
        {
            var fi = new Native.SHFILEINFO();
            Native.SHGetFileInfo(path, attr, ref fi, Marshal.SizeOf(typeof(Native.SHFILEINFO)), flags);
            return fi;
        }

        public static int FolderIcon
        {
            get
            {
                if (folderIcon < 0)
                {
                    if (small == IntPtr.Zero) Init();
                    var fi = Query("folder", 0x10, Native.SHGFI_SYSICONINDEX | Native.SHGFI_USEFILEATTRIBUTES | Native.SHGFI_TYPENAME);
                    folderIcon = fi.iIcon; folderType = fi.szTypeName;
                }
                return folderIcon;
            }
        }

        static readonly Dictionary<string, string> dispCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Yerelleştirilmiş klasör adı (Desktop -> Masaüstü gibi)
        public static string DisplayNameOf(string path)
        {
            string v;
            lock (dispCache) if (dispCache.TryGetValue(path, out v)) return v;
            // İngilizce seçiliyse bilinen sistem klasörleri İngilizce adla gösterilir.
            if (!Theme.Tr)
            {
                string en = EnglishSpecialFolderName(path);
                if (en != null) { lock (dispCache) dispCache[path] = en; return en; }
            }
            string leaf = Path.GetFileName(path.TrimEnd('\\'));
            v = leaf;
            try
            {
                if (!path.StartsWith("\\\\") && Directory.Exists(path))
                {
                    var fi = Query(path, 0, Native.SHGFI_DISPLAYNAME);
                    if (!string.IsNullOrEmpty(fi.szDisplayName)) v = fi.szDisplayName;
                }
            }
            catch { }
            lock (dispCache) dispCache[path] = v;
            return v;
        }

        static string EnglishSpecialFolderName(string path)
        {
            try
            {
                string p = path.TrimEnd('\\');
                if (string.Equals(p, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "Desktop";
                if (string.Equals(p, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "Documents";
                if (string.Equals(p, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "Pictures";
                if (string.Equals(p, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "Music";
                if (string.Equals(p, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "Videos";
                string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (string.Equals(p, downloads.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "Downloads";
            }
            catch { }
            return null;
        }

        public static bool NeedsPerFile(string ext) { return perFile.Contains(ext ?? ""); }

        public static int ForExt(string ext)
        {
            if (small == IntPtr.Zero) Init();
            if (string.IsNullOrEmpty(ext)) ext = ".";
            int i;
            if (extIcon.TryGetValue(ext, out i)) return i;
            var fi = Query("x" + ext, 0x80, Native.SHGFI_SYSICONINDEX | Native.SHGFI_USEFILEATTRIBUTES | Native.SHGFI_TYPENAME);
            extIcon[ext] = fi.iIcon;
            extType[ext] = fi.szTypeName;
            return fi.iIcon;
        }

        public static int ForPath(string path)
        {
            var fi = Query(path, 0, Native.SHGFI_SYSICONINDEX);
            return fi.iIcon;
        }

        public static int ForDrive(string root)
        {
            if (small == IntPtr.Zero) Init();
            return Query(root, 0, Native.SHGFI_SYSICONINDEX).iIcon;
        }

        public static int IndexFor(FileItem it)
        {
            if (it.Icon >= 0) return it.Icon;
            if (it.Kind == 1) { it.Icon = ForDrive(it.FullPath); return it.Icon; }
            if (it.IsDir) { it.Icon = FolderIcon; return it.Icon; }
            it.Icon = ForExt(it.Ext);
            return it.Icon;
        }

        public static string TypeFor(FileItem it)
        {
            if (it.Kind == 1) return it.TypeLabel ?? "";
            if (it.IsDir) { int x = FolderIcon; return folderType; }
            string ext = string.IsNullOrEmpty(it.Ext) ? "." : it.Ext;
            ForExt(ext);
            string t;
            if (extType.TryGetValue(ext, out t) && !string.IsNullOrEmpty(t)) return t;
            return ext.Length > 1 ? ext.Substring(1).ToUpperInvariant() + " " + Theme.L("Dosyası", "File") : Theme.L("Dosya", "File");
        }

        static readonly Dictionary<int, Bitmap> trimCache = new Dictionary<int, Bitmap>();

        // Simgenin saydam kenar boşlukları kırpılmış büyük hali.
        public static Bitmap TrimmedFor(int index)
        {
            if (small == IntPtr.Zero) Init();
            Bitmap res;
            if (trimCache.TryGetValue(index, out res)) return res;
            IntPtr list = jumbo != IntPtr.Zero ? jumbo : large;
            IntPtr hi = list == IntPtr.Zero ? IntPtr.Zero : Native.ImageList_GetIcon(list, index, 1);
            if (hi == IntPtr.Zero) return null;
            try
            {
                using (var ic = Icon.FromHandle(hi))
                using (var b = ic.ToBitmap())
                {
                    int l = b.Width, t = b.Height, r = -1, bt = -1;
                    for (int yy = 0; yy < b.Height; yy++)
                        for (int xx = 0; xx < b.Width; xx++)
                            if (b.GetPixel(xx, yy).A > 32)
                            {
                                if (xx < l) l = xx; if (xx > r) r = xx;
                                if (yy < t) t = yy; if (yy > bt) bt = yy;
                            }
                    if (r < 0) return null;
                    res = b.Clone(Rectangle.FromLTRB(l, t, r + 1, bt + 1), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                }
            }
            finally { Native.DestroyIcon(hi); }
            trimCache[index] = res;
            return res;
        }

        static readonly Dictionary<long, Bitmap> bigCache = new Dictionary<long, Bitmap>();

        // px boyutuna gerçekten ölçekleyerek çizer (48 px: büyük liste, daha büyük: dev simge listesi)
        public static void DrawScaled(Graphics g, int index, int x, int y, int px, bool dim)
        {
            if (small == IntPtr.Zero) Init();
            bool useJumbo = px > 64 && jumbo != IntPtr.Zero;
            if (!useJumbo && px == LargePx) { Draw(g, index, x, y, true, dim); return; }
            IntPtr list = useJumbo ? jumbo : (large != IntPtr.Zero ? large : small);
            if (list == IntPtr.Zero) return;
            long key = ((long)(useJumbo ? 1 : 0) << 40) | (uint)index;
            Bitmap bmp;
            if (!bigCache.TryGetValue(key, out bmp))
            {
                IntPtr hi = Native.ImageList_GetIcon(list, index, 1);
                if (hi == IntPtr.Zero) return;
                try { using (var ic = Icon.FromHandle(hi)) bmp = ic.ToBitmap(); }
                finally { Native.DestroyIcon(hi); }
                if (bigCache.Count > 300) { foreach (var v in bigCache.Values) v.Dispose(); bigCache.Clear(); }
                bigCache[key] = bmp;
            }
            var oldI = g.InterpolationMode; var oldP = g.PixelOffsetMode;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            var dst = new Rectangle(x, y, px, px);
            if (dim)
            {
                var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.5f };
                using (var ia = new System.Drawing.Imaging.ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    g.DrawImage(bmp, dst, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                }
            }
            else g.DrawImage(bmp, dst);
            g.InterpolationMode = oldI; g.PixelOffsetMode = oldP;
        }

        public static void Draw(Graphics g, int index, int x, int y, bool big, bool dim = false)
        {
            if (small == IntPtr.Zero) Init();
            IntPtr list = big ? large : small;
            if (list == IntPtr.Zero) return;
            IntPtr hdc = g.GetHdc();
            try { Native.ImageList_Draw(list, index, hdc, x, y, dim ? 5 : 1); }
            finally { g.ReleaseHdc(hdc); }
        }
    }
}
