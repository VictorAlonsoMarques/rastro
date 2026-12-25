using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Rastro.Core;

public static class Disco
{
    /// <summary>Archivos «solo en la nube» (OneDrive, Nextcloud…): leerlos los descargaría.</summary>
    public static bool SoloEnNube(string ruta)
    {
        try { return ((int)File.GetAttributes(ruta) & (0x1000 | 0x40000 | 0x400000)) != 0; } catch { return true; }
    }

    /// <summary>Identidad física, para no tomar dos enlaces duros por dos copias.</summary>
    public static (uint, ulong)? Identidad(SafeFileHandle h) =>
        GetFileInformationByHandle(h, out var i) ? (i.Volumen, ((ulong)i.IdAlto << 32) | i.IdBajo) : null;

    [DllImport("kernel32")] static extern bool GetFileInformationByHandle(SafeFileHandle h, out InfoCruda i);
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct InfoCruda { public uint Atrib; public long C, A, M; public uint Volumen, TamAlto, TamBajo, Enlaces, IdAlto, IdBajo; }
}
