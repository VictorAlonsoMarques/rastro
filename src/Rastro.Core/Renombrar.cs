namespace Rastro.Core;

public sealed record Cambio(string Origen, string Destino, string? Problema);

/// <summary>Renombrado en lote con vista previa. Patrón: {nombre} {n} {nn} {nnn} {ext} {fecha}</summary>
public static class Renombrar
{
    public static List<Cambio> Planear(IReadOnlyList<Archivo> filas, string patron, string buscar, string poner, int desde)
    {
        var lista = new List<Cambio>();
        var usados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var origenes = filas.Select(f => f.RutaCompleta).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < filas.Count; i++)
        {
            var f = filas[i];
            var ext = f.EsCarpeta ? "" : Path.GetExtension(f.Nombre);
            var nombre = f.Nombre[..^ext.Length];
            if (buscar.Length > 0) nombre = nombre.Replace(buscar, poner, StringComparison.OrdinalIgnoreCase);
            int n = desde + i;
            var nuevo = (patron.Length == 0 ? "{nombre}" : patron)
                .Replace("{nnn}", n.ToString("000")).Replace("{nn}", n.ToString("00")).Replace("{n}", n.ToString())
                .Replace("{fecha}", f.Fecha?.ToString("yyyy-MM-dd") ?? "").Replace("{ext}", ext.TrimStart('.')).Replace("{nombre}", nombre).Trim().TrimEnd('.') + ext;
            var destino = Path.Combine(f.Carpeta, nuevo);
            string? mal = nuevo.Length == ext.Length ? "Nombre vacío"
                : nuevo.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "Tiene caracteres no permitidos"
                : f.Carpeta.Length == 0 ? "Un disco no se puede renombrar aquí"
                : !usados.Add(destino) ? "Dos archivos acabarían con el mismo nombre"
                : !origenes.Contains(destino) && Path.Exists(destino) ? "Ya existe" : null;
            lista.Add(new(f.RutaCompleta, destino, mal));
        }
        return lista;
    }

    /// <summary>Aplica en dos pasos (vía nombre temporal) para permitir intercambios. Si algo falla, lo deshace todo.</summary>
    public static void Aplicar(IEnumerable<Cambio> cambios)
    {
        var hechos = new Stack<(string de, string a)>();
        void Mover(string de, string a) { if (Directory.Exists(de)) Directory.Move(de, a); else File.Move(de, a); hechos.Push((de, a)); }
        try
        {
            // Lo más profundo primero, para no invalidar rutas si se renombra también la carpeta que lo contiene.
            var pasos = cambios.Where(c => c.Problema == null && c.Origen != c.Destino)
                .GroupBy(c => c.Origen.Count(x => x == '\\')).OrderByDescending(g => g.Key);
            foreach (var nivel in pasos)
            {
                var tmp = nivel.Select(c => (c, t: Path.Combine(Path.GetDirectoryName(c.Origen)!, ".rastro-" + Guid.NewGuid().ToString("N")))).ToList();
                foreach (var (c, t) in tmp) Mover(c.Origen, t);
                foreach (var (c, t) in tmp) Mover(t, c.Destino);
            }
        }
        catch
        {
            while (hechos.TryPop(out var h)) try { if (Directory.Exists(h.a)) Directory.Move(h.a, h.de); else File.Move(h.a, h.de); } catch { }
            throw;
        }
    }
}
