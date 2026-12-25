using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Rastro.Core;

/// <summary>Copias idénticas byte a byte: mismo tamaño → huella de los extremos → huella completa.</summary>
public static class Duplicados
{
    const int Trozo = 64 * 1024;

    public static async Task<List<Archivo[]>> Buscar(IEnumerable<Archivo> archivos, IProgress<(int hechos, int total)>? avance, CancellationToken ct)
    {
        var porTamano = archivos.Where(a => !a.EsCarpeta && a.Tamano > 0).GroupBy(a => a.Tamano).Where(g => g.Count() > 1).ToArray();
        var res = new ConcurrentBag<Archivo[]>();
        int hechos = 0;
        await Task.Run(() => Parallel.ForEach(porTamano, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, g =>
        {
            var vistos = new HashSet<(uint, ulong)>();
            var unicos = new List<(Archivo a, string h)>();
            foreach (var a in g)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var ruta = a.RutaCompleta;
                    if (Disco.SoloEnNube(ruta)) continue;
                    using var f = File.OpenHandle(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (RandomAccess.GetLength(f) != a.Tamano) continue;
                    if (Disco.Identidad(f) is { } id && !vistos.Add(id)) continue;
                    unicos.Add((a, Extremos(f, a.Tamano)));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            foreach (var s in unicos.GroupBy(x => x.h).Where(s => s.Count() > 1))
            {
                if (g.Key <= Trozo * 2) { res.Add(s.Select(x => x.a).ToArray()); continue; }
                foreach (var c in s.Select(x => (x.a, h: Completa(x.a.RutaCompleta, ct))).Where(x => x.h != null).GroupBy(x => x.h).Where(c => c.Count() > 1))
                    res.Add(c.Select(x => x.a).ToArray());
            }
            avance?.Report((Interlocked.Increment(ref hechos), porTamano.Length));
        }), ct);
        // Dentro del grupo, la más antigua primero: es la que se propone conservar.
        return res.Select(g => g.OrderBy(a => a.Modificado).ThenBy(a => a.RutaCompleta.Length).ToArray())
            .OrderByDescending(g => g[0].Tamano * (g.Length - 1)).ToList();
    }

    static string Extremos(Microsoft.Win32.SafeHandles.SafeFileHandle f, long tam)
    {
        var b = new byte[(int)Math.Min(tam, Trozo * 2)];
        int mitad = b.Length <= Trozo ? b.Length : tam <= Trozo * 2 ? b.Length : Trozo;
        Leer(f, b.AsSpan(0, mitad), 0);
        if (mitad < b.Length) Leer(f, b.AsSpan(mitad), tam - (b.Length - mitad));
        return Convert.ToHexString(SHA256.HashData(b));
    }
    static void Leer(Microsoft.Win32.SafeHandles.SafeFileHandle f, Span<byte> d, long pos)
    {
        while (d.Length > 0) { int k = RandomAccess.Read(f, d, pos); if (k == 0) throw new IOException("El archivo cambió"); d = d[k..]; pos += k; }
    }

    public static string? Completa(string ruta, CancellationToken ct)
    {
        try
        {
            using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var f = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            var b = new byte[1 << 20]; int k;
            while ((k = f.Read(b)) > 0) { ct.ThrowIfCancellationRequested(); h.AppendData(b, 0, k); }
            return Convert.ToHexString(h.GetHashAndReset());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
