using System.Buffers;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Rastro.Core;

public readonly record struct Hallazgo(Archivo Archivo, string Fragmento);

/// <summary>Busca texto dentro de los archivos, en paralelo y sin parar el motor.</summary>
public static partial class Contenido
{
    public const long Maximo = 24 << 20;
    static readonly HashSet<string> Binarios = new("exe dll sys jpg jpeg png gif webp heic mp4 mkv avi mov mp3 flac wav m4a zip rar 7z gz iso img cab msi pdb obj lib bin dat db sqlite pak pdf ttf otf woff woff2 ico class jar node vhd vhdx vmdk ova pyc cur ani nupkg wasm".Split(' '));
    static readonly HashSet<string> Oficina = ["docx", "docm", "xlsx", "xlsm", "pptx", "odt", "ods", "odp"];

    public static bool Legible(in Archivo a) => !a.EsCarpeta && a.Tamano is > 0 and <= Maximo && !Binarios.Contains(a.Extension);

    public static async Task Buscar(IEnumerable<Archivo> archivos, string texto, Action<Hallazgo> alEncontrar, Action alRevisar, CancellationToken ct)
    {
        var op = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 2, 2, 12), CancellationToken = ct };
        await Task.Run(() => Parallel.ForEach(Partitioner(archivos), op, a =>
        {
            try { if (Mirar(a, texto) is { } f) alEncontrar(new(a, f)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException) { }
            alRevisar();
        }), ct);
    }
    static System.Collections.Concurrent.OrderablePartitioner<Archivo> Partitioner(IEnumerable<Archivo> a) =>
        System.Collections.Concurrent.Partitioner.Create(a, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering);

    public static string? Mirar(in Archivo a, string texto)
    {
        var ruta = a.RutaCompleta;
        if (Disco.SoloEnNube(ruta)) return null;
        if (Oficina.Contains(a.Extension)) return MirarOficina(ruta, texto);
        using var h = File.OpenHandle(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.SequentialScan);
        int n = (int)Math.Min(RandomAccess.GetLength(h), Maximo);
        if (n == 0) return null;
        var buf = ArrayPool<byte>.Shared.Rent(n);
        try
        {
            int leido = 0, k;
            while (leido < n && (k = RandomAccess.Read(h, buf.AsSpan(leido, n - leido), leido)) > 0)
            {
                bool primero = leido == 0; leido += k;
                if (primero && !Bom16(buf, leido) && buf.AsSpan(0, Math.Min(leido, 4096)).Contains((byte)0)) return null; // binario
            }
            return EnTexto(Descodificar(buf.AsSpan(0, leido)), texto);
        }
        finally { ArrayPool<byte>.Shared.Return(buf); }
    }

    static bool Bom16(byte[] b, int n) => n >= 2 && ((b[0] == 0xFF && b[1] == 0xFE) || (b[0] == 0xFE && b[1] == 0xFF));

    public static string Descodificar(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b[2..]);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b[2..]);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) b = b[3..];
        return System.Text.Unicode.Utf8.IsValid(b) ? Encoding.UTF8.GetString(b) : Encoding.Latin1.GetString(b);
    }

    static string? MirarOficina(string ruta, string texto)
    {
        using var fs = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var z = new ZipArchive(fs, ZipArchiveMode.Read);
        foreach (var e in z.Entries)
        {
            var n = e.FullName;
            if (!(n is "word/document.xml" or "xl/sharedStrings.xml" or "content.xml" || (n.StartsWith("ppt/slides/slide") && n.EndsWith(".xml")))) continue;
            if (e.Length > 64 << 20) continue;
            using var r = new StreamReader(e.Open());
            var xml = r.ReadToEnd();
            // Fin de párrafo o celda = espacio; el resto de etiquetas parten palabras y se quitan sin más.
            var t = System.Net.WebUtility.HtmlDecode(Etiqueta().Replace(Fin().Replace(xml, " "), ""));
            if (EnTexto(t, texto) is { } f) return f;
        }
        return null;
    }

    static string? EnTexto(string s, string texto)
    {
        int i = s.IndexOf(texto, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return null;
        int a = i, b = i + texto.Length;
        while (a > 0 && i - a < 40 && s[a - 1] is not ('\n' or '\r')) a--;
        while (b < s.Length && b - i < 140 && s[b] is not ('\n' or '\r')) b++;
        return Espacios().Replace(s[a..b], " ").Trim();
    }

    [GeneratedRegex("<[^>]+>")] private static partial Regex Etiqueta();
    [GeneratedRegex("</(w:p|a:p|si|text:p|text:h)>|<w:(tab|br)/>")] private static partial Regex Fin();
    [GeneratedRegex(@"\s+")] private static partial Regex Espacios();
}
