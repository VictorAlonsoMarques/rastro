using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Rastro.Core;

[Flags] public enum Opciones : uint { Ninguna = 0, Mayusculas = 1, PalabraCompleta = 2, Ruta = 4, Regex = 8, Acentos = 16 }

public enum Orden : uint
{
    Nombre = 1, NombreDesc, Ruta, RutaDesc, Tamano, TamanoDesc, Extension, ExtensionDesc,
    Creado = 11, CreadoDesc, Modificado, ModificadoDesc,
    Usos = 19, UsosDesc, Cambiado, CambiadoDesc,
}

public readonly record struct Archivo(string Nombre, string Carpeta, long Tamano, long Modificado, bool EsCarpeta)
{
    public string RutaCompleta => Carpeta.Length == 0 ? Nombre : Carpeta.EndsWith('\\') ? Carpeta + Nombre : Carpeta + "\\" + Nombre;
    public string Extension
    {
        get
        {
            if (EsCarpeta) return "";
            int p = Nombre.LastIndexOf('.');
            return p < 0 || p == Nombre.Length - 1 ? "" : Nombre[(p + 1)..].ToLowerInvariant();
        }
    }
    public DateTime? Fecha => Modificado is <= 0 or long.MaxValue ? null : DateTime.FromFileTime(Modificado);
}

public sealed record Pagina(int Total, int Desde, Archivo[] Filas);

/// <summary>
/// Canal IPC con el motor. Cada canal tiene su propia ventana de mensajes e hilo:
/// una consulta nueva sustituye a la anterior del mismo canal, y nunca se bloquea la interfaz.
/// </summary>
public sealed unsafe class Canal : IDisposable
{
    const uint WM_COPYDATA = 0x4A, WM_CIERRE = 0x8001, WM_ENVIAR = 0x8002;
    const uint QUERY2W = 18;
    const uint PEDIR = 0x1 | 0x2 | 0x10 | 0x40; // nombre, carpeta, tamaño, modificado

    sealed record Peticion(uint Id, string Texto, Opciones Op, Orden Orden, int Desde, int Max, TaskCompletionSource<Pagina?> Fin);

    readonly Func<nint> _motor;
    readonly Thread _hilo;
    readonly ManualResetEventSlim _listo = new();
    readonly WndProc _proc;
    readonly string _clase = "RastroCanal" + Guid.NewGuid().ToString("N");
    nint _hwnd;
    Peticion? _siguiente, _actual;
    int _id;

    public Canal(Func<nint> ventanaMotor)
    {
        _motor = ventanaMotor;
        _proc = Proc;
        _hilo = new Thread(Bucle) { IsBackground = true, Name = "Rastro IPC", Priority = ThreadPriority.AboveNormal };
        _hilo.Start();
        _listo.Wait();
    }

    /// <summary>Devuelve null si otra consulta posterior la sustituyó o el motor no responde.</summary>
    public Task<Pagina?> Buscar(string texto, Opciones op, Orden orden, int desde, int max)
    {
        var p = new Peticion((uint)Interlocked.Increment(ref _id), texto, op, orden, desde, max,
            new(TaskCreationOptions.RunContinuationsAsynchronously));
        Interlocked.Exchange(ref _siguiente, p)?.Fin.TrySetResult(null);
        PostMessageW(_hwnd, WM_ENVIAR, 0, 0);
        return p.Fin.Task;
    }

    void Bucle()
    {
        fixed (char* clase = _clase)
        {
            var wc = new WNDCLASSW { lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), lpszClassName = clase, hInstance = GetModuleHandleW(0) };
            RegisterClassW(&wc);
            _hwnd = CreateWindowExW(0, clase, clase, 0, 0, 0, 0, 0, -3, 0, wc.hInstance, 0);
        }
        ChangeWindowMessageFilterEx(_hwnd, WM_COPYDATA, 1, 0);
        _listo.Set();
        MSG m;
        while (GetMessageW(&m, 0, 0, 0) > 0) DispatchMessageW(&m);
        _actual?.Fin.TrySetResult(null);
        _siguiente?.Fin.TrySetResult(null);
    }

    nint Proc(nint h, uint msg, nint w, nint l)
    {
        switch (msg)
        {
            case WM_ENVIAR: Enviar(); return 0;
            case WM_COPYDATA:
                var cds = (COPYDATA*)l;
                var a = _actual;
                if (a != null && (uint)cds->dwData == a.Id)
                {
                    _actual = null;
                    // Si ya hay otra esperando, no perdemos tiempo leyendo esta.
                    a.Fin.TrySetResult(Leer((byte*)cds->lpData, cds->cbData));
                }
                return 1;
            case WM_CIERRE: DestroyWindow(h); PostQuitMessage(0); return 0;
        }
        return DefWindowProcW(h, msg, w, l);
    }

    void Enviar()
    {
        var p = Interlocked.Exchange(ref _siguiente, null);
        if (p == null) return;
        _actual?.Fin.TrySetResult(null);
        _actual = p;
        nint motor = _motor();
        if (motor == 0) { _actual = null; p.Fin.TrySetResult(null); return; }
        int bytes = 28 + (p.Texto.Length + 1) * 2;
        byte[] buf = new byte[bytes];
        fixed (byte* b = buf)
        {
            uint* d = (uint*)b;
            d[0] = (uint)_hwnd; d[1] = p.Id; d[2] = (uint)p.Op; d[3] = (uint)p.Desde; d[4] = (uint)p.Max; d[5] = PEDIR; d[6] = (uint)p.Orden;
            p.Texto.AsSpan().CopyTo(new Span<char>(b + 28, p.Texto.Length));
            var cds = new COPYDATA { dwData = (nint)QUERY2W, cbData = bytes, lpData = (nint)b };
            nint r;
            nint ok = SendMessageTimeoutW(motor, WM_COPYDATA, _hwnd, (nint)(&cds), 2, 5000, &r);
            if ((ok == 0 || r == 0) && _actual == p) { _actual = null; p.Fin.TrySetResult(null); }
        }
    }

    static Pagina? Leer(byte* b, int largo)
    {
        if (largo < 20) return null;
        uint* c = (uint*)b;
        int total = (int)c[0], n = (int)c[1], desde = (int)c[2];
        uint campos = c[3];
        var filas = new Archivo[n];
        string carpetaPrevia = "";
        for (int i = 0; i < n; i++)
        {
            uint flags = c[5 + i * 2];
            byte* q = b + c[6 + i * 2];
            string nombre = "", carpeta = "";
            long tam = -1, mod = -1;
            if ((campos & 1) != 0) { int k = *(int*)q; nombre = new string((char*)(q + 4), 0, k); q += 4 + (k + 1) * 2; }
            if ((campos & 2) != 0)
            {
                int k = *(int*)q;
                var s = new ReadOnlySpan<char>(q + 4, k);
                carpeta = s.SequenceEqual(carpetaPrevia) ? carpetaPrevia : carpetaPrevia = new string(s);
                q += 4 + (k + 1) * 2;
            }
            if ((campos & 0x10) != 0) { tam = *(long*)q; q += 8; }
            if ((campos & 0x40) != 0) { mod = *(long*)q; }
            filas[i] = new Archivo(nombre, carpeta, tam, mod, (flags & 3) != 0);
        }
        return new Pagina(total, desde, filas);
    }

    public void Dispose() => PostMessageW(_hwnd, WM_CIERRE, 0, 0);

    delegate nint WndProc(nint h, uint m, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)] internal struct COPYDATA { public nint dwData; public int cbData; public nint lpData; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public nint h; public uint m; public nint w, l; public uint t; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct WNDCLASSW { public uint style; public nint lpfnWndProc; public int a, b; public nint hInstance, hIcon, hCursor, hbr; public char* menu; public char* lpszClassName; }
    [DllImport("user32")] static extern ushort RegisterClassW(WNDCLASSW* c);
    [DllImport("user32")] static extern nint CreateWindowExW(uint ex, char* c, char* t, uint s, int x, int y, int w, int h, nint p, nint m, nint i, nint l);
    [DllImport("user32")] static extern int GetMessageW(MSG* m, nint h, uint a, uint b);
    [DllImport("user32")] static extern nint DispatchMessageW(MSG* m);
    [DllImport("user32")] static extern nint DefWindowProcW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] static extern bool DestroyWindow(nint h);
    [DllImport("user32")] static extern void PostQuitMessage(int c);
    [DllImport("user32")] static extern bool ChangeWindowMessageFilterEx(nint h, uint m, uint a, nint f);
    [DllImport("user32")] internal static extern nint SendMessageTimeoutW(nint h, uint m, nint w, nint l, uint f, uint t, nint* r);
    [DllImport("kernel32")] static extern nint GetModuleHandleW(nint n);
}
