using Rastro.Core;
namespace Rastro;

/// <summary>Filas visibles: o bien páginas pedidas al motor según se desplaza la lista, o bien un conjunto completo en memoria.</summary>
public sealed class Fuente(Canal paginas)
{
    const int Tam = 512;
    readonly Dictionary<int, Archivo[]> _pag = [];
    string _consulta = ""; Opciones _op; Orden _orden; int _version; bool _pidiendo; (int, int) _zona;
    public int Total { get; private set; }
    public Archivo[]? Local { get; private set; }
    public int[]? Grupos { get; private set; }
    public Dictionary<string, string>? Fragmentos { get; set; }
    public event Action? Cambio;

    public Archivo? this[int i] => i < 0 || i >= Total ? null : Local != null ? Local[i]
        : _pag.TryGetValue(i / Tam, out var p) && i % Tam < p.Length ? p[i % Tam] : null;

    public void PonerLocal(Archivo[] filas, int[]? grupos = null) { _version++; Local = filas; Grupos = grupos; Total = filas.Length; _pag.Clear(); if (grupos == null && filas.Length == 0) Fragmentos = null; Cambio?.Invoke(); }
    public void PonerRemoto(string q, Opciones op, Orden orden, Pagina p)
    {
        _version++; Local = null; Grupos = null; Fragmentos = null; _pag.Clear(); _consulta = q; _op = op; _orden = orden; Total = p.Total;
        for (int i = 0; i < p.Filas.Length; i += Tam)
        {
            var t = p.Filas[i..Math.Min(i + Tam, p.Filas.Length)];
            if (t.Length == Tam || i + t.Length == p.Total) _pag[i / Tam] = t;
        }
        Cambio?.Invoke();
    }

    public async void Necesito(int desde, int hasta)
    {
        if (Local != null || Total == 0) return;
        _zona = (desde, hasta); if (_pidiendo) return;
        _pidiendo = true;
        try
        {
            while (Local == null)
            {
                int a = Math.Max(0, _zona.Item1) / Tam, b = Math.Min(_zona.Item2, Total - 1) / Tam, falta = -1;
                for (int i = a; i <= b; i++) if (!_pag.ContainsKey(i)) { falta = i; break; }
                if (falta < 0) return;
                int v = _version; var r = await paginas.Buscar(_consulta, _op, _orden, falta * Tam, Tam);
                if (v != _version) continue;
                if (r == null || r.Filas.Length == 0) return;
                if (_pag.Count > 64) _pag.Clear();
                _pag[falta] = r.Filas; Cambio?.Invoke();
            }
        }
        finally { _pidiendo = false; }
    }

    /// <summary>Trae filas concretas aunque no estén a la vista (selecciones grandes).</summary>
    public async Task<List<Archivo>> Traer(IReadOnlyCollection<int> indices)
    {
        var l = new List<Archivo>(indices.Count);
        if (indices.All(i => this[i] != null)) { foreach (var i in indices) l.Add(this[i]!.Value); return l; }
        int v = _version; const int Bloque = 5000;
        foreach (var g in indices.Order().GroupBy(i => i / Bloque))
        {
            var r = await paginas.Buscar(_consulta, _op, _orden, g.Key * Bloque, Bloque);
            if (r == null || v != _version) return [];
            foreach (var i in g) if (i % Bloque < r.Filas.Length) l.Add(r.Filas[i % Bloque]);
        }
        return l;
    }
}
