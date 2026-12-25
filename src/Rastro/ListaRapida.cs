using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rastro.Core;
namespace Rastro;

/// <summary>Lista dibujada a mano: solo existe lo que se ve, así que cuesta lo mismo con 10 filas que con 3 millones.</summary>
public sealed class ListaRapida : FrameworkElement
{
    static readonly Letra Normal = new("Segoe UI", FontWeights.Normal), Media = new("Segoe UI", FontWeights.SemiBold);
    const double Cab = 32, Tile = 156, TileAlto = 172;
    public Fuente Fuente = null!; public Imagenes Imagenes = null!; public Ajustes Aj = null!; public ScrollBar Barra = null!;
    public string[] Palabras = [];
    public readonly HashSet<int> Sel = [];
    public int Foco { get; private set; } = -1;
    int _ancla = -1, _encima = -1; double _y, _meta, _pos = -1, _aparece = 1; bool _animando, _propio; TimeSpan _t; string? _arrastre; double _x0; Point _abajo; int _pulsado = -1, _posponer = -1;
    public event Action? SeleccionCambia, Abrir, OrdenCambia, ColumnasCambian; public event Action<Point>? Menu;
    /// <summary>Se dispara tras pintar; sirve para medir tecla → pantalla.</summary>
    public event Action? Pintado;

    // ---------- el mejor resultado ocupa una tarjeta ----------
    const double Extra = 50;
    public bool Destacado => Fuente != null && !Aj.Tabla && !Rejilla && Aj.Relevancia && Palabras.Length > 0 && Fuente.Local != null && Fuente.Grupos == null && Fuente.Fragmentos == null && Fuente.Total > 0;
    double Y(int i) => i * Fila + (Destacado && i > 0 ? Extra : 0);
    double AltoDe(int i) => Destacado && i == 0 ? Fila + Extra : Fila;
    int Indice(double y) => !Destacado ? (int)(y / Fila) : y < Fila + Extra ? 0 : (int)((y - Extra) / Fila);
    readonly List<Rect> _botones = []; int _boton = -1;
    public event Action<int>? Accion;
    int BotonEn(Point p) => _botones.FindIndex(r => r.Contains(p));

    public ListaRapida() { Focusable = true; ClipToBounds = true; FocusVisualStyle = null; SnapsToDevicePixels = true; }

    bool Rejilla => Aj.Miniaturas; double Fila => Aj.Tabla ? 30 : 50;
    double Techo => Rejilla || !Aj.Tabla ? 6 : Cab;
    int Cols => Math.Max(1, (int)((ActualWidth - 8) / Tile));
    double AltoTotal => Rejilla ? Math.Ceiling(Fuente.Total / (double)Cols) * TileAlto + 8 : Fuente.Total * Fila + (Destacado ? Extra : 0) + 6;
    double AltoVista => Math.Max(0, ActualHeight - Techo);

    public void Conectar()
    {
        Fuente.Cambio += Refrescar; Barra.ValueChanged += (_, e) => { if (_propio) return; _y = _meta = e.NewValue; InvalidateVisual(); };
        SizeChanged += (_, _) => Refrescar();
    }
    public void Refrescar()
    {
        if (Fuente == null) return;
        Barra.Margin = new(0, Techo - 2, 2, 2);
        Barra.Maximum = Math.Max(0, AltoTotal - AltoVista); Barra.ViewportSize = Math.Max(1, AltoVista); Barra.LargeChange = Math.Max(1, AltoVista * 0.9); Barra.SmallChange = Fila * 3;
        Barra.Visibility = Barra.Maximum > 0 ? Visibility.Visible : Visibility.Hidden;
        if (_meta > Barra.Maximum) Ir(Barra.Maximum, false);
        InvalidateVisual();
    }
    public static bool Animar => SystemParameters.ClientAreaAnimation;
    void Ir(double y, bool suave)
    {
        _meta = Math.Clamp(y, 0, Barra.Maximum);
        // Saltos enormes: directos. Animar 2 millones de filas no aporta nada.
        if (!suave || !Animar || Math.Abs(_meta - _y) > AltoVista * 4) { _y = _meta; Poner(); InvalidateVisual(); } else Arrancar();
    }
    void Poner() { _propio = true; Barra.Value = _y; _propio = false; }
    void Arrancar() { if (_animando) return; _animando = true; _t = TimeSpan.Zero; CompositionTarget.Rendering += Paso; }
    /// <summary>Un solo reloj para todo; se desconecta en cuanto no hay nada moviéndose.</summary>
    void Paso(object? s, EventArgs e)
    {
        var t = ((RenderingEventArgs)e).RenderingTime; if (t == _t) return;
        double dt = _t == TimeSpan.Zero ? 1 / 60.0 : Math.Min(.05, (t - _t).TotalSeconds); _t = t; bool vivo = false;
        double k = 1 - Math.Exp(-dt * 20);
        if (Math.Abs(_meta - _y) > .4) { _y += (_meta - _y) * k; vivo = true; } else _y = _meta; Poner();
        if (Foco >= 0 && _pos >= 0) { if (Math.Abs(Foco - _pos) > .01) { _pos += (Foco - _pos) * (1 - Math.Exp(-dt * 30)); vivo = true; } else _pos = Foco; }
        if (_aparece < 1) { _aparece = Math.Min(1, _aparece + dt / .14); vivo = true; }
        InvalidateVisual();
        if (!vivo) { CompositionTarget.Rendering -= Paso; _animando = false; }
    }
    /// <summary>Entrada suave de resultados nuevos: ya se leen en el primer fotograma, solo terminan de asentarse.</summary>
    public void Aparecer() { if (Animar) { _aparece = 0; Arrancar(); } }
    void MoverMarca(int antes) { bool cerca = antes >= 0 && Animar && !Rejilla && Math.Abs(Foco - antes) < 12; if (!cerca) _pos = Foco; else { if (_pos < 0) _pos = antes; Arrancar(); } }

    public void Arriba(bool seleccionar)
    {
        Ir(0, false); _pos = seleccionar ? 0 : -1; Sel.Clear(); Foco = _ancla = -1; _encima = -1;
        if (seleccionar && Fuente.Total > 0) { Foco = _ancla = 0; Sel.Add(0); }
        SeleccionCambia?.Invoke(); InvalidateVisual();
    }
    /// <summary>Tras una actualización de fondo, vuelve a marcar los mismos archivos si siguen a la vista.</summary>
    public void Restaurar(HashSet<string> rutas, string? foco)
    {
        Sel.Clear(); int f = -1;
        for (int i = 0, n = Math.Min(Fuente.Total, 10000); i < n && (rutas.Count > Sel.Count || f < 0); i++)
            if (Fuente[i] is { } a) { var r = a.RutaCompleta; if (rutas.Contains(r)) Sel.Add(i); if (r == foco) f = i; }
        Foco = _ancla = f; _pos = f; SeleccionCambia?.Invoke(); InvalidateVisual();
    }

    Brush B(string n) => (Brush)FindResource(n);
    (double nombre, double carpeta, double tam, double fecha) Columnas()
    {
        double w = ActualWidth - 12, f = Aj.AnchoFecha, t = Aj.AnchoTamano, c = Math.Min(Aj.AnchoCarpeta, Math.Max(80, w - f - t - 180));
        if (w < 560) { f = 0; } if (w < 440) { c = 0; }
        return (Math.Max(60, w - f - t - c), c, t, f);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Fuente == null || ActualWidth < 20) return;
        float dpi = (float)VisualTreeHelper.GetDpi(this).PixelsPerDip;
        _botones.Clear();
        if (Rejilla) PintarRejilla(dc, dpi); else if (Aj.Tabla) PintarFilas(dc, dpi); else PintarComoda(dc, dpi);
        Pintado?.Invoke();
    }

    void PintarFilas(DrawingContext dc, float dpi)
    {
        Brush texto = B("Texto"), tenue = B("Tenue"), sel = B("Seleccion"), enc = B("Encima"), marca = B("Marca"), borde = B("Borde"), ac = B("Acento"), banda = B("Banda");
        var (cn, cc, ct, cf) = Columnas(); double h = Fila, ic = 18, tam = 13;
        int a = (int)(_y / h), b = Math.Min(Fuente.Total - 1, (int)((_y + AltoVista) / h) + 1);
        dc.PushClip(new RectangleGeometry(new Rect(0, Cab, ActualWidth, AltoVista)));
        bool falta = false, unica = Sel.Count == 1 && Sel.Contains(Foco);
        if (_aparece < 1) { double q = 1 - Math.Pow(1 - _aparece, 3); dc.PushOpacity(.55 + .45 * q); dc.PushTransform(new TranslateTransform(0, 5 * (1 - q))); }
        if (Foco >= 0)
        {
            double y = Cab + (_pos < 0 ? Foco : _pos) * h - _y;
            if (unica) dc.DrawRoundedRectangle(sel, null, new Rect(4, y + 1, Math.Max(0, ActualWidth - 8), h - 2), 6, 6);
            dc.DrawRoundedRectangle(ac, null, new Rect(4, y + h * .28, 3, h * .44), 1.5, 1.5);
        }
        for (int i = a; i <= b; i++)
        {
            double y = Cab + i * h - _y; var r = new Rect(4, y + 1, ActualWidth - 8, h - 2);
            if (Fuente.Grupos is { } g)
            {
                if ((g[i] & 1) == 0) dc.DrawRectangle(banda, null, new Rect(0, y, ActualWidth, h));
                if (i > 0 && g[i] != g[i - 1]) dc.DrawRectangle(borde, null, new Rect(0, y, ActualWidth, 1));
            }
            if (Sel.Contains(i) && !unica) dc.DrawRoundedRectangle(sel, null, r, 6, 6); else if (i == _encima) dc.DrawRoundedRectangle(enc, null, r, 6, 6);
            if (Fuente[i] is not { } f) { falta = true; dc.DrawRoundedRectangle(enc, null, new Rect(40, y + h / 2 - 4, 160 + i % 5 * 30, 8), 4, 4); continue; }
            if (Imagenes.Icono(f) is { } im) dc.DrawImage(im, new Rect(14, Math.Round(y + (h - ic) / 2), ic, ic));
            double x = 14 + ic + 10; Resaltar(dc, f.Nombre, x, y, h, tam, marca, cn - x - 10);
            Normal.Dibujar(dc, f.Nombre, x, y, h, tam, texto, cn - x - 10, dpi);
            if (cc > 0)
            {
                string? frag = null; Fuente.Fragmentos?.TryGetValue(f.RutaCompleta, out frag);
                if (frag != null) Resaltar(dc, frag, cn, y, h, 12, marca, cc - 14, Fragmento);
                Normal.Dibujar(dc, frag ?? f.Carpeta, cn, y, h, 12, frag != null ? texto : tenue, cc - 14, dpi);
            }
            if (!f.EsCarpeta || f.Tamano > 0) Normal.Dibujar(dc, Formato.Tamano(f.Tamano), cn + cc, y, h, 12, tenue, ct - 18, dpi, true);
            if (cf > 0) Normal.Dibujar(dc, Formato.Fecha(f.Fecha), cn + cc + ct, y, h, 12, tenue, cf - 6, dpi);
        }
        if (_aparece < 1) { dc.Pop(); dc.Pop(); }
        dc.Pop();
        // cabecera
        void C(string t, double x, double w, Orden asc, bool der = false)
        {
            bool activo = !Aj.Relevancia && (Aj.Orden == asc || Aj.Orden == asc + 1);
            var s = activo ? t + (Aj.Orden == asc ? "  ↑" : "  ↓") : t;
            Media.Dibujar(dc, s, x, 0, Cab, 11.5, activo ? ac : tenue, w, dpi, der);
        }
        C("Nombre", 14, cn - 20, Orden.Nombre); if (cc > 0) C(Fuente.Fragmentos != null ? "Coincidencia" : "Carpeta", cn, cc - 14, Orden.Ruta); C("Tamaño", cn + cc, ct - 18, Orden.Tamano, true); if (cf > 0) C("Modificado", cn + cc + ct, cf - 6, Orden.Modificado);
        dc.DrawRectangle(borde, null, new Rect(0, Cab - 1, ActualWidth, 1));
        if (falta) Fuente.Necesito(a, b);
    }
    public string? Fragmento;

    /// <summary>Dos líneas: nombre y debajo dónde está. Sin columnas ni cabecera.</summary>
    void PintarComoda(DrawingContext dc, float dpi)
    {
        Brush texto = B("Texto"), tenue = B("Tenue"), apagado = B("Apagado"), sel = B("Seleccion"), enc = B("Encima"), marca = B("Marca"), borde = B("Borde"), ac = B("Acento"), banda = B("Banda");
        double h = Fila, w = ActualWidth; bool dest = Destacado; int a = Indice(_y), b = Math.Min(Fuente.Total - 1, Indice(_y + AltoVista) + 1);
        bool falta = false, unica = Sel.Count == 1 && Sel.Contains(Foco);
        double fecha = w < 520 ? 0 : 108, peso = w < 420 ? 0 : 74, der = fecha + peso + 24, izq = 58, ancho = Math.Max(60, w - izq - der);
        dc.PushClip(new RectangleGeometry(new Rect(0, Techo, w, AltoVista)));
        if (_aparece < 1) { double q = 1 - Math.Pow(1 - _aparece, 3); dc.PushOpacity(.55 + .45 * q); dc.PushTransform(new TranslateTransform(0, 5 * (1 - q))); }
        if (Foco >= 0)
        {
            double q = _pos < 0 ? Foco : _pos, alto = dest && q < 1 ? h + Extra * (1 - q) : h, y = Techo + (dest && q < 1 ? q * (h + Extra) : q * h + (dest ? Extra : 0)) - _y;
            if (!dest || q >= .5) { if (unica) dc.DrawRoundedRectangle(sel, null, new Rect(8, y + 2, Math.Max(0, w - 18), alto - 4), 9, 9); dc.DrawRoundedRectangle(ac, null, new Rect(8, y + alto * .3, 3, alto * .4), 1.5, 1.5); }
        }
        for (int i = a; i <= b; i++)
        {
            double y = Techo + Y(i) - _y; var r = new Rect(8, y + 2, Math.Max(0, w - 18), h - 4);
            if (dest && i == 0) { if (Fuente[0] is { } m) Tarjeta(dc, m, y, dpi); continue; }
            if (Fuente.Grupos is { } g) { if ((g[i] & 1) == 0) dc.DrawRectangle(banda, null, new Rect(0, y, w, h)); if (i > 0 && g[i] != g[i - 1]) dc.DrawRectangle(borde, null, new Rect(0, y, w, 1)); }
            if (Sel.Contains(i) && !unica) dc.DrawRoundedRectangle(sel, null, r, 9, 9); else if (i == _encima && !Sel.Contains(i)) dc.DrawRoundedRectangle(enc, null, r, 9, 9);
            if (Fuente[i] is not { } f) { falta = true; dc.DrawRoundedRectangle(enc, null, new Rect(izq, y + 12, 170 + i % 5 * 30, 9), 4, 4); dc.DrawRoundedRectangle(enc, null, new Rect(izq, y + 30, 280 + i % 3 * 40, 8), 4, 4); continue; }
            if (Imagenes.Icono(f) is { } im) dc.DrawImage(im, new Rect(21, Math.Round(y + (h - 24) / 2), 24, 24));
            Resaltar(dc, f.Nombre, izq, y + 6, 20, 13.5, marca, ancho);
            Normal.Dibujar(dc, f.Nombre, izq, y + 6, 20, 13.5, texto, ancho, dpi);
            string? frag = null; Fuente.Fragmentos?.TryGetValue(f.RutaCompleta, out frag);
            if (frag != null) { Resaltar(dc, frag, izq, y + 26, 18, 11.5, marca, ancho, Fragmento); Normal.Dibujar(dc, frag, izq, y + 26, 18, 11.5, tenue, ancho, dpi); }
            else Normal.Dibujar(dc, Corta(f.Carpeta.Length == 0 ? "Disco" : f.Carpeta, ancho, 11.5), izq, y + 26, 18, 11.5, apagado, ancho, dpi);
            if (peso > 0 && (!f.EsCarpeta || f.Tamano > 0)) Normal.Dibujar(dc, Formato.Tamano(f.Tamano), w - der + 6, y, h, 12, tenue, peso - 8, dpi, true);
            if (fecha > 0) Normal.Dibujar(dc, Formato.Fecha(f.Fecha), w - fecha - 20, y, h, 12, tenue, fecha, dpi, true);
        }
        if (_aparece < 1) { dc.Pop(); dc.Pop(); }
        dc.Pop();
        if (falta) Fuente.Necesito(a, b);
    }
    void Tarjeta(DrawingContext dc, Archivo f, double y, float dpi)
    {
        double w = ActualWidth, alto = Fila + Extra; bool sel = Sel.Contains(0);
        var caja = new Rect(10, y + 3, Math.Max(0, w - 22), alto - 9);
        dc.DrawRoundedRectangle(B("Campo"), null, caja, 14, 14);
        dc.DrawRoundedRectangle(sel ? B("Seleccion") : null, new Pen(sel ? B("Acento") : B("Borde"), sel ? 1.5 : 1), caja, 14, 14);
        var im = Imagenes.Mini(f) ?? Imagenes.Icono(f);
        if (im != null) { double e = Math.Min(56.0 / im.PixelWidth, 56.0 / im.PixelHeight), iw = im.PixelWidth * e, ih = im.PixelHeight * e; dc.DrawImage(im, new Rect(28 + (56 - iw) / 2, y + (alto - 6 - ih) / 2, iw, ih)); }
        double derecha = caja.Right - 16;
        if (w > 640)
        {
            var zonas = new Rect[3]; string[] nombres = ["Abrir", "Carpeta", "Copiar ruta"];
            for (int k = 2; k >= 0; k--)
            {
                double an = Media.Medir(nombres[k], 12.5) + 30; derecha -= an; zonas[k] = new Rect(derecha, y + (alto - 6 - 34) / 2 + 3, an, 34); derecha -= 8;
                if (k == 0) dc.DrawRoundedRectangle(B("Acento"), null, zonas[0], 9, 9); else dc.DrawRoundedRectangle(B("Campo"), new Pen(B(_boton == k ? "Apagado" : "Borde"), 1), zonas[k], 9, 9);
                if (k == 0 && _boton == 0) dc.DrawRoundedRectangle(B("Encima"), null, zonas[0], 9, 9);
                Media.Dibujar(dc, nombres[k], zonas[k].X + 15, zonas[k].Y, 34, 12.5, B(k == 0 ? "SobreAcento" : "Texto"), an - 24, dpi);
            }
            _botones.AddRange(zonas);
        }
        double x = 100, ancho = Math.Max(60, derecha - x - 8);
        Media.Dibujar(dc, "MEJOR RESULTADO", x, y + 12, 16, 10, B("Acento"), ancho, dpi);
        Resaltar(dc, f.Nombre, x, y + 30, 28, 19, B("Marca"), ancho);
        Normal.Dibujar(dc, f.Nombre, x, y + 30, 28, 19, B("Texto"), ancho, dpi);
        Normal.Dibujar(dc, Corta(f.Carpeta.Length == 0 ? "Disco" : f.Carpeta, ancho - 140, 12), x, y + 62, 18, 12, B("Tenue"), ancho - 140, dpi);
        var dato = string.Join("  ·  ", new[] { f.EsCarpeta ? "Carpeta" : Formato.Tamano(f.Tamano), Formato.Fecha(f.Fecha) }.Where(s => s.Length > 0));
        Normal.Dibujar(dc, dato, x + ancho - 130, y + 62, 18, 11.5, B("Apagado"), 130, dpi, true);
    }

    /// <summary>Recorta por el medio para que se vean el disco y la carpeta final, que es lo que orienta.</summary>
    static string Corta(string r, double max, double tam)
    {
        if (Normal.Medir(r, tam) <= max) return r;
        var p = r.Split('\\'); if (p.Length < 3) return r;
        var cola = p[^1];
        for (int i = p.Length - 2; i > 1; i--) { var mas = p[i] + "\\" + cola; if (Normal.Medir(p[0] + "\\" + p[1] + "\\…\\" + mas, tam) > max) break; cola = mas; }
        return p[0] + "\\" + p[1] + "\\…\\" + cola;
    }

    void Resaltar(DrawingContext dc, string s, double x, double y, double h, double tam, Brush m, double max, string? solo = null)
    {
        foreach (var p in solo != null ? [solo] : Palabras)
        {
            int i = p.Length == 0 ? -1 : Relevancia.Posicion(s, p); if (i < 0 || i + p.Length > s.Length) continue;
            double a = Normal.Medir(s.AsSpan(0, i), tam), w = Normal.Medir(s.AsSpan(i, p.Length), tam);
            if (a >= max) continue;
            dc.DrawRoundedRectangle(m, null, new Rect(x + a - 1, y + h / 2 - tam * .72, Math.Min(w + 2, max - a), tam * 1.5), 3, 3);
        }
    }

    void PintarRejilla(DrawingContext dc, float dpi)
    {
        Brush texto = B("Texto"), tenue = B("Tenue"), sel = B("Seleccion"), enc = B("Encima"), ac = B("Acento");
        int cols = Cols, fa = (int)(_y / TileAlto), a = fa * cols, b = Math.Min(Fuente.Total - 1, ((int)((_y + AltoVista) / TileAlto) + 1) * cols - 1); bool falta = false;
        for (int i = a; i <= b; i++)
        {
            double x = 4 + i % cols * Tile, y = Techo + i / cols * TileAlto - _y; var r = new Rect(x + 3, y + 3, Tile - 6, TileAlto - 6);
            if (Sel.Contains(i)) dc.DrawRoundedRectangle(sel, i == Foco ? new Pen(ac, 1.5) : null, r, 8, 8); else if (i == _encima) dc.DrawRoundedRectangle(enc, null, r, 8, 8);
            if (Fuente[i] is not { } f) { falta = true; continue; }
            BitmapSource? im = Imagenes.Mini(f) ?? Imagenes.Icono(f);
            if (im != null)
            {
                double e = Math.Min(1.0, Math.Min(132.0 / im.PixelWidth, 108.0 / im.PixelHeight)), w = im.PixelWidth * e, hh = im.PixelHeight * e;
                dc.DrawImage(im, new Rect(Math.Round(x + (Tile - w) / 2), Math.Round(y + 10 + (108 - hh) / 2), w, hh));
            }
            double an = Math.Min(Normal.Medir(f.Nombre, 12), Tile - 24);
            Normal.Dibujar(dc, f.Nombre, x + (Tile - an) / 2, y + 122, 20, 12, texto, Tile - 20, dpi);
            var sub = f.EsCarpeta ? "Carpeta" : Formato.Tamano(f.Tamano); double sw = Normal.Medir(sub, 11);
            Normal.Dibujar(dc, sub, x + (Tile - sw) / 2, y + 141, 18, 11, tenue, Tile - 20, dpi);
        }
        if (falta) Fuente.Necesito(a, b);
    }

    // ---------- ratón ----------
    int En(Point p)
    {
        if (p.Y < Techo) return -1; int i;
        if (Rejilla) { int c = (int)((p.X - 4) / Tile); if (p.X < 4 || c >= Cols) return -1; i = (int)((p.Y - Techo + _y) / TileAlto) * Cols + c; }
        else i = Indice(p.Y - Techo + _y);
        return i < Fuente.Total ? i : -1;
    }
    string? Borde(Point p)
    {
        if (Rejilla || !Aj.Tabla || p.Y > Cab) return null; var (n, c, t, f) = Columnas();
        if (c > 0 && Math.Abs(p.X - n + 7) < 6) return "carpeta"; if (Math.Abs(p.X - n - c) < 6) return "tam"; if (f > 0 && Math.Abs(p.X - n - c - t + 7) < 6) return "fecha"; return null;
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { Ir(_meta - e.Delta / 120.0 * (Rejilla ? TileAlto * .6 : Fila * 3), true); e.Handled = true; }
    protected override void OnMouseLeave(MouseEventArgs e) { _encima = -1; InvalidateVisual(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_arrastre != null)
        {
            double d = _x0 - p.X; _x0 = p.X;
            if (_arrastre == "carpeta") Aj.AnchoCarpeta = Math.Clamp(Aj.AnchoCarpeta + d, 80, 1200);
            else if (_arrastre == "tam") Aj.AnchoTamano = Math.Clamp(Aj.AnchoTamano + d, 70, 200);
            else Aj.AnchoFecha = Math.Clamp(Aj.AnchoFecha + d, 90, 260);
            InvalidateVisual(); return;
        }
        Cursor = Borde(p) != null ? Cursors.SizeWE : Aj.Tabla && p.Y < Cab && !Rejilla ? Cursors.Hand : null;
        if (_pulsado >= 0 && e.LeftButton == MouseButtonState.Pressed && (Math.Abs(p.X - _abajo.X) > 6 || Math.Abs(p.Y - _abajo.Y) > 6)) { _pulsado = _posponer = -1; Sacar(); return; }
        int bt = BotonEn(p); if (bt != _boton) { _boton = bt; InvalidateVisual(); } if (bt >= 0) Cursor = Cursors.Hand;
        int i = En(p); if (i != _encima) { _encima = i; InvalidateVisual(); }
    }
    async void Sacar()
    {
        var l = await Fuente.Traer(Sel.Take(2000).ToArray()); if (l.Count == 0 || Mouse.LeftButton != MouseButtonState.Pressed) return;
        var c = new StringCollection(); foreach (var f in l) c.Add(f.RutaCompleta);
        var d = new DataObject(); d.SetFileDropList(c);
        try { DragDrop.DoDragDrop(this, d, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch { }
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus(); var p = e.GetPosition(this);
        if (Borde(p) is { } bo) { _arrastre = bo; _x0 = p.X; CaptureMouse(); return; }
        if (!Rejilla && Aj.Tabla && p.Y < Cab)
        {
            var (n, c, t, _) = Columnas(); var o = p.X < n ? Orden.Nombre : p.X < n + c ? Orden.Ruta : p.X < n + c + t ? Orden.Tamano : Orden.Modificado;
            bool ya = !Aj.Relevancia && (Aj.Orden == o || Aj.Orden == o + 1);
            // Lo útil primero: lo más grande y lo más reciente.
            Aj.Orden = ya ? (Aj.Orden == o ? o + 1 : o) : o is Orden.Tamano or Orden.Modificado ? o + 1 : o;
            Aj.Relevancia = false; OrdenCambia?.Invoke(); return;
        }
        if (BotonEn(p) is >= 0 and var bt) { Marcar(0, false, false); Accion?.Invoke(bt); return; }
        int i = En(p); if (i < 0) { Sel.Clear(); SeleccionCambia?.Invoke(); InvalidateVisual(); return; }
        if (e.ClickCount == 2) { _pulsado = -1; Abrir?.Invoke(); return; }
        _abajo = p; _pulsado = i; var m = Keyboard.Modifiers;
        if (m == 0 && Sel.Contains(i) && Sel.Count > 1) { _posponer = i; return; }
        Marcar(i, (m & ModifierKeys.Shift) != 0, (m & ModifierKeys.Control) != 0);
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_arrastre != null) { _arrastre = null; ReleaseMouseCapture(); ColumnasCambian?.Invoke(); }
        if (_posponer >= 0) { Marcar(_posponer, false, false); _posponer = -1; } _pulsado = -1;
    }
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        Focus(); var p = e.GetPosition(this); int i = En(p); if (i < 0) return;
        if (!Sel.Contains(i)) Marcar(i, false, false); Menu?.Invoke(p);
    }

    // ---------- selección y teclado ----------
    public void Marcar(int i, bool rango, bool sumar)
    {
        if (Fuente.Total == 0) return; i = Math.Clamp(i, 0, Fuente.Total - 1);
        if (rango && _ancla >= 0) { if (!sumar) Sel.Clear(); int a = Math.Min(i, _ancla), b = Math.Max(i, _ancla); for (int k = a; k <= b && Sel.Count < 100_000; k++) Sel.Add(k); }
        else if (sumar) { if (!Sel.Remove(i)) Sel.Add(i); _ancla = i; }
        else { Sel.Clear(); Sel.Add(i); _ancla = i; }
        int antes = Foco; Foco = i; MoverMarca(antes); Ver(i); SeleccionCambia?.Invoke(); InvalidateVisual();
    }
    public void MarcarTodo() { Sel.Clear(); for (int k = 0, n = Math.Min(Fuente.Total, 100_000); k < n; k++) Sel.Add(k); SeleccionCambia?.Invoke(); InvalidateVisual(); }
    public void MarcarSolo(IEnumerable<int> i) { Sel.Clear(); Sel.UnionWith(i); SeleccionCambia?.Invoke(); InvalidateVisual(); }
    void Ver(int i)
    {
        double h = Rejilla ? TileAlto : AltoDe(i), y = Rejilla ? i / Cols * TileAlto : Y(i);
        if (y < _meta) Ir(y, true); else if (y + h > _meta + AltoVista) Ir(y + h - AltoVista + 4, true);
    }
    public bool Tecla(Key k, ModifierKeys m)
    {
        int c = Rejilla ? Cols : 1, pag = Math.Max(1, (int)(AltoVista / (Rejilla ? TileAlto : Fila)) - 1) * c, f = Math.Max(Foco, 0);
        int? d = k switch { Key.Down => Foco < 0 ? 0 : f + c, Key.Up => f - c, Key.PageDown => f + pag, Key.PageUp => f - pag, Key.Home => 0, Key.End => Fuente.Total - 1, Key.Left when Rejilla => f - 1, Key.Right when Rejilla => f + 1, _ => null };
        if (d == null) return false;
        Marcar(d.Value, (m & ModifierKeys.Shift) != 0, false); return true;
    }
    public Point PuntoFoco() { int i = Math.Max(0, Foco); return Rejilla ? new(4 + i % Cols * Tile + 60, Techo + i / Cols * TileAlto - _y + 80) : new(100, Techo + Y(i) - _y + AltoDe(i) / 2); }
}

public static class Formato
{
    static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    public static string Tamano(long b)
    {
        if (b < 0) return ""; if (b < 1024) return b + " B";
        double v = b; int u = 0; string[] n = ["B", "KB", "MB", "GB", "TB"]; while (v >= 1000 && u < 4) { v /= 1024; u++; }
        return v.ToString(v < 10 && u > 1 ? "0.0" : "0", Es) + " " + n[u];
    }
    public static string Numero(long n) => n.ToString("N0", Es);
    public static string Fecha(DateTime? f)
    {
        if (f is not { } d) return ""; int dias = (DateTime.Today - d.Date).Days;
        return dias == 0 ? "Hoy, " + d.ToString("HH:mm", Es) : dias == 1 ? "Ayer, " + d.ToString("HH:mm", Es) : d.ToString("d MMM yyyy", Es);
    }
}
