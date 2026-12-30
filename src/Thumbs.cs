using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace Dosya_Gezgini
{
    // Windows'un küçük resim sağlayıcılarını (video karesi, albüm kapağı, resim, PDF) arka planda çağırır
    static class Thumbs
    {
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public short bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int cb, out BITMAP bm);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bmi, uint usage);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);

        class Job { public string Path, Key; public int Px, Tries; public DateTime Due; }

        static readonly Dictionary<string, Node> cache = new Dictionary<string, Node>();
        static readonly LinkedList<string> cacheOrder = new LinkedList<string>();
        class Node { public Bitmap Bmp; public LinkedListNode<string> Order; }
        static readonly HashSet<string> pending = new HashSet<string>(), failed = new HashSet<string>();
        // Windows bazen ilk denemede resim vermez (dosya meşgul, kopyalanıyor, çözücü zaman aşımı).
        // Kalıcı "yok" saymadan önce aralıklarla yeniden denenir.
        static readonly List<Job> retry = new List<Job>();
        static readonly int[] retryMs = { 1500, 5000, 15000 };
        static readonly LinkedList<Job> queue = new LinkedList<Job>();
        static readonly object lk = new object();
        static Thread worker;
        public static event Action Ready;

        public static bool Wants(FileItem it)
        {
            if (it.Kind != 0 || it.IsDir) return false;
            // Küçük resim kararı için uzantı listesi (AppIcons.KindOf yerine; kabuk simgeleri her zaman)
            switch ((it.Ext ?? "").ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": case ".png": case ".gif": case ".bmp":
                case ".webp": case ".tif": case ".tiff": case ".heic": case ".avif":
                case ".mp4": case ".mkv": case ".avi": case ".mov": case ".wmv":
                case ".webm": case ".flv": case ".m4v": case ".mpg": case ".mpeg":
                case ".mp3": case ".wav": case ".flac": case ".m4a": case ".ogg":
                case ".pdf":
                    return true;
                default:
                    return false;
            }
        }

        // Hareketli içerik (video ve animasyon): küçük resimde oynat işareti gösterilir.
        public static bool IsVideo(FileItem it)
        {
            if (it == null) return false;
            switch ((it.Ext ?? "").ToLowerInvariant())
            {
                case ".mp4": case ".mkv": case ".avi": case ".mov": case ".wmv":
                case ".webm": case ".flv": case ".m4v": case ".mpg": case ".mpeg": case ".gif":
                    return true;
                default:
                    return false;
            }
        }

        // Önbellekte varsa döner; yoksa sıraya alır ve null döner (hazır olunca Ready olayı gelir)
        public static Bitmap Get(FileItem it, int px)
        {
            int bucket = Bucket(px);
            string key = Key(it, bucket);
            lock (lk)
            {
                Node n;
                if (cache.TryGetValue(key, out n)) return n.Bmp; // onbellekte hazir: bir kez uretilmis resmi oldugu gibi dondur
                if (failed.Contains(key)) return null;
                if (pending.Add(key))
                {
                    queue.AddLast(new Job { Path = it.FullPath, Key = key, Px = bucket });   // çizim sırası (üstten alta) korunur; görünen öğeler önce yüklenir
                    if (worker == null)
                    {
                        worker = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                        worker.SetApartmentState(ApartmentState.STA);
                        worker.Start();
                    }
                    Monitor.Pulse(lk);
                }
            }
            return null;
        }

        static int Bucket(int px) { return px <= 48 ? 48 : px <= 96 ? 96 : 176; }
        static string Key(FileItem it, int bucket) { return it.FullPath + "|" + bucket + "|" + it.Modified.Ticks; }

        // En az bir deneme başarısız olduysa true: çağıran boş çerçeve yerine dosya simgesini çizer.
        public static bool Failed(FileItem it, int px)
        {
            lock (lk) return failed.Contains(Key(it, Bucket(px)));
        }

        static void Work()
        {
            while (true)
            {
                Job j;
                lock (lk)
                {
                    while (true)
                    {
                        int wait = Timeout.Infinite;
                        for (int i = retry.Count - 1; i >= 0; i--)
                        {
                            double ms = (retry[i].Due - DateTime.UtcNow).TotalMilliseconds;
                            if (ms <= 0) { queue.AddLast(retry[i]); retry.RemoveAt(i); }
                            else if (wait == Timeout.Infinite || ms < wait) wait = (int)ms + 1;
                        }
                        if (queue.Count > 0) break;
                        Monitor.Wait(lk, wait);
                    }
                    j = queue.First.Value; queue.RemoveFirst();
                }
                Bitmap bmp = null;
                string why = "";
                // 1) gömülü kapak  2) Windows küçük resim servisi  3) küçük resim sağlayıcısı doğrudan bu süreçte
                try { bmp = FromCover(j.Path); } catch (Exception ex) { why += " kapak=" + ex.Message; }
                if (bmp == null) try { bmp = Load(j.Path, j.Px, ref why); } catch (Exception ex) { why += " servis=" + ex.Message; }
                if (bmp == null) try { bmp = LoadDirect(j.Path, j.Px, ref why); } catch (Exception ex) { why += " saglayici=" + ex.Message; }
                if (bmp == null && j.Tries >= retryMs.Length) Log(j.Path + " |" + why);
                if (bmp != null) bmp = FitOnce(bmp, j.Px); // kabuk buyuk dondurebilir; bir kez kucult, hep onu kullan
                lock (lk)
                {
                    if (bmp != null)
                    {
                        pending.Remove(j.Key);
                        failed.Remove(j.Key);
                        Node old;
                        if (cache.TryGetValue(j.Key, out old)) { try { old.Bmp.Dispose(); } catch { } cache.Remove(j.Key); if (old.Order != null) cacheOrder.Remove(old.Order); }
                        while (cache.Count > 600 && cacheOrder.Count > 0)
                        {
                            string k0 = cacheOrder.First.Value; cacheOrder.RemoveFirst();
                            Node o; if (cache.TryGetValue(k0, out o)) { cache.Remove(k0); try { o.Bmp.Dispose(); } catch { } }
                        }
                        var nd = new Node { Bmp = bmp };
                        nd.Order = cacheOrder.AddLast(j.Key);
                        cache[j.Key] = nd;
                    }
                    else
                    {
                        failed.Add(j.Key);
                        if (j.Tries < retryMs.Length)
                        {
                            j.Due = DateTime.UtcNow.AddMilliseconds(retryMs[j.Tries++]);
                            retry.Add(j);   // pending'de kalır: çizim aynı işi ikinci kez sıraya almasın
                        }
                        else pending.Remove(j.Key);
                    }
                }
                App.Post(() => { if (Ready != null) Ready(); });
            }
        }

        // Resmi bir kez hedef boyuta kucultur. Sonraki cizimlerde olcekleme yapilmaz.
        static Bitmap FitOnce(Bitmap src, int px)
        {
            if (src.Width <= px && src.Height <= px) return src;
            float sc = Math.Min((float)px / src.Width, (float)px / src.Height);
            int w = Math.Max(1, (int)(src.Width * sc)), h = Math.Max(1, (int)(src.Height * sc));
            var dst = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            src.Dispose();
            return dst;
        }

        static Bitmap FromCover(string path)
        {
            // Videoda önce kare istenir; gömülü kapak yalnızca ses dosyaları için kullanılır.
            string e = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (e != ".mp3" && e != ".flac" && e != ".m4a") return null;
            var data = CoverArt.Read(path);
            if (data == null) return null;
            using (var ms = new System.IO.MemoryStream(data))
            using (var img = Image.FromStream(ms))
            {
                var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp)) g.DrawImage(img, new Rectangle(0, 0, bmp.Width, bmp.Height));
                return bmp;
            }
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem { [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv); }

        [ComImport, Guid("e357fccd-a995-4576-b01f-234630154e96"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IThumbnailProvider { [PreserveSig] int GetThumbnail(int cx, out IntPtr phbm, out int alpha); }

        // Önbellek servisini atlar: dosya türünün küçük resim sağlayıcısını doğrudan çağırır.
        static Bitmap LoadDirect(string path, int px, ref string why)
        {
            Guid iid = typeof(IShellItem).GUID;
            IntPtr pv;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out pv) != 0 || pv == IntPtr.Zero) return null;
            object o = Marshal.GetObjectForIUnknown(pv);
            Marshal.Release(pv);
            object provider = null;
            try
            {
                Guid bhid = new Guid("7b2e650a-8e20-4f4a-b09e-6597afc72fb0");   // BHID_ThumbnailHandler
                Guid pid = typeof(IThumbnailProvider).GUID;
                IntPtr pp;
                int hr = ((IShellItem)o).BindToHandler(IntPtr.Zero, ref bhid, ref pid, out pp);
                if (hr != 0 || pp == IntPtr.Zero) { why += " baglanma=0x" + hr.ToString("X8"); return null; }
                provider = Marshal.GetObjectForIUnknown(pp);
                Marshal.Release(pp);
                IntPtr hbm; int alpha;
                hr = ((IThumbnailProvider)provider).GetThumbnail(px, out hbm, out alpha);
                if (hr != 0 || hbm == IntPtr.Zero) { why += " saglayici=0x" + hr.ToString("X8"); return null; }
                try { return FromHBitmap(hbm); }
                finally { DeleteObject(hbm); }
            }
            finally
            {
                if (provider != null) Marshal.ReleaseComObject(provider);
                Marshal.ReleaseComObject(o);
            }
        }

        // Küçük resim alınamayan dosyalar ve Windows'un döndürdüğü hata kodu
        static void Log(string line)
        {
            try
            {
                string f = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DosyaGezgini_kucukresim.log");
                var fi = new System.IO.FileInfo(f);
                if (fi.Exists && fi.Length > 200000) fi.Delete();
                System.IO.File.AppendAllText(f, line + Environment.NewLine);
            }
            catch { }
        }

        static Bitmap Load(string path, int px, ref string why)
        {
            Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
            IntPtr pv;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out pv) != 0 || pv == IntPtr.Zero) return null;
            object o = Marshal.GetObjectForIUnknown(pv);
            Marshal.Release(pv);
            try
            {
                var fac = (IShellItemImageFactory)o;
                IntPtr hbm;
                // 8 = yalnızca küçük resim (simge değil), 1 = daha büyük boyut olabilir
                int hr = fac.GetImage(new SIZE { cx = px, cy = px }, 8 | 1, out hbm);
                if (hr != 0 || hbm == IntPtr.Zero) { why += " servis=0x" + hr.ToString("X8"); return null; }
                try { return FromHBitmap(hbm); }
                finally { DeleteObject(hbm); }
            }
            finally { Marshal.ReleaseComObject(o); }
        }

        static Bitmap FromHBitmap(IntPtr hbm)
        {
            BITMAP bm;
            if (GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), out bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight == 0) return null;
            int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER)), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            var buf = new byte[w * h * 4];
            IntPtr dc = GetDC(IntPtr.Zero);
            int lines;
            try { lines = GetDIBits(dc, hbm, 0, (uint)h, buf, ref bi, 0); }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            if (lines == 0) return null;
            // alfa kanalı hiç yoksa (hepsi 0) opak kabul et
            bool anyAlpha = false;
            for (int i = 3; i < buf.Length; i += 4) if (buf[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < buf.Length; i += 4) buf[i] = 255;
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < h; y++) Marshal.Copy(buf, y * w * 4, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), w * 4);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        // Video küçük resminin (film şeridi dahil) px karesi içinde kapladığı alan.
        public static Rectangle FrameRect(Size bmp, int x, int y, int px)
        {
            int padX = px >= Theme.S(72) ? Math.Max(Theme.S(5), Math.Min(Theme.S(9), px / 20)) : 0;
            int padY = px >= Theme.S(72) ? Math.Max(Theme.S(9), Math.Min(Theme.S(20), px / 9)) : 0;
            float sc = Math.Min((float)Math.Max(1, px - padX * 2) / bmp.Width, (float)Math.Max(1, px - padY * 2) / bmp.Height);
            int w = Math.Max(1, (int)(bmp.Width * sc)), h = Math.Max(1, (int)(bmp.Height * sc));
            return new Rectangle(x + (px - w) / 2 - padX, y + (px - h) / 2 - padY, w + padX * 2, h + padY * 2);
        }

        public static void Draw(Graphics g, Bitmap bmp, int x, int y, int px, bool dim, bool w11)
        {
            Draw(g, bmp, x, y, px, dim, w11, false);
        }

        public static void Draw(Graphics g, Bitmap bmp, int x, int y, int px, bool dim, bool w11, bool video)
        {
            // Oynatilabilirlerde film seridi (buyuk boyda): goruntu pay kadar kuculur, koyu serit disa cizilir.
            // Referans (Gemini): ust/alt bant genis, yan bant dar.
            int padX = (video && px >= Theme.S(72)) ? Math.Max(Theme.S(5), Math.Min(Theme.S(9), px / 20)) : 0;
            int padY = (video && px >= Theme.S(72)) ? Math.Max(Theme.S(9), Math.Min(Theme.S(20), px / 9)) : 0;
            int pad = Math.Max(padX, padY);
            int iw = Math.Max(1, px - padX * 2), ih = Math.Max(1, px - padY * 2);
            float sc = Math.Min((float)iw / bmp.Width, (float)ih / bmp.Height);
            int w = Math.Max(1, (int)(bmp.Width * sc)), h = Math.Max(1, (int)(bmp.Height * sc));
            var dst = new Rectangle(x + (px - w) / 2, y + (px - h) / 2, w, h);
            var frameRect = new Rectangle(dst.Left - padX, dst.Top - padY, w + padX * 2, h + padY * 2);
            var oldI = g.InterpolationMode; var oldS = g.SmoothingMode; var oldP = g.PixelOffsetMode;
            bool sameSize = w == bmp.Width && h == bmp.Height;
            if (!sameSize) { g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality; }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int rad = w11 ? Math.Max(2, px / 16) : 0;
            if (pad > 0)
            {
                using (var sb = new SolidBrush(Color.FromArgb(255, 48, 49, 56)))
                using (var fp0 = Theme.Round(frameRect, 0))
                {
                    g.FillPath(sb, fp0);
                }
            }
            var state = g.Save();
            using (var gp = Theme.Round(dst, rad))
            {
                g.SetClip(gp, CombineMode.Intersect);
                if (dim)
                {
                    var cm = new ColorMatrix { Matrix33 = 0.5f };
                    using (var ia = new ImageAttributes()) { ia.SetColorMatrix(cm); g.DrawImage(bmp, dst, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia); }
                }
                else g.DrawImage(bmp, dst);
                g.Restore(state);
                using (var pen = new Pen(Color.FromArgb(70, Theme.Border))) g.DrawPath(pen, gp);
            }
            if (pad > 0)
            {
                // Ic kenarlik + dort kenarda duzgun aralıklı serit delikleri (referans: ust/alt 10, yan 5).
                using (var ip = new Pen(Color.FromArgb(140, 0, 0, 0), Math.Max(0.75f, Theme.Scale * 0.75f)))
                using (var gp2 = Theme.Round(dst, 0))
                    g.DrawPath(ip, gp2);
                DrawSprockets(g, frameRect, dst, pad);
            }
            else if (video && px >= Theme.S(40))
            {
                // Kucuk boyda sade kalin koyu cerceve.
                float bw = Math.Max(2.5f * Theme.Scale, px / 28f);
                Color fc = Theme.Dark ? Color.FromArgb(220, 20, 20, 24) : Color.FromArgb(220, 40, 40, 48);
                using (var gp2 = Theme.Round(dst, rad))
                using (var fp = new Pen(fc, bw))
                {
                    g.DrawPath(fp, gp2);
                }
            }
            if (video && px >= Theme.S(40))
            {
                // Oynat işareti: kutu yok, yarı saydam mavi üçgen. Tam sağ alt köşede.
                int th = Math.Max(Theme.S(7), Math.Min(Theme.S(13), px / 8));
                int tw = th * 82 / 100;
                int mg = Math.Max(1, Theme.S(2));
                int ox = dst.Right - tw - mg, oy = dst.Bottom - th - mg;
                Color blue = Theme.UsageColor(0);
                using (var tri = new GraphicsPath())
                using (var wb = new SolidBrush(Color.FromArgb(215, blue.R, blue.G, blue.B)))
                using (var wp = new Pen(Color.FromArgb(235, 0, 0, 0), Math.Max(1f, Theme.Scale * 1.2f)))
                {
                    tri.AddLine(ox, oy, ox, oy + th);
                    tri.AddLine(ox, oy + th, ox + tw, oy + th / 2);
                    tri.CloseFigure();
                    g.FillPath(wb, tri);
                    g.DrawPath(wp, tri);
                }
            }
            g.InterpolationMode = oldI; g.SmoothingMode = oldS; g.PixelOffsetMode = oldP;
        }
        // Film seridi delikleri (referans gemini-film-seridi.png, 1344x756):
        // Yalniz ust ve alt bantta delik var. Sol/sag bantta delik yok.
        // Delikler bant icinde ortali ve esit aralıklı. Koselere delik konmaz.
        static void DrawSprockets(Graphics g, Rectangle frame, Rectangle inner, int pad)
        {
            int padY = inner.Top - frame.Top;
            if (frame.Width < 16 || frame.Height < 16 || padY < 5) return;
            int thH = Math.Max(2, (int)(padY * 0.45f));
            int thW = Math.Max(3, (int)(thH * 1.4f));
            int gapT = Math.Max(2, thH / 2);
            int tn = Math.Max(1, (inner.Width + gapT) / Math.Max(1, thW + gapT));
            if (tn > 0 && thW * tn + gapT * (tn - 1) > inner.Width) thW = Math.Max(2, (inner.Width - gapT * (tn - 1)) / Math.Max(1, tn));
            int tstep = tn > 1 ? (inner.Width - thW) / (tn - 1) : 0;
            int tcyTop = frame.Top + padY / 2;
            int tcyBot = frame.Bottom - padY / 2 - 1;
            using (var hb = new SolidBrush(Color.FromArgb(255, Theme.Bg)))
            {
                for (int i = 0; i < tn; i++)
                {
                    int tx = tn == 1 ? inner.Left + (inner.Width - thW) / 2 : inner.Left + i * tstep;
                    using (var tp = Theme.Round(new Rectangle(tx, tcyTop - thH / 2, thW, thH), Math.Max(1, thH / 3)))
                    using (var bp = Theme.Round(new Rectangle(tx, tcyBot - thH / 2, thW, thH), Math.Max(1, thH / 3)))
                    {
                        g.FillPath(hb, tp); g.FillPath(hb, bp);
                    }
                }
            }
        }

    }
}
