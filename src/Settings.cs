using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace Dosya_Gezgini
{
    class ColState { public int Id; public int Width; public bool Visible; }

    static class Settings
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dosya Gezgini");
        static readonly string FilePath = Path.Combine(Dir, "ayarlar.ini");

        public static int Style;   // 0 otomatik, 1 Win10, 2 Win11
        public static int Language; // 0 otomatik (Windows), 1 Türkçe, 2 English
        public static bool ShowHidden, ShowExt = true, ShowSystem, FolderSizes = true, RestoreTabs = true,
            OpenInNewTab = true, Resident = true, DefaultExplorer = true, FirstRunDone, Maximized, CleanShellMenu = true, AppIcons = false, Thumbnails = true;
        public static int ViewMode;  // varsayılan görünüm (0 ayrıntılar, 1 liste, 2 büyük simgeler); klasöre özel görünüm FolderViews içinde tutulur

        // Klasöre özel görünüm: yol -> görünüm kodu. Bir klasörde yapılan görünüm değişikliği yalnızca o klasörü etkiler.
        public static readonly Dictionary<string, int> FolderViews = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        static string FolderKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string p = path.Trim();
            if (p.Length > 3) p = p.TrimEnd('\\');
            return p;
        }

        // Klasöre özel simge boyutu (Ctrl+tekerlek). Değer: 96 DPI'da simge boyutu (px).
        public static readonly Dictionary<string, int> FolderZooms = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public static int GetFolderZoom(string path)
        {
            int z;
            if (FolderZooms.TryGetValue(FolderKey(path), out z) && z >= 16 && z <= 256) return z;
            return 0;
        }

        public static void SetFolderZoom(string path, int zoom)
        {
            FolderZooms[FolderKey(path)] = zoom;
        }

        public static int GetFolderView(string path, int fallback)
        {
            int m;
            if (FolderViews.TryGetValue(FolderKey(path), out m) && m >= 0 && m <= 7) return m;
            // "Bu bilgisayar" (boş yol) varsayılan olarak kutucuk görünümünde açılsın.
            if (string.IsNullOrEmpty(FolderKey(path))) return 6;
            return fallback;
        }

        public static void SetFolderView(string path, int mode)
        {
            if (mode < 0 || mode > 7) return;
            FolderViews[FolderKey(path)] = mode;
        }
        public static int SortCol; public static bool SortDesc;
        public static int GroupBy; public static bool GroupDesc;
        public static int SidebarWidth = 220;
        public static bool ShowPreview;
        public static int PreviewWidth = 320;
        public static bool ScAuto = true;          // SharpCompress icin otomatik guncelleme denetimi
        public static string ScVer = "";           // son bilinen SharpCompress surumu
        public static long ScNextTicks;            // sonraki otomatik denetim (UTC tick)
        public static Rectangle Bounds = Rectangle.Empty;
        public static List<string> Pinned = new List<string>();
        public static List<string> Session = new List<string>();
        public static int SessionActive;
        public static List<ColState> Columns = DefaultColumns();

        static List<ColState> DefaultColumns()
        {
            return new List<ColState> {
                new ColState { Id = 0, Width = 320, Visible = true },
                new ColState { Id = 1, Width = 150, Visible = true },
                new ColState { Id = 2, Width = 140, Visible = true },
                new ColState { Id = 3, Width = 100, Visible = true },
                new ColState { Id = 4, Width = 150, Visible = false } };
        }

        public static void Load()
        {
            if (File.Exists(FilePath))
            {
                try
                {
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i <= 0) continue;
                        try { Apply(line.Substring(0, i).Trim(), line.Substring(i + 1)); } catch { }
                    }
                }
                catch { }
            }
            else Defaults();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                    if (k != null) ShowSystem = Convert.ToInt32(k.GetValue("ShowSuperHidden", 0)) == 1;
            }
            catch { }
            NormalizeColumns();
        }

        static void NormalizeColumns()
        {
            var seen = new HashSet<int>();
            var l = new List<ColState>();
            foreach (var c in Columns) if (c.Id >= 0 && c.Id <= 4 && seen.Add(c.Id)) l.Add(c);
            foreach (var d in DefaultColumns()) if (seen.Add(d.Id)) l.Add(d);
            foreach (var c in l) { if (c.Id == 0) c.Visible = true; if (c.Width < 40) c.Width = 40; }
            var first = l.First(c => c.Id == 0); l.Remove(first); l.Insert(0, first);
            Columns = l;
        }

        static void Defaults()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                {
                    if (k != null)
                    {
                        ShowHidden = Convert.ToInt32(k.GetValue("Hidden", 2)) == 1;
                        ShowExt = Convert.ToInt32(k.GetValue("HideFileExt", 1)) == 0;
                    }
                }
            }
            catch { }
            string dl = null;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                    if (k != null) { var v = k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; if (v != null) dl = Environment.ExpandEnvironmentVariables(v); }
            }
            catch { }
            if (string.IsNullOrEmpty(dl)) dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            string[] cand = {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), dl,
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) };
            foreach (var c in cand) if (!string.IsNullOrEmpty(c) && Directory.Exists(c)) Pinned.Add(c);
        }

        static void Apply(string k, string v)
        {
            switch (k)
            {
                case "style": Style = int.Parse(v); break;
                case "lang": Language = int.Parse(v); break;
                case "hidden": ShowHidden = v == "1"; break;
                case "ext": ShowExt = v == "1"; break;
                case "foldersizes": FolderSizes = v == "1"; break;
                case "restore": RestoreTabs = v == "1"; break;
                case "newtab": OpenInNewTab = v == "1"; break;
                case "resident": Resident = v == "1"; break;
                case "default": DefaultExplorer = v == "1"; break;
                case "firstrun": FirstRunDone = v == "1"; break;
                case "cleanmenu": CleanShellMenu = v == "1"; break;
                case "appicons": AppIcons = false; break; // kabuk simgeleri (rustyfiles varsayilani)
                case "thumbs": Thumbnails = v == "1"; break;
                case "view": ViewMode = int.Parse(v); break;
                case "folderview":
                    {
                        int sep = v.IndexOf('|');
                        if (sep > 0) { int m = int.Parse(v.Substring(0, sep)); if (m >= 0 && m <= 7) FolderViews[FolderKey(v.Substring(sep + 1))] = m; }
                    }
                    break;
                case "folderzoom":
                    {
                        int sep = v.IndexOf('|');
                        if (sep > 0) { int z = int.Parse(v.Substring(0, sep)); if (z >= 16 && z <= 256) FolderZooms[FolderKey(v.Substring(sep + 1))] = z; }
                    }
                    break;
                case "sortcol": SortCol = int.Parse(v); break;
                case "sortdesc": SortDesc = v == "1"; break;
                case "groupby": GroupBy = int.Parse(v); break;
                case "groupdesc": GroupDesc = v == "1"; break;
                case "sidebar": SidebarWidth = int.Parse(v); break;
                case "preview": ShowPreview = v == "1"; break;
                case "scauto": ScAuto = v == "1"; break;
                case "scver": ScVer = v; break;
                case "scnext": long.TryParse(v, out ScNextTicks); break;
                case "previeww": PreviewWidth = int.Parse(v); break;
                case "maximized": Maximized = v == "1"; break;
                case "bounds":
                    var p = v.Split(',');
                    Bounds = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3])); break;
                case "pin": Pinned.Add(v); break;
                case "tab": Session.Add(v); break;
                case "activetab": SessionActive = int.Parse(v); break;
                case "cols":
                    Columns = new List<ColState>();
                    foreach (var s in v.Split(';'))
                    {
                        var q = s.Split(':');
                        if (q.Length == 3) Columns.Add(new ColState { Id = int.Parse(q[0]), Width = int.Parse(q[1]), Visible = q[2] == "1" });
                    }
                    break;
            }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                Action<string, string> w = (k, v) => sb.Append(k).Append('=').Append(v).Append("\r\n");
                Func<bool, string> b = x => x ? "1" : "0";
                w("style", Style.ToString()); w("lang", Language.ToString()); w("hidden", b(ShowHidden)); w("ext", b(ShowExt)); w("foldersizes", b(FolderSizes));
                w("restore", b(RestoreTabs)); w("newtab", b(OpenInNewTab)); w("resident", b(Resident)); w("default", b(DefaultExplorer));
                w("firstrun", b(FirstRunDone)); w("cleanmenu", b(CleanShellMenu)); w("appicons", b(false)); w("thumbs", b(Thumbnails)); w("view", ViewMode.ToString());
                foreach (var kv in FolderViews) w("folderview", kv.Value + "|" + kv.Key); foreach (var kv in FolderZooms) w("folderzoom", kv.Value + "|" + kv.Key); w("sortcol", SortCol.ToString()); w("sortdesc", b(SortDesc)); w("groupby", GroupBy.ToString()); w("groupdesc", b(GroupDesc));
                w("sidebar", SidebarWidth.ToString()); w("preview", b(ShowPreview)); w("previeww", PreviewWidth.ToString()); w("maximized", b(Maximized)); w("scauto", b(ScAuto)); w("scver", ScVer); w("scnext", ScNextTicks.ToString());
                if (Bounds != Rectangle.Empty) w("bounds", Bounds.X + "," + Bounds.Y + "," + Bounds.Width + "," + Bounds.Height);
                foreach (var p in Pinned) w("pin", p);
                foreach (var t in Session) w("tab", t);
                w("activetab", SessionActive.ToString());
                var cs = new List<string>();
                foreach (var c in Columns) cs.Add(c.Id + ":" + c.Width + ":" + b(c.Visible));
                w("cols", string.Join(";", cs.ToArray()));
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak", true);
                else File.Move(tmp, FilePath);
            }
            catch { try { File.Delete(FilePath + ".tmp"); } catch { } }
        }
    }
}
