using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Dosya_Gezgini
{
    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        void ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, out uint eaten, out IntPtr pidl, ref uint attrs);
        void EnumObjects(IntPtr hwnd, int flags, out IntPtr enumIDList);
        void BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        void BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        void CreateViewObject(IntPtr hwnd, ref Guid riid, out IntPtr ppv);
        void GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint inOut);
        void GetUIObjectOf(IntPtr hwnd, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);
        void GetDisplayNameOf(IntPtr pidl, uint flags, IntPtr strret);
        void SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags, out IntPtr pidlOut);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize; public uint fMask; public IntPtr hwnd; public IntPtr lpVerb;
        [MarshalAs(UnmanagedType.LPStr)] public string lpParameters;
        [MarshalAs(UnmanagedType.LPStr)] public string lpDirectory;
        public int nShow; public uint dwHotKey; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.LPStr)] public string lpTitle;
        public IntPtr lpVerbW;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpParametersW;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpDirectoryW;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpTitleW;
        public Native.POINT ptInvoke;
    }

    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint idFirst, uint idLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint idFirst, uint idLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wp, IntPtr lp);
    }

    [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint idFirst, uint idLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wp, IntPtr lp);
        [PreserveSig] int HandleMenuMsg2(uint msg, IntPtr wp, IntPtr lp, out IntPtr result);
    }

    static class ShellMenu
    {
        public class Extra { public string Text, Glyph; public Action Do; public Extra(string t, string g, Action a) { Text = t; Glyph = g; Do = a; } }

        [StructLayout(LayoutKind.Sequential)]
        struct MENUITEMINFO
        {
            public int cbSize; public uint fMask, fType, fState, wID;
            public IntPtr hSubMenu, hbmpChecked, hbmpUnchecked, dwItemData, dwTypeData;
            public uint cch; public IntPtr hbmpItem;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMenuItemInfo(IntPtr h, uint item, bool byPos, ref MENUITEMINFO mii);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool InsertMenuItem(IntPtr h, uint item, bool byPos, ref MENUITEMINFO mii);
        [DllImport("user32.dll")] static extern bool RemoveMenu(IntPtr h, uint pos, uint flags);
        [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);


        static bool IsSep(IntPtr menu, int i)
        {
            var mii = new MENUITEMINFO { cbSize = Marshal.SizeOf(typeof(MENUITEMINFO)), fMask = 0x100 };
            return GetMenuItemInfo(menu, (uint)i, true, ref mii) && (mii.fType & 0x800) != 0;
        }

        // baştaki, sondaki ve alt alta gelen ayraçları temizler
        static void CleanSeparators(IntPtr menu)
        {
            bool prevSep = true;
            for (int i = 0; i < GetMenuItemCount(menu); i++)
            {
                if (IsSep(menu, i)) { if (prevSep) { RemoveMenu(menu, (uint)i, 0x400); i--; } else prevSep = true; }
                else prevSep = false;
            }
            for (int i = GetMenuItemCount(menu) - 1; i >= 0 && IsSep(menu, i); i--) RemoveMenu(menu, (uint)i, 0x400);
        }

        static IntPtr ToHBitmap(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER)), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            IntPtr bits, dc = GetDC(IntPtr.Zero);
            IntPtr hb = CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
            ReleaseDC(IntPtr.Zero, dc);
            if (hb == IntPtr.Zero) return hb;
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var buf = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), buf, 0, w * 4);
                    for (int x = 0; x < w; x++)
                    {
                        int a = buf[x * 4 + 3];
                        buf[x * 4] = (byte)(buf[x * 4] * a / 255); buf[x * 4 + 1] = (byte)(buf[x * 4 + 1] * a / 255); buf[x * 4 + 2] = (byte)(buf[x * 4 + 2] * a / 255);
                    }
                    Marshal.Copy(buf, 0, new IntPtr(bits.ToInt64() + (long)y * w * 4), w * 4);
                }
            }
            finally { bmp.UnlockBits(data); }
            return hb;
        }

        static void InsertItem(IntPtr menu, uint pos, uint id, string text, string glyph, List<IntPtr> bitmaps)
        {
            IntPtr txt = Marshal.StringToHGlobalUni(text);
            try
            {
                var mii = new MENUITEMINFO { cbSize = Marshal.SizeOf(typeof(MENUITEMINFO)), fMask = 0x2 | 0x40 | 0x100, fType = 0, wID = id, dwTypeData = txt };
                if (glyph != null)
                {
                    IntPtr hb = ToHBitmap(Theme.GlyphImage(glyph));
                    if (hb != IntPtr.Zero) { bitmaps.Add(hb); mii.fMask |= 0x80; mii.hbmpItem = hb; }
                }
                InsertMenuItem(menu, pos, true, ref mii);
            }
            finally { Marshal.FreeHGlobal(txt); }
        }

        static IContextMenu2 cm2; static IContextMenu3 cm3;
        static readonly Guid IID_IShellFolder = new Guid("000214E6-0000-0000-C000-000000000046");
        static readonly Guid IID_IContextMenu = new Guid("000214E4-0000-0000-C000-000000000046");

        public static bool HandleMsg(ref Message m)
        {
            try
            {
                if (cm3 != null)
                {
                    IntPtr res;
                    if (cm3.HandleMenuMsg2((uint)m.Msg, m.WParam, m.LParam, out res) == 0) { m.Result = res; return true; }
                }
                else if (cm2 != null)
                {
                    if (cm2.HandleMenuMsg((uint)m.Msg, m.WParam, m.LParam) == 0) { m.Result = IntPtr.Zero; return true; }
                }
            }
            catch { }
            return false;
        }

        class Ctx : IDisposable
        {
            public IntPtr[] Pidls, Childs; public IntPtr ParentPtr, CmPtr; public IShellFolder Parent; public IContextMenu Cm;
            public void Dispose()
            {
                if (Cm != null) { try { Marshal.ReleaseComObject(Cm); } catch { } }
                if (Parent != null) { try { Marshal.ReleaseComObject(Parent); } catch { } }
                if (Pidls != null) foreach (var p in Pidls) if (p != IntPtr.Zero) Native.ILFree(p);
            }
        }

        static Ctx Build(Form owner, List<string> paths)
        {
            var c = new Ctx();
            c.Pidls = new IntPtr[paths.Count]; c.Childs = new IntPtr[paths.Count];
            try
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    uint a;
                    if (Native.SHParseDisplayName(paths[i], IntPtr.Zero, out c.Pidls[i], 0, out a) != 0) { c.Dispose(); return null; }
                    c.Childs[i] = Native.ILFindLastID(c.Pidls[i]);
                }
                Guid sf = IID_IShellFolder; IntPtr dummy;
                if (Native.SHBindToParent(c.Pidls[0], ref sf, out c.ParentPtr, out dummy) != 0) { c.Dispose(); return null; }
                c.Parent = (IShellFolder)Marshal.GetObjectForIUnknown(c.ParentPtr);
                Marshal.Release(c.ParentPtr);
                Guid cmi = IID_IContextMenu;
                c.Parent.GetUIObjectOf(owner.Handle, (uint)c.Childs.Length, c.Childs, ref cmi, IntPtr.Zero, out c.CmPtr);
                c.Cm = (IContextMenu)Marshal.GetObjectForIUnknown(c.CmPtr);
                Marshal.Release(c.CmPtr);
                return c;
            }
            catch { c.Dispose(); return null; }
        }

        public static void Show(Form owner, List<string> paths, Point screen, List<Extra> extras, Func<string, bool> verbHandler, string dir)
        {
            if (paths.Count == 0) return;
            var c = Build(owner, paths);
            if (c == null) return;
            IntPtr menu = IntPtr.Zero;
            var bitmaps = new List<IntPtr>();
            try
            {
                menu = Native.CreatePopupMenu();
                uint flags = 0x4 /*EXPLORE*/ | 0x10 /*CANRENAME*/;
                if ((Control.ModifierKeys & Keys.Shift) != 0) flags |= 0x100;
                c.Cm.QueryContextMenu(menu, 0, 1, 0x7FFF, flags);
                if (extras != null && extras.Count > 0)
                {
                    uint def = Native.GetMenuDefaultItem(menu, 1, 0);
                    uint pos = def == 0xFFFFFFFF ? 0 : def + 1;
                    Native.InsertMenu(menu, pos, 0x400 | 0x800, UIntPtr.Zero, null);
                    for (int i = extras.Count - 1; i >= 0; i--) InsertItem(menu, pos, (uint)(0x8000 + i), extras[i].Text, extras[i].Glyph, bitmaps);
                }
                CleanSeparators(menu);
                cm2 = c.Cm as IContextMenu2; cm3 = c.Cm as IContextMenu3;
                int cmd = Native.TrackPopupMenuEx(menu, 0x100 | 0x2, screen.X, screen.Y, owner.Handle, IntPtr.Zero);
                cm2 = null; cm3 = null;
                if (cmd <= 0) return;
                if (cmd >= 0x8000) { extras[cmd - 0x8000].Do(); return; }
                string verb = GetVerb(c.Cm, cmd - 1);
                if (verb != null && verbHandler != null && verbHandler(verb.ToLowerInvariant())) return;
                Invoke(c.Cm, owner, (IntPtr)(cmd - 1), IntPtr.Zero, screen, dir);
            }
            catch { }
            finally
            {
                cm2 = null; cm3 = null;
                if (menu != IntPtr.Zero) Native.DestroyMenu(menu);
                foreach (var hb in bitmaps) DeleteObject(hb);
                c.Dispose();
            }
        }

        public static void InvokeVerb(Form owner, List<string> paths, string verb)
        {
            var c = Build(owner, paths);
            if (c == null) return;
            IntPtr menu = IntPtr.Zero, va = IntPtr.Zero, vw = IntPtr.Zero;
            try
            {
                menu = Native.CreatePopupMenu();
                c.Cm.QueryContextMenu(menu, 0, 1, 0x7FFF, 0x4);
                va = Marshal.StringToHGlobalAnsi(verb); vw = Marshal.StringToHGlobalUni(verb);
                Invoke(c.Cm, owner, va, vw, Cursor.Position, null);
            }
            catch { }
            finally
            {
                if (menu != IntPtr.Zero) Native.DestroyMenu(menu);
                if (va != IntPtr.Zero) Marshal.FreeHGlobal(va);
                if (vw != IntPtr.Zero) Marshal.FreeHGlobal(vw);
                c.Dispose();
            }
        }

        static string GetVerb(IContextMenu cm, int id)
        {
            var sb = new StringBuilder(256);
            try { if (cm.GetCommandString((UIntPtr)id, 4, IntPtr.Zero, sb, 256) == 0) return sb.ToString(); } catch { }
            return null;
        }

        static void Invoke(IContextMenu cm, Form owner, IntPtr verbA, IntPtr verbW, Point pt, string dir)
        {
            var ci = new CMINVOKECOMMANDINFOEX();
            ci.cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFOEX));
            ci.fMask = 0x4000 | 0x20000000;
            if ((Control.ModifierKeys & Keys.Control) != 0) ci.fMask |= 0x40000000;
            if ((Control.ModifierKeys & Keys.Shift) != 0) ci.fMask |= 0x10000000;
            ci.hwnd = owner.Handle; ci.lpVerb = verbA; ci.lpVerbW = verbW == IntPtr.Zero ? verbA : verbW;
            ci.nShow = 1; ci.ptInvoke = new Native.POINT { X = pt.X, Y = pt.Y };
            ci.lpDirectoryW = dir;
            cm.InvokeCommand(ref ci);
        }
    }
}
