using System.Globalization;

namespace Rastro.Core;

/// <summary>Pone arriba lo que probablemente se busca: coincidencia exacta, programas y accesos, cosas recientes; hunde cachés y restos.</summary>
public static class Relevancia
{
    static readonly CompareInfo Cmp = CultureInfo.InvariantCulture.CompareInfo;
    const CompareOptions Laxo = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    static readonly string[] Ruido = [@"\node_modules", @"\$Recycle.Bin", @"\AppData\Local\Temp", @"\WinSxS", @"\.git\", @"\Cache", @"\servicing\", @"\Windows\Installer", @"\obj\", @"\Package Cache", @"\WinGet\", @"\.cargo\", @"\.nuget\", @"\site-packages", @"\System Volume Information"];
    static readonly string[] Propias = [@"\Downloads", @"\Descargas", @"\Documents", @"\Documentos", @"\Pictures"];
    static readonly string[] Destacado = [@"\Start Menu\", @"\Desktop", @"\Escritorio"];


    /// <summary>Igual que el motor: sin distinguir mayúsculas ni acentos.</summary>
    public static bool Contiene(string nombre, string palabra) => Posicion(nombre, palabra) >= 0;
    public static int Posicion(string nombre, string palabra)
    {
        // Casi todos los nombres son ASCII: la búsqueda ordinal va vectorizada; la lingüística solo si hace falta.
        int p = nombre.IndexOf(palabra, StringComparison.OrdinalIgnoreCase);
        if (p >= 0) return p;
        return System.Text.Ascii.IsValid(nombre) && System.Text.Ascii.IsValid(palabra) ? -1 : Cmp.IndexOf(nombre, palabra, Laxo);
    }

    public static int Puntos(in Archivo a, string[] palabras, long ahora)
    {
        int p = 0;
        if (palabras.Length > 0)
        {
            var frase = palabras.Length == 1 ? palabras[0] : string.Join(' ', palabras);
            int punto = a.EsCarpeta ? -1 : a.Nombre.LastIndexOf('.');
            int largo = punto > 0 ? punto : a.Nombre.Length;
            int i = Posicion(a.Nombre, frase);
            if (i == 0) p += largo == frase.Length || a.Nombre.Length == frase.Length ? 1000 : 600;
            else if (i > 0) p += !char.IsLetterOrDigit(a.Nombre[i - 1]) ? 350 : 120;
            p -= Math.Min(120, Math.Abs(largo - frase.Length) * 2);
        }
        var ext = a.EsCarpeta ? "" : a.Extension;
        if (ext is "exe" or "lnk") p += 140;
        else if (ext is "tmp" or "log" or "dll" or "pf" or "mui" or "manifest" or "cat" or "etl" or "dat" or "db" or "ibd" or "idx" or "bin" or "pyc" or "obj" or "pdb") p -= 150;
        else if (ext is "pdf" or "docx" or "doc" or "xlsx" or "pptx" or "txt" or "jpg" or "jpeg" or "png" or "mp4" or "mp3" or "zip") p += 80;
        if (a.EsCarpeta) p += 60;
        foreach (var r in Ruido) if (a.Carpeta.Contains(r, StringComparison.OrdinalIgnoreCase)) { p -= 450; break; }
        if (a.Carpeta.Contains(@":\Windows", StringComparison.OrdinalIgnoreCase)) p -= 200;
        if (a.Carpeta.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase)) p -= 60;
        if (a.Carpeta.Contains(@"\ProgramData\", StringComparison.OrdinalIgnoreCase) && ext is not "lnk") p -= 120;
        foreach (var r in Propias) if (a.Carpeta.Contains(r, StringComparison.OrdinalIgnoreCase)) { p += 200; break; }
        foreach (var r in Destacado) if (a.Carpeta.Contains(r, StringComparison.OrdinalIgnoreCase)) { p += 160; break; }
        if (a.Modificado is > 0 and < long.MaxValue)
        {
            double dias = (ahora - a.Modificado) / (double)TimeSpan.TicksPerDay;
            p += dias < 1 ? 90 : dias < 7 ? 70 : dias < 30 ? 45 : dias < 365 ? 15 : 0;
        }
        return p;
    }

    public static Archivo[] Ordenar(Archivo[] filas, string[] palabras)
    {
        long ahora = DateTime.UtcNow.ToFileTimeUtc();
        var claves = new (int puntos, long fecha, int i)[filas.Length];
        void Uno(int i) => claves[i] = (Puntos(filas[i], palabras, ahora), filas[i].Modificado, i);
        if (filas.Length > 1500) Parallel.For(0, filas.Length, Uno); else for (int i = 0; i < filas.Length; i++) Uno(i);
        // A igualdad de puntos, lo más reciente; después, el orden del motor.
        Array.Sort(claves, static (x, y) => x.puntos != y.puntos ? y.puntos.CompareTo(x.puntos) : x.fecha != y.fecha ? y.fecha.CompareTo(x.fecha) : x.i.CompareTo(y.i));
        var r = new Archivo[filas.Length]; for (int i = 0; i < r.Length; i++) r[i] = filas[claves[i].i];
        return r;
    }

    public static Archivo[] Filtrar(Archivo[] filas, string[] palabras) =>
        Array.FindAll(filas, f => { foreach (var p in palabras) if (!Contiene(f.Nombre, p)) return false; return true; });
}
