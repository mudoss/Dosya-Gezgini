using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace Dosya_Gezgini
{
    // SharpCompress türleri bu sınıfın dışına sızmaz (gecikmeli yükleme için).
    class ArchiveHandle : IDisposable
    {
        public string FilePath;
        public string Password;
        public bool Solid;
        object arc;
        Stream sfxStream;
        Dictionary<string, List<FileItem>> dirs;

        // ---- Kendiliğinden açılan (SFX) .exe arşivleri: AMD sürücüsü gibi 7z/RAR gömülü kurulum dosyaları ----
        static readonly Dictionary<string, long> sfxCache = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        static uint[] crcTable;

        static uint Crc32(byte[] b, int off, int len)
        {
            if (crcTable == null)
            {
                var t = new uint[256];
                for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[i] = c; }
                crcTable = t;
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < len; i++) crc = crcTable[(crc ^ b[off + i]) & 0xFF] ^ (crc >> 8);
            return ~crc;
        }

        // .exe içinde gömülü 7z/RAR arşivinin başlangıç konumunu döndürür; yoksa -1. Yalnızca ilk 8 MB (SFX gövdesi) taranır.
        public static long FindEmbedded(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                string key = path + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                long cached;
                lock (sfxCache) if (sfxCache.TryGetValue(key, out cached)) return cached;
                long found = -1;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int limit = (int)Math.Min(fs.Length, 8L * 1024 * 1024);
                    var buf = new byte[limit];
                    int got = 0;
                    while (got < limit) { int n = fs.Read(buf, got, limit - got); if (n <= 0) break; got += n; }
                    for (int i = 1; i + 8 < got && found < 0; i++)
                    {
                        if (buf[i] == 0x37 && buf[i + 1] == 0x7A && buf[i + 2] == 0xBC && buf[i + 3] == 0xAF && buf[i + 4] == 0x27 && buf[i + 5] == 0x1C && i + 32 <= got)
                        {
                            // 7z başlığı: byte 8..11 = sonraki 20 baytın CRC32'si; sahte eşleşmeleri eler
                            uint want = BitConverter.ToUInt32(buf, i + 8);
                            if (Crc32(buf, i + 12, 20) == want)
                            {
                                long nextOff = BitConverter.ToInt64(buf, i + 12), nextSize = BitConverter.ToInt64(buf, i + 20);
                                if (nextOff >= 0 && nextSize >= 0 && i + 32 + nextOff + nextSize <= fs.Length) found = i;
                            }
                        }
                        else if (buf[i] == 0x52 && buf[i + 1] == 0x61 && buf[i + 2] == 0x72 && buf[i + 3] == 0x21 && buf[i + 4] == 0x1A && buf[i + 5] == 0x07 && (buf[i + 6] == 0x00 || buf[i + 6] == 0x01))
                            found = i;
                    }
                }
                lock (sfxCache) sfxCache[key] = found;
                return found;
            }
            catch { return -1; }
        }

        // Dosyanın belirli bir konumdan sonrasını, o konum 0 gibi görünecek şekilde sunar.
        class OffsetStream : Stream
        {
            readonly Stream b; readonly long off;
            public OffsetStream(Stream s, long o) { b = s; off = o; b.Position = o; }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return true; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { return b.Length - off; } }
            public override long Position { get { return b.Position - off; } set { b.Position = value + off; } }
            public override int Read(byte[] buf, int o, int c) { return b.Read(buf, o, c); }
            public override long Seek(long o, SeekOrigin origin) { return b.Seek(origin == SeekOrigin.Begin ? o + off : o, origin) - off; }
            public override void Flush() { }
            public override void SetLength(long v) { throw new NotSupportedException(); }
            public override void Write(byte[] buf, int o, int c) { throw new NotSupportedException(); }
            protected override void Dispose(bool d) { if (d) b.Dispose(); base.Dispose(d); }
        }

        public static ArchiveHandle Open(string path, string password)
        {
            var h = new ArchiveHandle();
            h.FilePath = path; h.Password = password;
            h.Load();
            return h;
        }

        public static bool IsPasswordError(Exception ex)
        {
            string s = ex.GetType().Name + " " + ex.Message;
            return s.IndexOf("assword", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("ncrypt", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Crypt", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string ParentOf(string key) { int i = key.LastIndexOf('/'); return i < 0 ? "" : key.Substring(0, i); }
        static string NameOf(string key) { int i = key.LastIndexOf('/'); return i < 0 ? key : key.Substring(i + 1); }

        ReaderOptions Opts()
        {
            var o = new ReaderOptions();
            o.Password = Password;
            try { o.ArchiveEncoding = new ArchiveEncoding { Default = Encoding.GetEncoding(Theme.Tr ? 857 : 437) }; } catch { }
            return o;
        }

        void Load()
        {
            IArchive a;
            if (string.Equals(Path.GetExtension(FilePath), ".exe", StringComparison.OrdinalIgnoreCase))
            {
                long off = FindEmbedded(FilePath);
                if (off < 0) throw new InvalidDataException(Theme.L("Bu .exe içinde gömülü arşiv bulunamadı.","No embedded archive found in this .exe."));
                var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                try { sfxStream = new OffsetStream(fs, off); a = ArchiveFactory.OpenArchive(sfxStream, Opts()); }
                catch { fs.Dispose(); sfxStream = null; throw; }
            }
            else a = ArchiveFactory.OpenArchive(FilePath, Opts()); // 0.50.x API'si (0.23'teki Open kaldirildi)
            arc = a;
            Solid = a.IsSolid;
            dirs = new Dictionary<string, List<FileItem>>(StringComparer.OrdinalIgnoreCase);
            var dirItems = new Dictionary<string, FileItem>(StringComparer.OrdinalIgnoreCase);
            dirs[""] = new List<FileItem>();
            Action<string, DateTime?> ensure = null;
            ensure = (key, when) =>
            {
                if (key.Length == 0 || dirItems.ContainsKey(key)) return;
                var d = new FileItem { Name = NameOf(key), ArcKey = key, IsDir = true, Kind = 2, Size = 0, Modified = when ?? DateTime.MinValue };
                dirItems[key] = d; dirs[key] = new List<FileItem>();
                string p = ParentOf(key);
                ensure(p, null);
                dirs[p].Add(d);
            };
            string fallbackName = Path.GetFileNameWithoutExtension(FilePath);
            foreach (var e in a.Entries)
            {
                string key = (e.Key ?? "").Replace('\\', '/').Trim('/');
                if (key.Length == 0) key = fallbackName;
                if (e.IsDirectory) { ensure(key, e.LastModifiedTime); continue; }
                string parent = ParentOf(key);
                ensure(parent, null);
                var it = new FileItem { Name = NameOf(key), ArcKey = key, IsDir = false, Kind = 2, Size = e.Size, Modified = e.LastModifiedTime ?? DateTime.MinValue };
                int dot = it.Name.LastIndexOf('.');
                if (dot > 0) it.Ext = it.Name.Substring(dot);
                dirs[parent].Add(it);
                string pp = parent;
                while (pp.Length > 0) { dirItems[pp].Size += e.Size; pp = ParentOf(pp); }
            }
        }

        public List<FileItem> Children(string inner)
        {
            List<FileItem> l;
            if (dirs.TryGetValue(inner, out l)) return new List<FileItem>(l);
            return null;
        }

        public void Reopen(string password) { Dispose(); Password = password; Load(); }

        // keys: seçilen girdilerin arşiv içi yolları; baseDir: göreli yolun kesileceği ön ek
        public void Extract(List<string> keys, string baseDir, string destDir, JobCtx ctx)
        {
            var a = (IArchive)arc;
            string bd = baseDir.Length > 0 ? baseDir + "/" : "";
            Func<string, bool> wanted = k =>
            {
                if (keys == null) return true;
                foreach (var w in keys) if (k.Equals(w, StringComparison.OrdinalIgnoreCase) || k.StartsWith(w + "/", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            };
            long total = 0; int count = 0; bool enc = false;
            foreach (var e in a.Entries)
            {
                string k = (e.Key ?? "").Replace('\\', '/').Trim('/');
                if (!wanted(k)) continue;
                if (!e.IsDirectory) { total += e.Size; count++; if (e.IsEncrypted) enc = true; }
            }
            ctx.Scanning = false; ctx.SetTotals(total, count);
            if (enc && string.IsNullOrEmpty(Password))
            {
                string pw = ctx.AskPassword(Path.GetFileName(FilePath));
                if (pw == null) throw new OperationCanceledException();
                Reopen(pw); a = (IArchive)arc;
            }
            string destFull = Path.GetFullPath(destDir).TrimEnd('\\') + "\\";
            Action<string, Stream, DateTime?> write = (key, src, when) =>
            {
                string rel = key.StartsWith(bd, StringComparison.OrdinalIgnoreCase) ? key.Substring(bd.Length) : key;
                string full = Path.GetFullPath(Path.Combine(destDir, rel.Replace('/', '\\')));
                if (!full.StartsWith(destFull, StringComparison.OrdinalIgnoreCase)) return; // güvenlik: yol dışına çıkma
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                ctx.Current = Path.GetFileName(full);
                if (File.Exists(full))
                {
                    var r = ctx.AskConflict(key, full);
                    if (r == Conflict.Skip) { return; }
                    if (r == Conflict.KeepBoth) full = FileOps.UniqueName(full);
                    else { try { File.SetAttributes(full, FileAttributes.Normal); } catch { } }
                }
                // Önce geçici dosyaya yaz: yanlış parola, bozuk arşiv ya da iptal eski dosyayı yok etmesin.
                string tmp = full + ".dg" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp";
                try
                {
                    using (var o = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 20))
                    {
                        var buf = new byte[1 << 20]; int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0) { ctx.Wait(); o.Write(buf, 0, n); ctx.AddDone(n); }
                    }
                    if (!Native.MoveFileEx(Native.LongPath(tmp), Native.LongPath(full), 1))
                        throw new IOException(new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error()).Message);
                }
                finally { if (File.Exists(tmp)) { try { File.Delete(tmp); } catch { } } }
                if (when.HasValue && when.Value > DateTime.MinValue) { try { File.SetLastWriteTime(full, when.Value); } catch { } }
                ctx.FileDone();
            };
            if (a.IsSolid)
            {
                using (var r = a.ExtractAllEntries())
                {
                    while (r.MoveToNextEntry())
                    {
                        ctx.Wait();
                        var e = r.Entry;
                        string k = (e.Key ?? "").Replace('\\', '/').Trim('/');
                        if (e.IsDirectory || !wanted(k)) { if (e.IsDirectory && wanted(k)) MakeDir(destDir, bd, k); continue; }
                        using (var s = r.OpenEntryStream()) write(k, s, e.LastModifiedTime);
                    }
                }
            }
            else
            {
                foreach (var e in a.Entries)
                {
                    ctx.Wait();
                    string k = (e.Key ?? "").Replace('\\', '/').Trim('/');
                    if (!wanted(k)) continue;
                    if (e.IsDirectory) { MakeDir(destDir, bd, k); continue; }
                    using (var s = e.OpenEntryStream()) write(k, s, e.LastModifiedTime);
                }
            }
        }

        static void MakeDir(string destDir, string bd, string key)
        {
            string rel = key.StartsWith(bd, StringComparison.OrdinalIgnoreCase) ? key.Substring(bd.Length) : key;
            string full = Path.GetFullPath(Path.Combine(destDir, rel.Replace('/', '\\')));
            if (full.StartsWith(Path.GetFullPath(destDir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) Directory.CreateDirectory(full);
        }

        public void Dispose()
        {
            var d = arc as IDisposable;
            arc = null;
            if (d != null) { try { d.Dispose(); } catch { } }
            var s = sfxStream; sfxStream = null;
            if (s != null) { try { s.Dispose(); } catch { } }
        }
    }
}
