using System.Collections.Concurrent;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rastro.Core;
namespace Rastro;

/// <summary>Iconos y miniaturas en hilos aparte. La lista pinta lo que haya y se repinta cuando llega el resto.</summary>
public sealed class Imagenes
{
    readonly Dispatcher _ui; readonly Action _listo;
    readonly Dictionary<string, BitmapSource?> _iconos = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, BitmapSource?> _minis = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _pedidos = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentStack<Action> _cola = new(); readonly SemaphoreSlim _hay = new(0);
    bool _avisado;
    static readonly HashSet<string> Propios = ["exe", "lnk", "ico", "url", "msc", "cpl"];

    public Imagenes(Dispatcher ui, Action listo)
    {
        _ui = ui; _listo = listo;
        for (int i = 0; i < 3; i++)
        {
            var t = new Thread(() => { while (true) { _hay.Wait(); if (_cola.TryPop(out var a)) try { a(); } catch { } } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Rastro imágenes" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
    }
    void Encolar(string clave, Func<BitmapSource?> f, Dictionary<string, BitmapSource?> donde)
    {
        if (!_pedidos.Add(clave)) return;
        _cola.Push(() =>
        {
            BitmapSource? b = null; try { b = f(); } catch { }
            _ui.BeginInvoke(DispatcherPriority.Background, () =>
            {
                _pedidos.Remove(clave);
                if (donde.Count > (donde == _minis ? 600 : 4000)) donde.Clear();
                donde[clave] = b;
                if (_avisado) return; _avisado = true;
                _ui.BeginInvoke(DispatcherPriority.Background, () => { _avisado = false; _listo(); });
            });
        });
        _hay.Release();
    }

    public BitmapSource? Icono(in Archivo a)
    {
        var ext = a.Extension; string clave = a.EsCarpeta ? (a.Carpeta.Length == 0 ? a.Nombre : "|dir") : "." + ext;
        bool carpeta = a.EsCarpeta;
        if (!carpeta && Propios.Contains(ext))
        {
            var ruta = a.RutaCompleta;
            if (_iconos.TryGetValue(ruta, out var b) && b != null) return b;
            if (!_iconos.ContainsKey(ruta)) Encolar(ruta, () => Disco.SoloEnNube(ruta) ? null : Nativo.Icono(ruta, false, true), _iconos);
        }
        if (_iconos.TryGetValue(clave, out var c)) return c;
        bool disco = clave.EndsWith(':');
        Encolar(clave, () => Nativo.Icono(disco ? clave + "\\" : carpeta ? "carpeta" : "x" + clave, carpeta, disco), _iconos);
        return null;
    }
    public BitmapSource? Mini(in Archivo a)
    {
        var ruta = a.RutaCompleta; if (ruta.EndsWith(':')) ruta += "\\";
        if (_minis.TryGetValue(ruta, out var b)) return b;
        Encolar(ruta, () => Nativo.Miniatura(ruta, 256, Disco.SoloEnNube(ruta)), _minis);
        return null;
    }
    /// <summary>Al cambiar de búsqueda, lo pendiente ya no interesa.</summary>
    public void Olvidar() { _cola.Clear(); _pedidos.Clear(); }
}
