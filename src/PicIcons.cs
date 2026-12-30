using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace Dosya_Gezgini
{
    // Renkli Windows tarzı simgeler (düz 2B). Windows 10 (keskin köşe) ve Windows 11 (yuvarlak köşe) için ayrı atlas görselleri
    // exe içine gömülüdür (icons\win10.png, icons\win11.png); her hücre 128x128, 6 sütun.
    static class PicIcons
    {
        const int Cell = 128, Cols = 6;
        // Atlas hücre sırası
        static readonly string[] Names = { "pc", "desktop", "documents", "downloads", "recycle", "network",
            "folder", "pictures", "music", "videos", "diskC", "diskD",
            "usb", "cloud", "external", "unknown", "img", "video",
            "audio", "archive", "app", "doc", "sheet", "slides", "pdf", "code",
            "new", "cut", "copy", "paste", "rename", "trash", "extract",
            "view", "sort", "group", "refresh", "terminal", "pin", "props", "newfolder", "newtext", "open", "newtab", "newwindow",
            "shortcut", "openwith", "undo", "pane", "details", "large",
            "settings", "search", "admin", "close", "unpin", "moveup", "movedown", "star", "clock", "wifi", "bluetooth", "home", "disc", "closeothers" };

        // Programdaki simge anahtarı -> atlas adı
        static readonly Dictionary<string, string> Keys = new Dictionary<string, string>
        {
            { "qa-pc", "pc" }, { "qa-monitor", "desktop" }, { "qa-doc", "documents" }, { "qa-download", "downloads" },
            { "qa-image", "pictures" }, { "qa-music", "music" }, { "qa-video", "videos" }, { "qa-folder", "folder" },
            { "qa-trash", "recycle" }, { "qa-cloud", "cloud" }, { "qa-usb", "usb" }, { "qa-server", "network" },
            { "qa-drive", "diskD" }, { "qa-drive-sys", "diskC" }, { "qa-archive", "archive" },
            // Eylem simgeleri: Yeni, Kes, Kopyala, Yapıştır, Yeniden adlandır, Sil, Ayıkla
            { "qa-new", "new" }, { "\uE8C6", "cut" }, { "\uE8C8", "copy" }, { "@paste", "paste" }, { "\uE77F", "paste" },
            { "\uE8AC", "rename" }, { "\uE74D", "trash" }, { "qa-extract", "extract" },
            // Menü ve durum çubuğu simgeleri
            { "\uE8A9", "view" }, { "\uE8CB", "sort" }, { "\uE8FD", "group" }, { "\uE756", "terminal" },
            { "\uE718", "pin" }, { "\uE946", "props" }, { "\uE8F4", "newfolder" }, { "\uE8A5", "newtext" }, { "\uE8E5", "open" },
            { "\uE8A7", "newtab" }, { "\uE78B", "newwindow" }, { "qa-shortcut", "shortcut" }, { "qa-openwith", "openwith" },
            { "qa-undo", "undo" }, { "qa-pane", "pane" }, { "qa-details", "details" }, { "qa-large", "large" },
            // Ayarlar, arama, yönetici, sekme kapatma, sabit kaldırma, taşıma
            { "\uE713", "settings" }, { "qa-gear", "settings" }, { "\uE721", "search" }, { "\uF001", "admin" },
            { "qa-close", "close" }, { "qa-closeothers", "closeothers" }, { "\uE77A", "unpin" }, { "qa-moveup", "moveup" }, { "qa-movedown", "movedown" },
            // Kenar çubuğu ve diğer menü simgeleri
            { "qa-star", "star" }, { "qa-clock", "clock" }, { "qa-wifi", "wifi" }, { "qa-bluetooth", "bluetooth" }, { "qa-home", "home" },
            { "qa-disc", "disc" }, { "\uE958", "disc" }, { "\uE88E", "usb" }, { "\uE8CE", "network" },
            { "\uE8B7", "folder" }, { "\uEDA2", "diskD" }, { "\uF002", "diskC" }, { "\uE7F4", "pc" },
            { "\uE72C", "refresh" }, { "\uE896", "downloads" }
        };

        static Bitmap a10, a11;
        static bool tried10, tried11;

        static Bitmap Load(string res)
        {
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(res))
                {
                    if (s == null) return null;
                    using (var b = new Bitmap(s)) return new Bitmap(b);
                }
            }
            catch { return null; }
        }

        static Bitmap Atlas(bool w11)
        {
            if (w11) { if (!tried11) { tried11 = true; a11 = Load("icons.win11.png"); } return a11; }
            if (!tried10) { tried10 = true; a10 = Load("icons.win10.png"); }
            return a10;
        }

        static readonly HashSet<string> ImgExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".svg", ".heic", ".avif", ".jfif" };
        static readonly HashSet<string> VidExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v", ".mpg", ".mpeg", ".3gp", ".ts", ".m2ts", ".vob" };
        static readonly HashSet<string> AudExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".wma", ".opus", ".aiff", ".mid", ".midi" };
        static readonly HashSet<string> ArcExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".cab", ".iso", ".zst", ".lz" };
        static readonly HashSet<string> DocExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".log", ".rtf", ".doc", ".docx", ".odt", ".nfo", ".readme" };
        static readonly HashSet<string> SheetExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".xls", ".xlsx", ".xlsm", ".csv", ".ods", ".tsv" };
        static readonly HashSet<string> SlideExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".ppt", ".pptx", ".odp", ".pps", ".ppsx" };
        static readonly HashSet<string> CodeExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".js", ".ts", ".json", ".xml", ".html", ".htm", ".css", ".cs", ".py", ".java", ".c", ".cpp", ".h", ".hpp", ".php", ".sh", ".bat", ".cmd", ".ps1", ".yml", ".yaml", ".ini", ".cfg", ".conf", ".toml", ".sql", ".lua", ".rs", ".go", ".vb", ".jsx", ".tsx", ".vue", ".kt", ".swift", ".rb", ".pl", ".gradle", ".cmake", ".mk", ".vcxproj", ".csproj", ".sln", ".reg", ".inf", ".manifest", ".lock", ".gitignore" };
        // Kendi simgesi olan türler (uygulama, kısayol, simge dosyası) kabuğun gerçek simgesiyle kalır.
        static readonly HashSet<string> ShellExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".exe", ".lnk", ".ico", ".url", ".cur", ".msi", ".scr", ".appref-ms", ".msix", ".appx", ".dll" };

        // Dosya listesi öğesi için atlas adı; null ise kabuk simgesi kullanılır.
        public static string NameFor(FileItem it)
        {
            if (it == null) return null;
            if (it.Kind == 1)
            {
                if (it.IsSystemDrive) return "diskC";
                return it.DriveKind == 0 ? "diskD" : it.DriveKind == 1 ? "usb" : it.DriveKind == 3 ? "network" : null;
            }
            if (it.IsDir) return it.CustomIcon ? null : "folder";
            string e = it.Ext ?? "";
            if (ShellExt.Contains(e)) return null;
            if (e == ".pdf") return "pdf";
            if (ImgExt.Contains(e)) return "img";
            if (VidExt.Contains(e)) return "video";
            if (AudExt.Contains(e)) return "audio";
            if (ArcExt.Contains(e)) return "archive";
            if (SheetExt.Contains(e)) return "sheet";
            if (SlideExt.Contains(e)) return "slides";
            if (DocExt.Contains(e)) return "doc";
            if (e.Equals(".ps1", StringComparison.OrdinalIgnoreCase) || e.Equals(".bat", StringComparison.OrdinalIgnoreCase)) return "terminal";
            if (CodeExt.Contains(e)) return "code";
            return null; // diğer türler (.srt, .ass vb.): Windows'ta kayıtlı kendi simgesi gösterilir
        }

        static readonly Dictionary<string, string> pathCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Yol için atlas adı: Bu bilgisayar, sürücü kökü, bilinen kullanıcı klasörleri, arşiv içi ve genel klasör.
        public static string NameForPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "pc";
            string name;
            lock (pathCache) if (pathCache.TryGetValue(path, out name)) return name;
            name = "folder";
            try
            {
                string p = path.TrimEnd('\\', '/');
                if (p.Length == 2 && p[1] == ':')
                {
                    var di = new System.IO.DriveInfo(p.Substring(0, 1));
                    string win = System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
                    name = string.Equals(p, win, StringComparison.OrdinalIgnoreCase) ? "diskC"
                         : di.DriveType == System.IO.DriveType.Removable ? "usb"
                         : di.DriveType == System.IO.DriveType.Network ? "network" : "diskD";
                }
                else if (Same(p, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))) name = "desktop";
                else if (Same(p, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))) name = "documents";
                else if (Same(p, System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))) name = "downloads";
                else if (Same(p, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures))) name = "pictures";
                else if (Same(p, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic))) name = "music";
                else if (Same(p, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos))) name = "videos";
                else
                {
                    string arc, inner;
                    if (!System.IO.Directory.Exists(p) && Archives.Resolve(p, out arc, out inner)) name = "archive";
                }
            }
            catch { }
            lock (pathCache) { if (pathCache.Count > 500) pathCache.Clear(); pathCache[path] = name; }
            return name;
        }
        static bool Same(string a, string b) { return !string.IsNullOrEmpty(b) && string.Equals(a, b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        // Verilen dikdörtgenin ortasına, kısa kenarı kadar bir kareye çizer.
        public static bool DrawCentered(Graphics g, string name, Rectangle area, bool w11)
        {
            int px = Math.Min(area.Width, area.Height);
            return DrawName(g, name, area.X + (area.Width - px) / 2, area.Y + (area.Height - px) / 2, px, false, w11);
        }

        // Atlas adıyla (x, y, px px kare alana) çizer; dim: gizli/soluk öğe.
        public static bool DrawName(Graphics g, string name, int x, int y, int px, bool dim, bool w11)
        {
            var atlas = Atlas(w11);
            int idx = Array.IndexOf(Names, name);
            if (atlas == null || idx < 0 || px <= 0) return false;
            var src = new Rectangle((idx % Cols) * Cell, (idx / Cols) * Cell, Cell, Cell);
            var oldI = g.InterpolationMode; var oldP = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = dim ? 0.5f : 1f });
                g.DrawImage(atlas, new Rectangle(x, y, px, px), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            g.InterpolationMode = oldI; g.PixelOffsetMode = oldP;
            return true;
        }

        public static bool Has(string key, bool w11) { return key != null && Keys.ContainsKey(key) && Atlas(w11) != null; }

        // Renkli simge: boyanmaz; yalnızca devre dışıyken (c.A düşükken) soluklaşır.
        public static bool Draw(Graphics g, string key, float cx, float cy, float size, Color c, bool w11)
        {
            string name;
            if (key == null || !Keys.TryGetValue(key, out name)) return false;
            var atlas = Atlas(w11);
            int idx = Array.IndexOf(Names, name);
            if (atlas == null || idx < 0) return false;
            var src = new Rectangle((idx % Cols) * Cell, (idx / Cols) * Cell, Cell, Cell);
            var dst = new Rectangle((int)Math.Round(cx - size / 2f), (int)Math.Round(cy - size / 2f), (int)Math.Round(size), (int)Math.Round(size));
            var oldI = g.InterpolationMode; var oldP = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Max(0.35f, c.A / 255f) });
                g.DrawImage(atlas, dst, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            g.InterpolationMode = oldI; g.PixelOffsetMode = oldP;
            return true;
        }
    }
}
