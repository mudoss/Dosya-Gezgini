using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Dosya_Gezgini
{
    static class Theme
    {
        public static bool Dark, Win11, Tr, OsWin11;
        public static Color Accent, AccentText, Chrome, Surface, Bg, Field, Text, Dim, Border, Hover, HoverS, HoverC, Press, Sel, SelHover, SelBorder, Red, TrashRed, Disabled, MenuBg;
        public static Font UI, UISmall, Glyph, GlyphSmall, GlyphBig, GlyphMid;
        public static float Scale = 1f;
        public static event EventHandler Changed;

        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static int R { get { return Win11 ? S(5) : 0; } }
        public static string L(string tr, string en) { return Tr ? tr : en; }

        public static void Init()
        {
            if (Settings.Language == 1) Tr = true;
            else if (Settings.Language == 2) Tr = false;
            else Tr = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int b;
                    if (k != null && int.TryParse(k.GetValue("CurrentBuildNumber") as string, out b)) OsWin11 = b >= 22000;
                }
            }
            catch { }
            var probe = new Font("Segoe Fluent Icons", 11.5f);
            glyphFamily = probe.Name == "Segoe Fluent Icons" ? probe.FontFamily : new Font("Segoe MDL2 Assets", 11.5f).FontFamily;
            probe.Dispose();
            BuildFonts();
            Reload(false);
        }

        static FontFamily glyphFamily;

        // Yazı tipleri piksel cinsinden kurulur: monitör DPI'ı değişince boyut yalnızca Scale'e bağlıdır.
        public static Font PxFont(FontFamily fam, float pt, FontStyle st)
        {
            return new Font(fam, pt * 96f / 72f * Scale, st, GraphicsUnit.Pixel);
        }
        public static Font PxFont(FontFamily fam, float pt) { return PxFont(fam, pt, FontStyle.Regular); }

        static void BuildFonts()
        {
            UI = PxFont(new FontFamily("Segoe UI"), 9.5f);
            UISmall = PxFont(UI.FontFamily, 8.5f);
            Glyph = PxFont(glyphFamily, 11.5f);
            GlyphSmall = PxFont(glyphFamily, 10f);
            GlyphBig = PxFont(glyphFamily, 14.5f);
            GlyphMid = PxFont(glyphFamily, 13f);
        }

        // Pencerenin bulunduğu monitörün ölçeği değişince çağrılır: yazı tipleri ve ölçekli önbellekler yenilenir.
        public static void SetScale(float s)
        {
            Scale = s;
            BuildFonts();
            foreach (var b in glyphCache.Values) b.Dispose();
            glyphCache.Clear();
        }

        // Dosya listesi gibi ölçek bağımlı kaydırma çubuğu genişliği
        public static int VScroll { get { return Native.VScrollWidth(Scale); } }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        public static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb(255, (int)(a.R * t + b.R * (1 - t)), (int)(a.G * t + b.G * (1 - t)), (int)(a.B * t + b.B * (1 - t)));
        }

        public static void Reload(bool notify)
        {
            Dark = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    if (k != null) Dark = Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
            }
            catch { }
            Win11 = Settings.Style == 2 || (Settings.Style == 0 && OsWin11);
            if (Settings.Language == 1) Tr = true;
            else if (Settings.Language == 2) Tr = false;
            else Tr = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";

            Color acc = C(0x0078D4), accUi = acc;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var pal = k != null ? k.GetValue("AccentPalette") as byte[] : null;
                    if (pal != null && pal.Length >= 20)
                    {
                        acc = Color.FromArgb(255, pal[12], pal[13], pal[14]);
                        accUi = Dark ? Color.FromArgb(255, pal[4], pal[5], pal[6]) : Color.FromArgb(255, pal[16], pal[17], pal[18]);
                    }
                    else
                    {
                        using (var d = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                        {
                            object v = d != null ? d.GetValue("AccentColor") : null;
                            if (v != null)
                            {
                                uint u = unchecked((uint)Convert.ToInt32(v));
                                acc = Color.FromArgb(255, (int)(u & 255), (int)((u >> 8) & 255), (int)((u >> 16) & 255));
                                accUi = acc;
                            }
                        }
                    }
                }
            }
            catch { }
            Accent = acc; AccentText = accUi;

            if (Dark)
            {
                Chrome = C(0x202020); Surface = C(0x2C2C2C); Bg = C(0x191919); Field = C(0x1F1F1F);
                Text = C(0xFFFFFF); Dim = C(0xA8A8A8); Border = C(0x3C3C3C); Hover = C(0x2A2A2A); HoverS = C(0x3A3A3A);
                HoverC = C(0x2D2D2D); Press = C(0x454545); Red = C(0xFF99A4); TrashRed = C(0xFF4444); Disabled = C(0x7C7C7C); MenuBg = C(0x2C2C2C);
            }
            else
            {
                Chrome = C(0xEBEBEB); Surface = C(0xF9F9F9); Bg = C(0xFFFFFF); Field = C(0xFFFFFF);
                Text = C(0x1B1B1B); Dim = C(0x5F5F5F); Border = C(0xDADADA); Hover = C(0xF0F0F0); HoverS = C(0xE8E8E8);
                HoverC = C(0xDEDEDE); Press = C(0xD8D8D8); Red = C(0xC42B1C); TrashRed = C(0xE81123); Disabled = C(0x9A9A9A); MenuBg = C(0xF9F9F9);
            }
            Sel = Blend(accUi, Bg, Dark ? 0.30 : 0.18);
            SelHover = Blend(accUi, Bg, Dark ? 0.40 : 0.26);
            SelBorder = Blend(accUi, Bg, 0.65);
            Native.SetAppDark(Dark);
            glyphCache.Clear();
            if (notify && Changed != null) Changed(null, EventArgs.Empty);
        }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            if (rad <= 0) { p.AddRectangle(r); return p; }
            int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d - 1, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d - 1, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static GraphicsPath TopRound(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Brush b, Rectangle r, int rad)
        {
            if (rad <= 0) { g.FillRectangle(b, r); return; }
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Round(r, rad)) g.FillPath(b, p);
            g.SmoothingMode = old;
        }

        public static void DrawRound(Graphics g, Pen pen, Rectangle r, int rad)
        {
            r.Width -= 1; r.Height -= 1;
            if (rad <= 0) { g.DrawRectangle(pen, r); return; }
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Round(r, rad)) g.DrawPath(pen, p);
            g.SmoothingMode = old;
        }

        public const TextFormatFlags TF = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        static readonly StringFormat glyphFmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        public const string PasteGlyph = Icons.Paste;
        public static bool IsTrash(string glyph) { return glyph == "\uE74D" || glyph == "qa-trash"; }

        public static void DrawGlyph(Graphics g, string glyph, Rectangle r, Color c, Font f)
        {
            if (Icons.Has(glyph))
            {
                float em = f.Size * 1.15f; // yazı tipleri piksel cinsinden
                Icons.Draw(g, glyph, r.X + r.Width / 2f, r.Y + r.Height / 2f, em, c, Win11);
                return;
            }
            var old = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using (var b = new SolidBrush(c)) g.DrawString(Icons.FontGlyph(glyph), f, b, new RectangleF(r.X, r.Y, r.Width, r.Height), glyphFmt);
            g.TextRenderingHint = old;
        }

        public static int LineW { get { return Math.Max(2, S(2)); } }
        public static void HLine(Graphics g, int x1, int x2, int y) { using (var b = new SolidBrush(Border)) g.FillRectangle(b, x1, y, x2 - x1, LineW); }
        public static void VLine(Graphics g, int x, int y1, int y2) { using (var b = new SolidBrush(Border)) g.FillRectangle(b, x, y1, LineW, y2 - y1); }

        public static void DrawText(Graphics g, string s, Rectangle r, Color c, TextFormatFlags extra)
        {
            TextRenderer.DrawText(g, s, UI, r, c, TF | extra);
        }

        public static int TextW(string s) { return TextRenderer.MeasureText(s, UI, new Size(9999, 100), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }

        static Dictionary<string, Bitmap> glyphCache = new Dictionary<string, Bitmap>();
        public static Bitmap GlyphImage(string glyph)
        {
            Bitmap b;
            if (glyphCache.TryGetValue(glyph, out b)) return b;
            int s = S(16);
            b = new Bitmap(s, s);
            Color gc = IsTrash(glyph) ? TrashRed : Text;
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                if (Icons.Has(glyph)) Icons.Draw(g, glyph, s / 2f, s / 2f, s * 0.92f, gc, Win11);
                else
                using (var br = new SolidBrush(gc))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var f = PxFont(Glyph.FontFamily, 9.5f))
                    g.DrawString(Icons.FontGlyph(glyph), f, br, new RectangleF(0, 0, s, s), sf);
            // Yenile simgesi: 90 derece sola (saat yönünün tersine) çevir.
            if (glyph == "\uE72C" || glyph == "qa-rotate-cw")
                b.RotateFlip(RotateFlipType.Rotate270FlipNone);
            }
            glyphCache[glyph] = b;
            return b;
        }

        public static void StyleWindow(Form f) { if (f.IsHandleCreated) Native.StyleWindow(f.Handle, Dark, Win11); }

        // ---- menüler ----
        public static ContextMenuStrip NewMenu()
        {
            var m = new ContextMenuStrip();
            StyleMenu(m);
            return m;
        }

        public static void StyleMenu(ToolStripDropDown m)
        {
            m.Renderer = new MenuRenderer();
            m.Font = UI;
            var dm = m as ToolStripDropDownMenu;
            if (dm != null)
            {
                dm.ShowCheckMargin = false;
                dm.ShowImageMargin = false;
                dm.Opening += (s, e) =>
                {
                    dm.ShowImageMargin = dm.Items.OfType<ToolStripMenuItem>().Any(i => i.Image != null);
                    dm.Padding = Win11 ? new Padding(S(4), S(5), S(4), S(5)) : new Padding(1, 2, 1, 2);
                    FixSeparators(dm);
                };
            }
            m.BackColor = MenuBg;
            m.ForeColor = Text;
            m.Opened += (s, e) => ApplyMenuShape((ToolStripDropDown)s);
            m.ImageScalingSize = new Size(S(16), S(16));
        }

        // Win11 temasında köşeler yuvarlak, Win10 temasında keskin
        static void ApplyMenuShape(ToolStripDropDown d)
        {
            if (!d.IsHandleCreated) return;
            try
            {
                // alt menü: üst menüye bitişik ve ilgili satırla aynı hizada açılsın
                if (d.OwnerItem != null && d.OwnerItem.Owner is ToolStripDropDown)
                {
                    AttachSub(d);
                    d.BeginInvoke((Action)(() => { try { if (d.Visible) AttachSub(d); } catch { } }));
                }
                if (Win11)
                {
                    if (OsWin11) { Native.StyleMenuWindow(d.Handle, true); if (d.Region != null) { d.Region.Dispose(); d.Region = null; } }
                    else
                    {
                        var old = d.Region;
                        using (var gp = Round(new Rectangle(0, 0, d.Width, d.Height), S(8))) d.Region = new Region(gp);
                        if (old != null) old.Dispose();
                    }
                }
                else
                {
                    Native.StyleMenuWindow(d.Handle, false);
                    if (d.Region != null) { d.Region.Dispose(); d.Region = null; }
                }
            }
            catch { }
        }

        static void AttachSub(ToolStripDropDown d)
        {
            var oi = d.OwnerItem;
            var pm = (ToolStripDropDown)oi.Owner;
            bool left = d.Left < pm.Left;
            int x = left ? pm.Left - d.Width + 1 : pm.Right - 1;
            var itemScr = pm.RectangleToScreen(oi.Bounds);
            int y = itemScr.Top - d.Padding.Top - 1;
            // 0x1 NOSIZE | 0x4 NOZORDER | 0x10 NOACTIVATE
            Native.SetWindowPos(d.Handle, IntPtr.Zero, x, y, 0, 0, 0x1 | 0x4 | 0x10);
        }

        // Disk doluluğu: %45'e kadar mavi, %65'e kadar sarı, %85'e kadar turuncu, üstü kırmızı
        public static Color UsageColor(double used)
        {
            int lvl = used < 0.45 ? 0 : used < 0.65 ? 1 : used < 0.85 ? 2 : 3;
            if (Dark) return lvl == 0 ? Color.FromArgb(64, 160, 255) : lvl == 1 ? Color.FromArgb(255, 205, 40) : lvl == 2 ? Color.FromArgb(255, 145, 30) : Color.FromArgb(255, 69, 58);
            return lvl == 0 ? Color.FromArgb(0, 120, 212) : lvl == 1 ? Color.FromArgb(225, 165, 0) : lvl == 2 ? Color.FromArgb(230, 115, 0) : Color.FromArgb(214, 48, 49);
        }

        public static MItem Item(ToolStripItemCollection parent, string text, string glyph, Action click)
        {
            var it = new MItem(text);
            if (glyph != null) it.Image = GlyphImage(glyph);
            if (click != null) it.Click += (s, e) => click();
            it.Padding = Win11 ? new Padding(S(10), S(7), S(24), S(7)) : new Padding(S(10), S(5), S(24), S(5));
            parent.Add(it);
            return it;
        }

        public static MItem Sub(ToolStripItemCollection parent, string text, string glyph)
        {
            var it = Item(parent, text, glyph, null);
            StyleMenu(it.DropDown);
            return it;
        }

        // baştaki, sondaki ve alt alta ayraçları gizler
        static void FixSeparators(ToolStripDropDown d)
        {
            bool prevSep = true; ToolStripItem lastSep = null;
            foreach (ToolStripItem it in d.Items)
            {
                if (it is ToolStripSeparator) { it.Visible = !prevSep; prevSep = true; if (it.Visible) lastSep = it; }
                else if (it.Visible) { prevSep = false; lastSep = null; }
            }
            if (lastSep != null) lastSep.Visible = false;
        }

        public static void Sep(ToolStripItemCollection parent) { parent.Add(new ToolStripSeparator()); }
    }

    // Seçili (işaretli) durumu kendi alanında tutar; çizim bu alandan okunur
    class MItem : ToolStripMenuItem
    {
        public bool Mark;
        public MItem(string text) : base(text) { }
        public new bool Checked { get { return Mark; } set { Mark = value; Invalidate(); } }
    }

    class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.MenuBg; } }
        public override Color ImageMarginGradientBegin { get { return Theme.MenuBg; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.MenuBg; } }
        public override Color ImageMarginGradientEnd { get { return Theme.MenuBg; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.HoverS; } }
        public override Color MenuItemSelected { get { return Theme.HoverS; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Border; } }
    }

    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.MenuBg); }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var g = e.Graphics; int w = e.ToolStrip.Width, h = e.ToolStrip.Height;
            using (var p = new Pen(Theme.Border))
            {
                if (Theme.Win11)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var gp = Theme.Round(new Rectangle(0, 0, w - 1, h - 1), Theme.S(8))) g.DrawPath(p, gp);
                }
                else g.DrawRectangle(p, 0, 0, w - 1, h - 1);
            }
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected && e.Item.Enabled)
            {
                // Win10: kenardan kenara düz kutu; Win11: yuvarlak kutu (menü iç boşluğu sayesinde kenardan ayrık)
                var r = new Rectangle(0, 0, e.Item.Width, e.Item.Height);
                using (var b = new SolidBrush(Theme.HoverS))
                {
                    if (Theme.Win11) Theme.FillRound(e.Graphics, b, r, Theme.S(5));
                    else e.Graphics.FillRectangle(b, r);
                }
            }
        }

        static void DrawTick(Graphics g, Rectangle r, bool enabled)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Theme.Scale; float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (var p = new Pen(enabled ? Theme.AccentText : Theme.Disabled, Math.Max(2f, 2f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(cx - 5.5f * k, cy + 0.5f * k), new PointF(cx - 1.5f * k, cy + 4.5f * k), new PointF(cx + 6f * k, cy - 4.5f * k) });
            g.SmoothingMode = old;
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // metni öğenin tam yüksekliğinde dikey ortala (vurgu kutusuyla aynı eksen)
            var r = new Rectangle(e.TextRectangle.X, 0, Math.Max(10, e.TextRectangle.Width), e.Item.Height);
            var mi = e.Item as MItem;
            bool chk = mi != null && mi.Mark;
            Color c = e.Item.Enabled ? (chk ? Theme.AccentText : Theme.Text) : Theme.Disabled;
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, r, c,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            if (chk)
            {
                var tr = new Rectangle(e.Item.Width - Theme.S(36), 0, Theme.S(26), e.Item.Height);
                DrawTick(e.Graphics, tr, e.Item.Enabled);
            }
        }
        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            if (e.Image == null) return;
            var ir = e.ImageRectangle;
            int w = e.Image.Width, h = e.Image.Height;
            var dst = new Rectangle(ir.X + (ir.Width - w) / 2, (e.Item.Height - h) / 2, w, h);
            if (e.Item.Enabled) e.Graphics.DrawImage(e.Image, dst);
            else
            {
                var cm = new ColorMatrix { Matrix33 = 0.4f };
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    e.Graphics.DrawImage(e.Image, dst, 0, 0, w, h, GraphicsUnit.Pixel, ia);
                }
            }
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = e.Item.Enabled ? Theme.Text : Theme.Disabled; base.OnRenderArrow(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            // soldan ve sağdan boşluklu ayraç
            int th = Math.Max(1, (int)Math.Round(Theme.Scale));
            int y = e.Item.Height / 2;
            int inset = Theme.Win11 ? Theme.S(8) : Theme.S(12);
            using (var b = new SolidBrush(Theme.Border)) e.Graphics.FillRectangle(b, inset, y, e.Item.Width - 2 * inset, th);
        }
    }
}
