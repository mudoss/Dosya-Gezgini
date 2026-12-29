using System;
using System.IO;
using System.Text;

namespace Dosya_Gezgini
{
    // Ses dosyasına gömülü albüm kapağını doğrudan okur (Windows küçük resim servisine bağlı değil).
    // mp3: ID3v2 APIC/PIC, flac: PICTURE bloğu, m4a/mp4: moov/udta/meta/ilst/covr
    static class CoverArt
    {
        const int Max = 32 * 1024 * 1024;

        public static byte[] Read(string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (ext != ".mp3" && ext != ".flac" && ext != ".m4a" && ext != ".mp4" && ext != ".m4v") return null;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (ext == ".mp3") return Id3(f);
                if (ext == ".flac") return Flac(f);
                return Mp4(f, 0, f.Length, 0);
            }
        }

        static byte[] Bytes(Stream f, long n)
        {
            if (n < 0 || n > Max || n > f.Length - f.Position) return null;
            var b = new byte[n];
            int got = 0, r;
            while (got < n && (r = f.Read(b, got, (int)n - got)) > 0) got += r;
            return got == n ? b : null;
        }

        static int BE(byte[] b, int o, int n) { int v = 0; for (int i = 0; i < n; i++) v = (v << 8) | b[o + i]; return v; }
        static int Safe(byte[] b, int o) { return ((b[o] & 127) << 21) | ((b[o + 1] & 127) << 14) | ((b[o + 2] & 127) << 7) | (b[o + 3] & 127); }

        // "FF 00" -> "FF" (ID3 unsynchronisation)
        static byte[] Resync(byte[] b)
        {
            var m = new MemoryStream(b.Length);
            for (int i = 0; i < b.Length; i++)
            {
                m.WriteByte(b[i]);
                if (b[i] == 0xFF && i + 1 < b.Length && b[i + 1] == 0) i++;
            }
            return m.ToArray();
        }

        static byte[] Id3(Stream f)
        {
            var h = Bytes(f, 10);
            if (h == null || h[0] != 'I' || h[1] != 'D' || h[2] != '3') return null;
            int ver = h[3], flags = h[5];
            if (ver < 2 || ver > 4) return null;
            var tag = Bytes(f, Math.Min(Safe(h, 6), f.Length - 10));
            if (tag == null) return null;
            if (ver < 4 && (flags & 0x80) != 0) tag = Resync(tag);
            int p = 0;
            if (ver > 2 && (flags & 0x40) != 0 && tag.Length > 4) p = ver == 3 ? BE(tag, 0, 4) + 4 : Safe(tag, 0);
            int head = ver == 2 ? 6 : 10, idLen = ver == 2 ? 3 : 4;
            byte[] first = null;
            while (p >= 0 && p + head <= tag.Length && tag[p] != 0)
            {
                string id = Encoding.ASCII.GetString(tag, p, idLen);
                int size = ver == 2 ? BE(tag, p + 3, 3) : ver == 3 ? BE(tag, p + 4, 4) : Safe(tag, p + 4);
                int fl = ver == 2 ? 0 : tag[p + 9];
                p += head;
                if (size <= 0 || size > tag.Length - p) break;
                if (id == "APIC" || id == "PIC")
                {
                    var d = new byte[size];
                    Array.Copy(tag, p, d, 0, size);
                    if (ver == 4 && (fl & 1) != 0 && d.Length > 4) { var t = new byte[d.Length - 4]; Array.Copy(d, 4, t, 0, t.Length); d = t; }
                    if (ver == 4 && ((fl & 2) != 0 || (flags & 0x80) != 0)) d = Resync(d);
                    int type;
                    var img = Picture(d, ver == 2, out type);
                    if (img != null)
                    {
                        if (type == 3) return img;   // ön kapak
                        if (first == null) first = img;
                    }
                }
                p += size;
            }
            return first;
        }

        static byte[] Picture(byte[] d, bool v22, out int type)
        {
            type = 0;
            if (d.Length < 6) return null;
            int enc = d[0], q = 1;
            if (v22) q += 3; else { while (q < d.Length && d[q] != 0) q++; q++; }
            if (q >= d.Length) return null;
            type = d[q++];
            if (enc == 1 || enc == 2) { while (q + 1 < d.Length && (d[q] != 0 || d[q + 1] != 0)) q += 2; q += 2; }
            else { while (q < d.Length && d[q] != 0) q++; q++; }
            if (q >= d.Length) return null;
            var img = new byte[d.Length - q];
            Array.Copy(d, q, img, 0, img.Length);
            return img;
        }

        static byte[] Flac(Stream f)
        {
            var m = Bytes(f, 4);
            if (m == null || Encoding.ASCII.GetString(m) != "fLaC") return null;
            while (true)
            {
                var h = Bytes(f, 4);
                if (h == null) return null;
                int len = BE(h, 1, 3);
                if ((h[0] & 127) == 6)
                {
                    var b = Bytes(f, len);
                    if (b == null || b.Length < 32) return null;
                    int p = 4, n = BE(b, p, 4); p += 4 + n;          // mime
                    if (p < 0 || p + 4 > b.Length) return null;
                    n = BE(b, p, 4); p += 4 + n + 16;                 // açıklama, boyutlar
                    if (p < 0 || p + 4 > b.Length) return null;
                    n = BE(b, p, 4); p += 4;
                    if (n <= 0 || n > b.Length - p) return null;
                    var img = new byte[n]; Array.Copy(b, p, img, 0, n);
                    return img;
                }
                if ((h[0] & 128) != 0 || len > f.Length - f.Position) return null;
                f.Position += len;
            }
        }

        static byte[] Mp4(Stream f, long start, long end, int depth)
        {
            long p = start;
            while (p + 8 <= end && depth < 8)
            {
                f.Position = p;
                var h = Bytes(f, 8);
                if (h == null) return null;
                long size = (uint)BE(h, 0, 4), head = 8;
                if (size == 1) { var x = Bytes(f, 8); if (x == null) return null; size = ((long)(uint)BE(x, 0, 4) << 32) | (uint)BE(x, 4, 4); head = 16; }
                else if (size == 0) size = end - p;
                if (size < head || size > end - p) return null;
                string id = "" + (char)h[4] + (char)h[5] + (char)h[6] + (char)h[7];
                if (id == "moov" || id == "udta" || id == "meta" || id == "ilst" || id == "covr")
                {
                    var r = Mp4(f, p + head + (id == "meta" ? 4 : 0), p + size, depth + 1);
                    if (r != null) return r;
                }
                else if (id == "data" && depth > 0 && size > head + 8)
                {
                    f.Position = p + head;
                    var d = Bytes(f, size - head);
                    int type = d == null ? 0 : BE(d, 0, 4);
                    if (type == 13 || type == 14) { var img = new byte[d.Length - 8]; Array.Copy(d, 8, img, 0, img.Length); return img; }
                }
                p += size;
            }
            return null;
        }
    }
}
