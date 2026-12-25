using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
namespace Rastro;

public static unsafe class Nativo
{
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint h, int a, ref int v, int s);
    public static void Aspecto(nint h, bool oscuro)
    {
        int v = oscuro ? 1 : 0; DwmSetWindowAttribute(h, 20, ref v, 4);
        v = 3; DwmSetWindowAttribute(h, 38, ref v, 4); // acrílico
        v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); // esquinas redondas
    }

    [DllImport("user32")] public static extern int GetWindowLongW(nint h, int i);
    [DllImport("user32")] static extern int SetWindowLongW(nint h, int i, int v);
    [DllImport("user32")] static extern bool SetWindowPos(nint h, nint z, int x, int y, int cx, int cy, uint f);
    /// <summary>Con el marco extendido (acrílico), Windows pinta sus propios botones detrás de los nuestros. Sin WS_SYSMENU no los pinta.</summary>
    public static void SinBotonesDeWindows(nint h)
    {
        SetWindowLongW(h, -16, GetWindowLongW(h, -16) & ~0x80000);
        SetWindowPos(h, 0, 0, 0, 0, 0, 0x37);
    }

    // ---------- iconos ----------
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO { public nint hIcon; public int iIcon; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string n; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string t; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern nint SHGetFileInfoW(string p, uint a, ref SHFILEINFO i, int s, uint f);
    [DllImport("user32")] static extern bool DestroyIcon(nint h);

    /// <summary>real=false: solo por extensión, sin tocar el disco.</summary>
    public static BitmapSource? Icono(string ruta, bool carpeta, bool real)
    {
        var i = new SHFILEINFO();
        if (SHGetFileInfoW(ruta, carpeta ? 0x10u : 0x80u, ref i, Marshal.SizeOf<SHFILEINFO>(), 0x100u | (real ? 0u : 0x10u)) == 0 || i.hIcon == 0) return null;
        try { var b = Imaging.CreateBitmapSourceFromHIcon(i.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
        catch { return null; }
        finally { DestroyIcon(i.hIcon); }
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(long tam, int flags, out nint hbm); }
    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = true)] static extern int SHCreateItemFromParsingName(string p, nint b, ref Guid i, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory o);
    [DllImport("gdi32")] static extern bool DeleteObject(nint h);
    [DllImport("gdi32")] static extern int GetObjectW(nint h, int n, BITMAP* b);
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int t, w, h, wb; public short p, bpp; public nint bits; }

    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int tam, w, h; public short planos, bpp; public int comp, sz, x, y, u, i; }
    [DllImport("gdi32")] static extern int GetDIBits(nint dc, nint b, uint a, uint n, byte* p, BITMAPINFOHEADER* i, uint u);
    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);

    public static BitmapSource? Miniatura(string ruta, int tam, bool soloCache)
    {
        var g = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(ruta, 0, ref g, out var f) != 0) return null;
        nint hb = 0;
        try
        {
            if (f.GetImage((uint)tam | ((long)tam << 32), soloCache ? 0x10 : 0, out hb) != 0 || hb == 0) return null;
            BITMAP b; GetObjectW(hb, sizeof(BITMAP), &b);
            BitmapSource s;
            if (b.bpp == 32 && b.w > 0)
            {   // GDI sabe si el mapa va de arriba abajo o al revés; se le pide siempre de arriba abajo.
                var d = new byte[b.w * 4 * b.h]; var bi = new BITMAPINFOHEADER { tam = 40, w = b.w, h = -b.h, planos = 1, bpp = 32 };
                nint dc = GetDC(0); try { fixed (byte* pd = d) if (GetDIBits(dc, hb, 0, (uint)b.h, pd, &bi, 0) == 0) return null; } finally { ReleaseDC(0, dc); }
                bool alfa = false; for (int i = 3; i < d.Length; i += 4) if (d[i] != 0) { alfa = true; break; }
                s = BitmapSource.Create(b.w, b.h, 96, 96, alfa ? System.Windows.Media.PixelFormats.Pbgra32 : System.Windows.Media.PixelFormats.Bgr32, null, d, b.w * 4);
            }
            else s = Imaging.CreateBitmapSourceFromHBitmap(hb, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            s.Freeze(); return s;
        }
        catch { return null; }
        finally { if (hb != 0) DeleteObject(hb); Marshal.ReleaseComObject(f); }
    }

    // ---------- acciones ----------
    public static string? Abrir(string ruta, string? verbo = null)
    {
        try
        {
            var i = new ProcessStartInfo(ruta) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(ruta) ?? "" };
            if (verbo != null) i.Verb = verbo;
            Process.Start(i)?.Dispose(); return null;
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return null; } // el usuario dijo que no
        catch (Exception e) { return e.Message; }
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string n, nint b, out nint pidl, uint a, out uint o);
    [DllImport("shell32")] static extern int SHOpenFolderAndSelectItems(nint dir, uint n, nint* items, uint f);
    [DllImport("shell32")] static extern nint ILFindLastID(nint p);
    [DllImport("shell32")] static extern void ILFree(nint p);
    public static void AbrirUbicacion(IReadOnlyList<string> rutas)
    {
        foreach (var g in rutas.GroupBy(r => Path.GetDirectoryName(r) ?? r).Take(5))
        {
            if (SHParseDisplayName(g.Key, 0, out var dir, 0, out _) != 0) continue;
            var hijos = g.Where(r => r != g.Key).Select(r => SHParseDisplayName(r, 0, out var p, 0, out _) == 0 ? p : 0).Where(p => p != 0).ToArray();
            var ids = hijos.Select(ILFindLastID).ToArray();
            fixed (nint* a = ids) SHOpenFolderAndSelectItems(dir, (uint)ids.Length, a, 0);
            foreach (var p in hijos) ILFree(p); ILFree(dir);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT { public nint h; public uint f; public string de; public string? a; public ushort fl; public bool cancelado; public nint m; public string? t; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOPSTRUCT o);
    /// <summary>Siempre a la papelera; si un archivo no cabe en ella, Windows avisa antes de borrarlo.</summary>
    public static bool Papelera(nint h, IEnumerable<string> rutas)
    {
        var o = new SHFILEOPSTRUCT { h = h, f = 3, de = string.Join('\0', rutas) + "\0\0", fl = 0x40 | 0x10 | 0x4000 };
        return SHFileOperationW(ref o) == 0 && !o.cancelado;
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool SHObjectProperties(nint h, uint t, string n, string? p);
    public static void Propiedades(nint h, string ruta) => SHObjectProperties(h, 2, ruta, null);

    public static void Terminal(string carpeta)
    {
        try { Process.Start(new ProcessStartInfo("wt.exe", $"-d \"{carpeta.TrimEnd('\\')}{(carpeta.EndsWith(":\\") ? "\\." : "")}\"") { UseShellExecute = true })?.Dispose(); }
        catch { try { Process.Start(new ProcessStartInfo("powershell.exe") { WorkingDirectory = carpeta, UseShellExecute = true })?.Dispose(); } catch { } }
    }

    // ---------- atajo global y ventana ----------
    [DllImport("user32")] public static extern bool RegisterHotKey(nint h, int id, uint m, uint k);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] static extern nint GetForegroundWindow();

    // ---------- bandeja ----------
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA { public int cb; public nint h; public uint id, fl, msg; public nint ic; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip; public uint st, sm; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info; public uint v; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string it; public uint inf; public Guid g; public nint bi; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint m, ref NOTIFYICONDATA d);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern uint ExtractIconExW(string f, int i, nint* g, nint* p, uint n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string s);
    public const int WM_BANDEJA = 0x8010;
    static nint _icono;
    public static void Bandeja(nint h, bool poner)
    {
        if (_icono == 0) { nint i = 0; ExtractIconExW(Environment.ProcessPath!, 0, null, &i, 1); _icono = i; }
        var d = new NOTIFYICONDATA { h = h, id = 1, fl = 7, msg = WM_BANDEJA, ic = _icono, tip = "Rastro", info = "", it = "" };
        d.cb = Marshal.SizeOf<NOTIFYICONDATA>();
        Shell_NotifyIconW(poner ? 0u : 2u, ref d);
    }

    // ---------- menú contextual de Windows ----------
    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        void ParseDisplayName(nint h, nint b, [MarshalAs(UnmanagedType.LPWStr)] string n, nint e, out nint p, nint a);
        void EnumObjects(nint h, int f, out nint e);
        void BindToObject(nint p, nint b, ref Guid r, out nint o);
        void BindToStorage(nint p, nint b, ref Guid r, out nint o);
        [PreserveSig] int CompareIDs(nint l, nint a, nint b);
        void CreateViewObject(nint h, ref Guid r, out nint o);
        void GetAttributesOf(uint n, nint* a, ref uint f);
        [PreserveSig] int GetUIObjectOf(nint h, uint n, nint* a, ref Guid r, nint res, [MarshalAs(UnmanagedType.IUnknown)] out object? o);
    }
    [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(nint m, uint i, uint a, uint b, uint f);
        [PreserveSig] int InvokeCommand(CMINVOKE* i);
        [PreserveSig] int GetCommandString(nint i, uint f, nint r, nint n, uint c);
    }
    [ComImport, Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(nint m, uint i, uint a, uint b, uint f);
        [PreserveSig] int InvokeCommand(CMINVOKE* i);
        [PreserveSig] int GetCommandString(nint i, uint f, nint r, nint n, uint c);
        [PreserveSig] int HandleMenuMsg(uint m, nint w, nint l);
        [PreserveSig] int HandleMenuMsg2(uint m, nint w, nint l, nint* r);
    }
    [StructLayout(LayoutKind.Sequential)] struct CMINVOKE { public int cb; public uint f; public nint h; public nint verbo, par, dir; public int show; public uint hk; public nint ic; }
    [DllImport("shell32")] static extern int SHBindToParent(nint p, ref Guid r, [MarshalAs(UnmanagedType.Interface)] out IShellFolder f, out nint ult);
    [DllImport("user32")] static extern nint CreatePopupMenu();
    [DllImport("user32")] static extern bool DestroyMenu(nint m);
    [DllImport("user32")] static extern uint TrackPopupMenuEx(nint m, uint f, int x, int y, nint h, nint t);

    public static void MenuWindows(nint h, IReadOnlyList<string> rutas, int x, int y)
    {
        // El menú de Windows solo admite elementos de una misma carpeta.
        var dir = Path.GetDirectoryName(rutas[0]);
        var pidls = rutas.Where(r => Path.GetDirectoryName(r) == dir).Take(200).Select(r => SHParseDisplayName(r, 0, out var p, 0, out _) == 0 ? p : 0).Where(p => p != 0).ToArray();
        if (pidls.Length == 0) return;
        nint menu = 0;
        try
        {
            var gf = typeof(IShellFolder).GUID; var gm = typeof(IContextMenu).GUID;
            if (SHBindToParent(pidls[0], ref gf, out var padre, out _) != 0) return;
            var ids = pidls.Select(ILFindLastID).ToArray();
            object? o; fixed (nint* a = ids) if (padre.GetUIObjectOf(h, (uint)ids.Length, a, ref gm, 0, out o) != 0) return;
            if (o is not IContextMenu cm) return;
            var cm3 = o as IContextMenu3;
            menu = CreatePopupMenu(); cm.QueryContextMenu(menu, 0, 1, 0x7FFF, 0);
            nint Gancho(nint w, int msg, nint wp, nint lp, ref bool ok)
            {
                if (cm3 != null && msg is 0x117 or 0x2B or 0x2C or 0x120) { nint r = 0; if (cm3!.HandleMenuMsg2((uint)msg, wp, lp, &r) == 0) { ok = true; return r; } }
                return 0;
            }
            var src = HwndSource.FromHwnd(h); HwndSourceHook g = Gancho; src.AddHook(g);
            uint cmd; try { cmd = TrackPopupMenuEx(menu, 0x100 | 0x2, x, y, h, 0); } finally { src.RemoveHook(g); }
            if (cmd > 0) { var i = new CMINVOKE { cb = sizeof(CMINVOKE), h = h, verbo = (nint)(cmd - 1), show = 1 }; cm.InvokeCommand(&i); }
        }
        catch (COMException) { }
        finally { if (menu != 0) DestroyMenu(menu); foreach (var p in pidls) ILFree(p); }
    }
}
