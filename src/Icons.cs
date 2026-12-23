using System.Collections.Generic;
using System.Drawing;

namespace Dosya_Gezgini
{
    // Arayüz simgeleri: renkli Windows tarzı set (PicIcons). Atlasta olmayan anahtarlar (oklar, açılır ok,
    // sekme +/x, "..." gibi pencere denetimleri) Windows'un kendi simge yazı tipiyle çizilir.
    static class Icons
    {
        public const string Paste = "@paste";

        public static bool Has(string glyph) { return glyph != null && PicIcons.Has(glyph, Theme.Win11); }

        static readonly Dictionary<string, string> Alias = new Dictionary<string, string>
        {
            { "qa-arrow-left", "\uE72B" }, { "qa-arrow-right", "\uE72A" }, { "qa-arrow-up", "\uE74A" }, { "qa-rotate-cw", "\uE72C" },
            { "qa-star", "\uE734" }, { "qa-pin", "\uE718" }, { "qa-clock", "\uE823" }, { "qa-gear", "\uE713" },
            { "qa-new", "\uE710" }, { "qa-undo", "\uE7A7" }, { "qa-shortcut", "\uE71B" }, { "qa-openwith", "\uE7AC" }, { "qa-pane", "\uE89A" }, { "qa-details", "\uE8FD" }, { "qa-large", "\uE80A" }, { "@paste", "\uE77F" }, { "qa-wifi", "\uE701" }, { "qa-bluetooth", "\uE702" }, { "qa-home", "\uE80F" }, { "qa-disc", "\uE958" },
            { "qa-close", "\uE711" }, { "qa-closeothers", "\uE711" }, { "qa-moveup", "\uE70E" }, { "qa-movedown", "\uE70D" }, { "\uF001", "\uE7EF" }
        };
        // "qa-..." anahtarının yazı tipi karşılığı; zaten bir simge kodu ise kendisi
        public static string FontGlyph(string key) { string v; return key != null && Alias.TryGetValue(key, out v) ? v : key; }


        public static bool Draw(Graphics g, string glyph, float cx, float cy, float size, Color c, bool w11)
        {
            return PicIcons.Draw(g, glyph, cx, cy, size, c, w11);
        }
    }
}
