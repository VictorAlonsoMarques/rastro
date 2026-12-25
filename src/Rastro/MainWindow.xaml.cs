using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Rastro.Core;
namespace Rastro;

public partial class MainWindow : Window
{
    const int Completo = 10_000; // por debajo de esto se trae todo: relevancia y filtrado instantáneo en local
    readonly Ajustes _aj; readonly Motor _motor; readonly bool _prueba;
    readonly Canal _canal, _canalPag; public readonly Fuente Fuente; readonly Imagenes _img;
    readonly DispatcherTimer _refresco = new() { Interval = TimeSpan.FromSeconds(3) }, _espera = new() { Interval = TimeSpan.FromMilliseconds(280) }, _avisoT = new() { Interval = TimeSpan.FromSeconds(4) }, _vistaT = new() { Interval = TimeSpan.FromMilliseconds(70) };
    Categoria _cat; Opciones _op; int _turno; bool _salir, _especial; nint _h; long _ultimaTecla;
    CancellationTokenSource? _tarea; List<Cambio>? _deshacer;
    // Último conjunto completo, para afinar al instante mientras se sigue escribiendo.
    Archivo[]? _base; string[] _basePalabras = []; Categoria _baseCat; Opciones _baseOp; Orden _baseOrden; string _ultimaConsulta = "";
    public double UltimaMs { get; private set; }

    static readonly (Categoria c, string n, string i)[] Cats = [
        (Categoria.Todo, "Todo", ""), (Categoria.Carpetas, "Carpetas", "\uE8B7"), (Categoria.Documentos, "Documentos", "\uE8A5"), (Categoria.Imagenes, "Imágenes", "\uEB9F"), (Categoria.Videos, "Vídeos", "\uE714"),
        (Categoria.Audio, "Audio", "\uE8D6"), (Categoria.Programas, "Programas", "\uECAA"), (Categoria.Comprimidos, "Comprimidos", "\uF012"), (Categoria.Codigo, "Código", "\uE943")];

    public MainWindow(Ajustes aj, Motor motor, bool prueba)
    {
        _aj = aj; _motor = motor; _prueba = prueba;
        _canal = new(motor.Ventana); _canalPag = new(motor.Ventana); Fuente = new(_canalPag);
        InitializeComponent();
        _img = new(Dispatcher, () => Lista.InvalidateVisual());
        Width = Math.Min(aj.Ancho, SystemParameters.WorkArea.Width); Height = Math.Min(aj.Alto, SystemParameters.WorkArea.Height);
        Lista.Fuente = Fuente; Lista.Imagenes = _img; Lista.Aj = aj; Lista.Barra = Barra; Lista.Conectar();

        foreach (var (c, n, icono) in Cats)
        {
            var i = new TextBlock { Text = icono.Length == 0 ? "\uE71D" : icono, FontFamily = (FontFamily)FindResource("Iconos"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 0) };
            var fila = new StackPanel { Orientation = Orientation.Horizontal, Children = { i, new TextBlock { Text = n, VerticalAlignment = VerticalAlignment.Center } } };
            var b = new Button { Style = (Style)FindResource("Pastilla"), Content = fila, Tag = c, ToolTip = $"Ctrl+{(int)c + 1}" };
            System.Windows.Automation.AutomationProperties.SetName(b, n); b.Click += (_, _) => PonerCategoria(c); Chips.Children.Add(b);
        }
        // En ventanas estrechas, las categorías se quedan sin icono para caber.
        SizeChanged += (_, _) => { foreach (Button b in Chips.Children) ((StackPanel)b.Content).Children[0].Visibility = ActualWidth < 1060 ? Visibility.Collapsed : Visibility.Visible; Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => MoverRaya(false)); };
        Chips.Loaded += (_, _) => MoverRaya(false);

        Caja.TextChanged += (_, _) =>
        {
            Pista.Visibility = Caja.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; BBorrar.Visibility = Caja.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _ultimaTecla = Environment.TickCount64; PintarEstrella(); PintarFiltrado(); _ = Buscar();
        };
        BBorrar.Click += (_, _) => { Caja.Clear(); Caja.Focus(); };
        BFavorita.Click += (_, _) => AlternarFavorita();
        BLateral.Click += (_, _) => AlternarLateral(); BMini.Click += (_, _) => AlternarMini(); BVista.Click += (_, _) => AlternarVista();
        BFiltros.Click += (_, _) => VerFiltros(); BOrden.Click += (_, _) => Flotar(BOrden, PanelOrden()); BMas.Click += (_, _) => Flotar(BMas, PanelMas());
        BMin.Click += (_, _) => WindowState = WindowState.Minimized; BMax.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; BCerrar.Click += (_, _) => Close();
        StateChanged += (_, _) => { Raiz.Padding = new(WindowState == WindowState.Maximized ? 7 : 0); BMax.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922"; };
        Lista.SeleccionCambia += () => { PintarEstado(); _vistaT.Stop(); if (_aj.Vista) _vistaT.Start(); };
        Lista.Abrir += () => _ = AbrirSel(); Lista.Accion += k => _ = k == 0 ? AbrirSel() : Con(k == 1 ? AbrirUbicacion : l => CopiarTexto(l.Select(x => x.RutaCompleta).ToArray())); Lista.Menu += p => _ = MenuArchivo(p); Lista.OrdenCambia += () => { _base = null; _aj.Guardar(); _ = Buscar(); }; Lista.ColumnasCambian += _aj.Guardar;
        PreviewKeyDown += Teclas;
        _espera.Tick += (_, _) => { _espera.Stop(); _ = BuscarContenido(); };
        _avisoT.Tick += (_, _) => { _avisoT.Stop(); Fundir(Aviso, false); };
        _vistaT.Tick += (_, _) => { _vistaT.Stop(); _ = PintarVista(); };
        _refresco.Tick += (_, _) => _ = Refrescar();
        BMini.IsChecked = aj.Miniaturas; BVista.IsChecked = aj.Vista;
        if (aj.Vista) Vista.Width = 292; if (aj.Lateral) { Lateral.Width = 208; } PintarLateral();
        SourceInitialized += (_, _) => { _h = new WindowInteropHelper(this).Handle; var s = HwndSource.FromHwnd(_h); s.CompositionTarget.BackgroundColor = Colors.Transparent; s.AddHook(Mensajes); Nativo.Aspecto(_h, Tema.Oscuro); Nativo.SinBotonesDeWindows(_h); if (!prueba) { Nativo.Bandeja(_h, true); if (!PonerAtajo()) Avisar($"El atajo {_aj.Atajo} lo usa otro programa. Puedes cambiarlo en Ajustes."); } };
        Closing += (_, e) => { GuardarTamano(); if (_salir || _prueba) return; if (_aj.CerrarABandeja) { e.Cancel = true; Ocultar(); } else Salir(); };
        _motor.Arrancar(); _ = EsperarMotor();
    }

    // ---------- ventana ----------
    static readonly uint _reinicioBarra = Nativo.RegisterWindowMessageW("TaskbarCreated");
    nint Mensajes(nint h, int m, nint w, nint l, ref bool ok)
    {
        if (m == 0x312) { ok = true; if (IsVisible && IsActive) Ocultar(); else Mostrar(""); }
        else if (m == Nativo.WM_BANDEJA) { ok = true; int e = (int)(l & 0xFFFF); if (e == 0x202) Mostrar(""); else if (e == 0x205) MenuBandeja(); }
        else if (m == _reinicioBarra && !_prueba) Nativo.Bandeja(_h, true);
        else if (m == 0x1A && _aj.Tema == "sistema" && l != 0 && System.Runtime.InteropServices.Marshal.PtrToStringUni(l) == "ImmersiveColorSet") CambiarTema("sistema");
        return 0;
    }
    public void PrepararOculta() => new WindowInteropHelper(this).EnsureHandle();
    public void Mostrar(string texto)
    {
        bool estaba = IsVisible; Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!_prueba) { Activate(); Nativo.SetForegroundWindow(_h); }
        if (texto.Length > 0) { PonerCategoria(Categoria.Todo); Caja.Text = texto; Caja.CaretIndex = texto.Length; } else Caja.SelectAll();
        Caja.Focus(); _refresco.Start(); _ = Refrescar();
        if (!estaba && Anima) { Contenido.BeginAnimation(OpacityProperty, A(0, 1, 130)); var t = new TranslateTransform(); Contenido.RenderTransform = t; t.BeginAnimation(TranslateTransform.YProperty, A(8, 0, 200)); }
    }
    public void Ocultar() { _aj.Recordar(Caja.Text); GuardarTamano(); PintarLateral(); _refresco.Stop(); Hide(); }
    void GuardarTamano() { if (WindowState == WindowState.Normal && ActualWidth > 0) { _aj.Ancho = ActualWidth; _aj.Alto = ActualHeight; } if (!_prueba) _aj.Guardar(); }
    void Salir() { _salir = true; _tarea?.Cancel(); _aj.Recordar(Caja.Text); _aj.Guardar(); Nativo.Bandeja(_h, false); Nativo.UnregisterHotKey(_h, 1); _motor.Cerrar(); Application.Current.Shutdown(); }

    public bool PonerAtajo()
    {
        Nativo.UnregisterHotKey(_h, 1); if (_aj.Atajo.Length == 0) return true;
        uint m = 0x4000; Key k = Key.None;
        foreach (var p in _aj.Atajo.Split('+')) switch (p) { case "Ctrl": m |= 2; break; case "Alt": m |= 1; break; case "Mayús": m |= 4; break; case "Win": m |= 8; break; case "Espacio": k = Key.Space; break; default: Enum.TryParse(p, out k); break; }
        return k != Key.None && Nativo.RegisterHotKey(_h, 1, m, (uint)KeyInterop.VirtualKeyFromKey(k));
    }
    void CambiarTema(string t) { _aj.Tema = t; Tema.Aplicar(t, _prueba); Nativo.Aspecto(_h, Tema.Oscuro); Lista.InvalidateVisual(); _aj.Guardar(); }

    // ---------- animaciones ----------
    static bool Anima => ListaRapida.Animar;
    static DoubleAnimation A(double? de, double a, int ms) => new() { From = de, To = a, Duration = TimeSpan.FromMilliseconds(Anima ? ms : 0), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
    static readonly HashSet<FrameworkElement> _saliendo = [];
    /// <summary>Idempotente: pedir otra vez lo mismo no reinicia la animación (eso hacía parpadear la carga).</summary>
    static void Fundir(FrameworkElement e, bool ver)
    {
        if (ver) { bool salia = _saliendo.Remove(e); if (e.Visibility == Visibility.Visible && !salia) return; e.Visibility = Visibility.Visible; e.BeginAnimation(OpacityProperty, A(0, 1, 160)); var t = new TranslateTransform(); e.RenderTransform = t; t.BeginAnimation(TranslateTransform.YProperty, A(8, 0, 220)); }
        else if (e.Visibility == Visibility.Visible && _saliendo.Add(e)) { var a = A(null, 0, 120); a.Completed += (_, _) => { if (_saliendo.Remove(e)) e.Visibility = Visibility.Collapsed; }; e.BeginAnimation(OpacityProperty, a); }
    }
    void MoverRaya(bool anim = true)
    {
        var b = Chips.Children.OfType<Button>().First(x => (Categoria)x.Tag == _cat);
        foreach (Button x in Chips.Children) x.SetResourceReference(ForegroundProperty, x == b ? "Acento" : "Tenue");
        double x0 = b.TranslatePoint(new(), Chips).X, w = Math.Max(8, b.ActualWidth);
        RayaX.BeginAnimation(TranslateTransform.XProperty, A(null, x0, anim ? 220 : 0)); Raya.BeginAnimation(WidthProperty, A(anim ? Raya.ActualWidth : w, w, anim ? 220 : 0));
    }
    public void AlternarLateral() { _aj.Lateral = !_aj.Lateral; PintarLateral(); Lateral.BeginAnimation(WidthProperty, A(Lateral.ActualWidth, _aj.Lateral ? 208 : 0, 220)); _aj.Guardar(); }
    public void AlternarVista() { _aj.Vista = !_aj.Vista; BVista.IsChecked = _aj.Vista; Vista.BeginAnimation(WidthProperty, A(Vista.ActualWidth, _aj.Vista ? 292 : 0, 220)); _aj.Guardar(); if (_aj.Vista) _ = PintarVista(); }
    public void AlternarMini() { _aj.Miniaturas = !_aj.Miniaturas; BMini.IsChecked = _aj.Miniaturas; Lista.Refrescar(); Lista.BeginAnimation(OpacityProperty, A(.3, 1, 180)); _aj.Guardar(); }
    public void PonerCategoria(Categoria c) { if (_cat == c) return; _cat = c; MoverRaya(); PintarEstrella(); _ = Buscar(); Lista.Aparecer(); }

    // ---------- búsqueda ----------
    bool _preparando;
    /// <summary>Un solo vigilante; mientras tanto nadie más toca la pantalla de carga.</summary>
    async Task EsperarMotor()
    {
        if (_preparando) return; _preparando = true;
        var reloj = Stopwatch.StartNew(); bool pintado = false;
        while (true)
        {
            var e = _motor.Estado(); if (e == EstadoMotor.Listo) break;
            if (e == EstadoMotor.Falta) { _preparando = false; Cargando(false); MostrarVacio("Falta el motor de búsqueda", "Rastro usa el índice de Everything, que es gratis. Instálalo desde voidtools.com con la opción «Servicio» y vuelve a intentarlo.", "Reintentar", () => { _motor.Arrancar(); _ = EsperarMotor(); }); return; }
            // Con el índice ya guardado tarda un segundo: no vale la pena enseñar nada.
            if (!pintado && reloj.ElapsedMilliseconds > 500) { pintado = true; Cargando(true); Lista.Visibility = Barra.Visibility = Visibility.Hidden; Estado.Text = ""; MostrarVacio("Preparando el índice", "La primera vez se leen todos los discos y tarda unos segundos. Después se abre al momento.", null, null); }
            await Task.Delay(120);
        }
        _preparando = false; Cargando(false); Lista.Visibility = Visibility.Visible; Fundir(Vacio, false); Lista.Refrescar(); await Buscar(); _ = Precargar();
    }
    void Cargando(bool si)
    {
        Giro.Visibility = si ? Visibility.Visible : Visibility.Collapsed;
        ((RotateTransform)Giro.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, si && Anima ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(.9)) { RepeatBehavior = RepeatBehavior.Forever } : null);
    }

    public async Task Buscar()
    {
        if (_preparando) return;
        int t = ++_turno; var reloj = Stopwatch.GetTimestamp(); _espera.Stop(); _tarea?.Cancel(); _especial = false;
        var q = Consulta.Traducir(Caja.Text, (_op & Opciones.Regex) != 0); _ultimaConsulta = Componer(q);
        Lista.Palabras = q.Palabras; Lista.Fragmento = null;
        if (q.Contenido != null) { if (q.Contenido.Length < 2) { Estado.Text = "Escribe al menos 2 letras del texto que buscas dentro de los archivos"; return; } _espera.Start(); Estado.Text = "Buscando dentro de los archivos…"; return; }
        _img.Olvidar();
        var orden = OrdenMotor;
        // 1) Si solo se ha alargado la búsqueda anterior, los resultados ya están en memoria.
        bool local = false;
        if (_base != null && q.Simple && _baseCat == _cat && _baseOp == _op && _op == 0 && _baseOrden == orden && Alarga(_basePalabras, q.Palabras))
        {
            var f = Relevancia.Filtrar(_base, q.Palabras); Presentar(f, q.Palabras, true); local = true;
            UltimaMs = Stopwatch.GetElapsedTime(reloj).TotalMilliseconds;
        }
        // 1b) O ya se hizo hace poco (borrar letras, primeras letras precargadas).
        var clave = (_ultimaConsulta, _op, orden, _aj.Relevancia); Pagina? previa = null;
        if (!local && _memoria.TryGetValue(clave, out previa)) { Aplicar(previa, q, orden); UltimaMs = Stopwatch.GetElapsedTime(reloj).TotalMilliseconds; }
        // 2) El motor manda: confirma o corrige.
        var p = await Pedir(q, orden);
        if (t != _turno) return;
        if (p == null) { if (_motor.Estado() != EstadoMotor.Listo) { _motor.Arrancar(); _ = EsperarMotor(); } return; }
        Recordar(clave, p); _anterior = q.Palabras; _anteriorTotal = p.Total;
        if (previa != null && Iguales(previa, p)) return;
        if (!local && previa == null) UltimaMs = Stopwatch.GetElapsedTime(reloj).TotalMilliseconds;
        Aplicar(p, q, orden, local || previa != null);
    }

    readonly Dictionary<(string, Opciones, Orden, bool), Pagina> _memoria = []; readonly Queue<(string, Opciones, Orden, bool)> _turnoMemoria = new(); int _filasMemoria;
    void Recordar((string, Opciones, Orden, bool) k, Pagina p)
    {
        if (_memoria.TryGetValue(k, out var v)) _filasMemoria -= v.Filas.Length; else _turnoMemoria.Enqueue(k);
        _memoria[k] = p; _filasMemoria += p.Filas.Length;
        while (_filasMemoria > 80_000 && _turnoMemoria.Count > 1) { var x = _turnoMemoria.Dequeue(); if (_memoria.Remove(x, out var y)) _filasMemoria -= y.Filas.Length; }
    }
    static bool Iguales(Pagina a, Pagina b) => a.Total == b.Total && a.Filas.AsSpan().SequenceEqual(b.Filas);
    /// <summary>Deja listas las búsquedas de una letra, que son las más anchas y las primeras que se piden siempre.</summary>
    public async Task Precargar()
    {
        if (!_aj.Relevancia || _precargado) return; _precargado = true;
        using var c = new Canal(_motor.Ventana);
        foreach (var l in "abcdefghijklmnopqrstuvwxyz")
        {
            while (Environment.TickCount64 - _ultimaTecla < 1000) await Task.Delay(300); // nunca mientras escribe
            var k = (l.ToString(), Opciones.Ninguna, Orden.ModificadoDesc, true); if (_memoria.ContainsKey(k)) continue;
            if (await c.Buscar(k.Item1, 0, Orden.ModificadoDesc, 0, 512) is { } p) Recordar(k, p); await Task.Delay(25);
        }
    }
    bool _precargado; string[] _anterior = []; int _anteriorTotal;

    void Aplicar(Pagina p, Consulta q, Orden orden, bool sustituye = false)
    {
        bool entero = p.Filas.Length == p.Total;
        if (entero && q.Simple && q.Palabras.Length > 0) { _base = p.Filas; _basePalabras = q.Palabras; _baseCat = _cat; _baseOp = _op; _baseOrden = orden; } else _base = null;
        if (entero && _aj.Relevancia && q.Palabras.Length > 0)
        {
            var n = Relevancia.Ordenar(p.Filas, q.Palabras);
            if (sustituye && Fuente.Local != null && n.AsSpan().SequenceEqual(Fuente.Local)) { PintarEstado(); return; }
            Fuente.PonerLocal(n);
        }
        else if (sustituye && Fuente.Local != null && p.Filas.AsSpan().SequenceEqual(Fuente.Local)) { PintarEstado(); return; }
        else Fuente.PonerRemoto(_ultimaConsulta, _op, orden, p);
        if (!sustituye || Lista.Foco <= 0) Lista.Arriba(Caja.Text.Length > 0); Tras(p.Total);
    }
    /// <summary>El motor va bastante más rápido en orden de nombre. Como la relevancia se calcula aquí, se pide así siempre que quepa entero.</summary>
    async Task<Pagina?> Pedir(Consulta q, Orden orden)
    {
        int letras = q.Palabras.Sum(x => x.Length);
        // Con pocas letras casi nunca cabe, y serían dos consultas en vez de una.
        bool ancha = _anteriorTotal > Completo * 4 && Alarga(_anterior, q.Palabras);
        if (_aj.Relevancia && letras >= 5 && !ancha) { int t = _turno; var r = await _canal.Buscar(_ultimaConsulta, _op, Orden.Nombre, 0, Completo); if (r == null || t != _turno || r.Filas.Length == r.Total) return r; }
        return await _canal.Buscar(_ultimaConsulta, _op, orden, 0, letras >= 3 ? Completo : 512);
    }
    Orden OrdenMotor => _aj.Relevancia ? Orden.ModificadoDesc : _aj.Orden;
    string Componer(Consulta q) => (Consulta.Filtro(_cat) + " " + q.Motor).Trim();
    static bool Alarga(string[] a, string[] b)
    {
        if (a.Length == 0 || b.Length < a.Length) return false;
        for (int i = 0; i < a.Length; i++) if (!b[i].Contains(a[i], StringComparison.OrdinalIgnoreCase)) return false; return true;
    }
    void Presentar(Archivo[] f, string[] palabras, bool arriba) { Fuente.PonerLocal(_aj.Relevancia ? Relevancia.Ordenar(f, palabras) : f); if (arriba) Lista.Arriba(true); Tras(f.Length); }
    void Tras(int total)
    {
        if (total > 0) { Fundir(Vacio, false); PintarEstado(); return; }
        bool filtrada = _cat != Categoria.Todo;
        MostrarVacio("Nada con ese nombre", filtrada ? "Solo estás mirando una categoría. Prueba en todos los archivos." : "Comprueba cómo está escrito o usa menos palabras. Para buscar un texto dentro de los archivos, usa contiene:", filtrada ? "Buscar en todo" : Caja.Text.Trim().Length > 1 && !Caja.Text.Contains(':') ? "Buscar dentro de los archivos" : null,
            filtrada ? () => PonerCategoria(Categoria.Todo) : () => { Caja.Text = $"contiene:\"{Caja.Text.Trim().Replace("\"", "")}\""; Caja.CaretIndex = Caja.Text.Length; });
        PintarEstado();
    }
    void MostrarVacio(string t, string s, string? boton, Action? a)
    {
        VacioTitulo.Text = t; VacioTexto.Text = s; VacioBoton.Content = boton; VacioBoton.Visibility = boton == null ? Visibility.Collapsed : Visibility.Visible;
        _vacioAccion = a; if (!_vacioListo) { _vacioListo = true; VacioBoton.Click += (_, _) => _vacioAccion?.Invoke(); } Fundir(Vacio, true);
    }
    Action? _vacioAccion; bool _vacioListo;

    /// <summary>Refleja cambios del disco sin mover la lista ni perder la selección.</summary>
    async Task Refrescar()
    {
        if (!IsVisible || _preparando || _especial || _espera.IsEnabled || Environment.TickCount64 - _ultimaTecla < 1200 || Mouse.LeftButton == MouseButtonState.Pressed) return;
        int t = _turno; var q = Consulta.Traducir(Caja.Text, (_op & Opciones.Regex) != 0); if (q.Contenido != null) return;
        var orden = OrdenMotor;
        var p = await Pedir(q, orden);
        if (p == null || t != _turno || _especial) return;
        bool entero = p.Filas.Length == p.Total, rel = entero && _aj.Relevancia && q.Palabras.Length > 0;
        var filas = rel ? Relevancia.Ordenar(p.Filas, q.Palabras) : p.Filas;
        bool igual = p.Total == Fuente.Total; for (int i = 0; igual && i < Math.Min(filas.Length, 512); i++) igual = Fuente[i] is not { } x || x.Equals(filas[i]);
        if (igual) return;
        var sel = Lista.Sel.Take(2000).Select(i => Fuente[i]).Where(x => x != null).Select(x => x!.Value.RutaCompleta).ToHashSet(); var foco = Fuente[Lista.Foco]?.RutaCompleta;
        if (rel) Fuente.PonerLocal(filas); else Fuente.PonerRemoto(_ultimaConsulta, _op, orden, p);
        if (entero && q.Simple) _base = p.Filas; Lista.Restaurar(sel, foco); Tras(p.Total);
    }

    async Task BuscarContenido()
    {
        int t = _turno; _especial = true; var q = Consulta.Traducir(Caja.Text); var texto = q.Contenido!; _tarea = new(); var ct = _tarea.Token; const int Tope = 50_000;
        Fuente.PonerLocal([]); Fuente.Fragmentos = new(StringComparer.OrdinalIgnoreCase); Lista.Arriba(false); Lista.Fragmento = texto; Fundir(Vacio, false);
        var p = await _canal.Buscar(("file: size:<24mb " + Componer(q)).Trim(), 0, Orden.ModificadoDesc, 0, Tope);
        if (p == null || t != _turno) return;
        var cand = p.Filas.Where(f => Rastro.Core.Contenido.Legible(f)).ToArray(); var nuevos = new System.Collections.Concurrent.ConcurrentQueue<Hallazgo>(); var todos = new List<Archivo>(); int vistos = 0;
        var nota = p.Total > Tope ? $" (los {Formato.Numero(Tope)} más recientes)" : "";
        void Volcar(bool fin)
        {
            bool hay = false; while (todos.Count < 5000 && nuevos.TryDequeue(out var h)) { todos.Add(h.Archivo); Fuente.Fragmentos![h.Archivo.RutaCompleta] = h.Fragmento; hay = true; }
            if (hay) { var fr = Fuente.Fragmentos; Fuente.PonerLocal(todos.ToArray()); Fuente.Fragmentos = fr; }
            Estado.Text = fin ? $"{(todos.Count == 1 ? "1 archivo contiene" : Formato.Numero(todos.Count) + " archivos contienen")} «{texto}» · revisados {Formato.Numero(vistos)}{nota}" : $"{Formato.Numero(todos.Count)} encontrados · revisando {Formato.Numero(vistos)} de {Formato.Numero(cand.Length)}{nota}";
        }
        var tic = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; tic.Tick += (_, _) => { if (t == _turno) Volcar(false); }; tic.Start();
        try { await Rastro.Core.Contenido.Buscar(cand, texto, nuevos.Enqueue, () => Interlocked.Increment(ref vistos), ct); } catch (OperationCanceledException) { } finally { tic.Stop(); }
        if (t != _turno) return; Volcar(true);
        if (todos.Count == 0) MostrarVacio("Ningún archivo contiene ese texto", $"He mirado dentro de {Formato.Numero(vistos)} archivos{nota}. Los PDF todavía no se leen por dentro.", null, null);
    }

    static readonly string[] NoPersonal = [@":\Windows\", @"\Program Files", @"\ProgramData\", @"\AppData\", @"\node_modules\", @"\$Recycle.Bin\", @"\.git\", @"\steamapps\", @"\System Volume Information"];
    public async Task BuscarDuplicados()
    {
        int t = ++_turno; _espera.Stop(); _tarea?.Cancel(); _tarea = new(); var ct = _tarea.Token; _especial = true;
        var q = Consulta.Traducir(Caja.Text); Estado.Text = "Buscando archivos repetidos…"; Lista.Palabras = [];
        var p = await _canal.Buscar(("file: size:>100kb " + Componer(q)).Trim(), _op, Orden.TamanoDesc, 0, 1_000_000); if (p == null || t != _turno) return;
        var cand = await Task.Run(() => p.Filas.Where(f => !NoPersonal.Any(n => (f.Carpeta + "\\").Contains(n, StringComparison.OrdinalIgnoreCase))).ToArray()); if (t != _turno) return;
        Fuente.PonerLocal([]); Lista.Arriba(false); MostrarVacio("Buscando archivos repetidos", "Comparo el contenido, no solo el nombre. Quedan fuera los archivos de Windows, de programas y los de menos de 100 KB.", "Cancelar", () => _ = Buscar());
        try
        {
            var g = await Duplicados.Buscar(cand, new Progress<(int hechos, int total)>(x => { if (t == _turno && _especial) Estado.Text = $"Comparando… {Formato.Numero(x.hechos)} de {Formato.Numero(x.total)}"; }), ct); if (t != _turno) return;
            if (g.Count == 0) { MostrarVacio("No hay archivos repetidos", "Todos los archivos de esta búsqueda son distintos.", null, null); PintarEstado(); return; }
            Fundir(Vacio, false); Fuente.PonerLocal(g.SelectMany(x => x).ToArray(), g.SelectMany((x, i) => Enumerable.Repeat(i, x.Length)).ToArray()); Lista.Arriba(false); Lista.Aparecer(); PintarEstado();
        }
        catch (OperationCanceledException) { }
    }
    void MarcarCopias() => Lista.MarcarSolo(Enumerable.Range(1, Math.Max(0, Fuente.Total - 1)).Where(i => Fuente.Grupos![i] == Fuente.Grupos[i - 1]));

    void PintarEstado()
    {
        Acciones.Children.Clear(); int n = Lista.Sel.Count; string s;
        if (Fuente.Grupos is { } g && g.Length > 0)
        {
            long libre = 0; for (int i = 1; i < g.Length; i++) if (g[i] == g[i - 1]) libre += Fuente[i]!.Value.Tamano;
            s = $"{Formato.Numero(g[^1] + 1)} grupos repetidos · {Formato.Tamano(libre)} recuperables";
            Accion("Marcar copias", MarcarCopias); if (n > 0) Accion("Enviar a la papelera…", () => _ = Borrar());
        }
        else if (_especial && Fuente.Fragmentos != null) return;
        else s = Fuente.Total == 1 ? "1 resultado" : Formato.Numero(Fuente.Total) + " resultados";
        if (n > 1) { long tot = 0; bool todo = true; foreach (var i in Lista.Sel) if (Fuente[i] is { } f) tot += Math.Max(0, f.Tamano); else { todo = false; break; } s += $" · {Formato.Numero(n)} seleccionados" + (todo ? ", " + Formato.Tamano(tot) : ""); }
        if (_op != 0) s += " · " + string.Join(", ", new[] { (Opciones.Mayusculas, "mayúsculas exactas"), (Opciones.PalabraCompleta, "palabra completa"), (Opciones.Ruta, "en toda la ruta"), (Opciones.Regex, "expresión regular") }.Where(x => (_op & x.Item1) != 0).Select(x => x.Item2));
        Estado.Text = s;
        if (n == 1 && Fuente.Grupos == null) { var t = new TextBlock { Text = "Intro abrir   ·   Ctrl+Intro su carpeta   ·   clic derecho más", FontSize = 11.5 }; t.SetResourceReference(TextBlock.ForegroundProperty, "Apagado"); if (ActualWidth > 720) Acciones.Children.Add(t); }
        void Accion(string t, Action a) { var b = new Button { Style = (Style)FindResource("Boton"), Content = t, Height = 26 }; b.SetResourceReference(ForegroundProperty, "Acento"); b.Click += (_, _) => a(); Acciones.Children.Add(b); }
    }
    public void Avisar(string t) { AvisoTexto.Text = t; Fundir(Aviso, true); _avisoT.Stop(); _avisoT.Start(); }

    // ---------- lateral y favoritas ----------
    Favorita? Actual => _aj.Favoritas.FirstOrDefault(f => f.Texto == Caja.Text.Trim() && f.Categoria == _cat);
    void PintarEstrella() { bool si = Actual != null; BFavorita.Content = si ? "\uE735" : "\uE734"; BFavorita.SetResourceReference(ForegroundProperty, si ? "Acento" : "Tenue"); }
    void AlternarFavorita()
    {
        var t = Caja.Text.Trim(); if (Actual is { } f) { _aj.Favoritas.Remove(f); Avisar("Búsqueda quitada de guardadas"); }
        else if (t.Length == 0 && _cat == Categoria.Todo) { Avisar("Escribe algo o elige una categoría para poder guardarla"); return; }
        else { var c = Cats.First(x => x.c == _cat).n; _aj.Favoritas.Add(new(t.Length == 0 ? c : _cat == Categoria.Todo ? t : $"{t} · {c}", t, _cat)); Avisar("Búsqueda guardada. La tienes en el panel de la izquierda (Ctrl+B)"); }
        _aj.Guardar(); PintarEstrella(); PintarLateral();
    }
    void PintarLateral()
    {
        LateralPila.Children.Clear();
        void Titulo(string t) => LateralPila.Children.Add(new TextBlock { Text = t, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Apagado"), Margin = new(9, LateralPila.Children.Count == 0 ? 2 : 16, 0, 5) });
        void Fila(string icono, string t, Action a, Action? quitar = null)
        {
            var d = new DockPanel(); var i = new TextBlock { Text = icono, FontFamily = (FontFamily)FindResource("Iconos"), FontSize = 13, Width = 25, VerticalAlignment = VerticalAlignment.Center }; i.SetResourceReference(ForegroundProperty, "Tenue"); d.Children.Add(i);
            d.Children.Add(new TextBlock { Text = t, TextTrimming = TextTrimming.CharacterEllipsis });
            var b = new Button { Style = (Style)FindResource("BotonLateral"), Content = d, ToolTip = t.Length > 22 ? t : null }; b.Click += (_, _) => { a(); Caja.Focus(); };
            if (quitar != null) { var m = new ContextMenu(); m.Items.Add(Op("\uE74D", "Quitar de la lista", null, () => { quitar(); _aj.Guardar(); PintarLateral(); PintarEstrella(); })); b.ContextMenu = m; } LateralPila.Children.Add(b);
        }
        if (_aj.Favoritas.Count > 0) { Titulo("Guardadas"); foreach (var f in _aj.Favoritas.ToArray()) Fila("\uE735", f.Nombre, () => Poner(f.Texto, f.Categoria), () => _aj.Favoritas.Remove(f)); }
        Titulo("Lugares"); foreach (var (n, i) in new[] { ("Descargas", "\uE896"), ("Escritorio", "\uE7F4"), ("Documentos", "\uE8A5"), ("Imágenes", "\uEB9F") }) Fila(i, n, () => Poner($"en:{n.ToLowerInvariant()} ", Categoria.Todo));
        Titulo("Discos"); foreach (var d in Motor.Discos()) { var l = d.Name[..2]; Fila("\uEDA2", "Disco " + l, () => Poner($"en:{l} ", Categoria.Todo)); }
        if (_aj.Historial.Count > 0) { Titulo("Recientes"); foreach (var h in _aj.Historial.Take(8)) Fila("\uE81C", h, () => Poner(h, Categoria.Todo), () => _aj.Historial.Remove(h)); }
    }
    public void Poner(string t, Categoria c, Orden? o = null)
    {
        if (o != null) { _aj.Orden = o.Value; _aj.Relevancia = false; }
        _cat = c; MoverRaya(); if (Caja.Text == t) _ = Buscar(); else Caja.Text = t; Caja.CaretIndex = t.Length; Caja.Focus();
    }

    // ---------- menús ----------
    static MenuItem Op(string icono, string t, string? atajo, Action a, bool marcado = false) { var m = new MenuItem { Header = t, Icon = icono, InputGestureText = atajo ?? "", IsChecked = marcado }; m.Click += (_, _) => a(); return m; }
    static MenuItem Sub(string icono, string t, params object[] hijos) { var m = new MenuItem { Header = t, Icon = icono }; foreach (var h in hijos) m.Items.Add(h); return m; }
    static void Desplegar(FrameworkElement b, ContextMenu m) { m.PlacementTarget = b; m.Placement = PlacementMode.Bottom; m.HorizontalOffset = -14; m.VerticalOffset = -4; m.IsOpen = true; }
    MenuItem Cabecera(string t) => new() { Header = t, Style = (Style)FindResource("Cabecera") };
    /// <summary>Sustituye el término de esa clase en la caja; pulsar otra vez el mismo lo quita.</summary>
    public void Termino(string clave, string? valor, bool enfocar = true)
    {
        bool Es(string t) => clave == "tamaño" ? Consulta.Plano(t).StartsWith("tam") && t.Contains(':') || t.StartsWith('>') || t.StartsWith('<') : t.StartsWith(clave + ":", StringComparison.OrdinalIgnoreCase);
        var partes = Consulta.Trocear(Caja.Text).ToList(); var nuevo = valor == null ? null : $"{clave}:{valor}"; bool estaba = nuevo != null && partes.Contains(nuevo);
        partes.RemoveAll(Es); if (nuevo != null && !estaba) partes.Add(nuevo); Caja.Text = string.Join(' ', partes); Caja.CaretIndex = Caja.Text.Length; if (enfocar) Caja.Focus();
    }
    // ---------- filtros: un panel de fichas, todo a un clic ----------
    public FrameworkElement PanelFiltros()
    {
        var pila = new StackPanel { Width = 328 };
        void Pintar()
        {
            pila.Children.Clear(); var partes = Consulta.Trocear(Caja.Text).ToList();
            void Grupo(string titulo, IEnumerable<(string texto, bool activo, Action al)> fichas)
            {
                var t = new TextBlock { Text = titulo, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new(4, pila.Children.Count == 0 ? 0 : 12, 0, 6) }; t.SetResourceReference(TextBlock.ForegroundProperty, "Apagado"); pila.Children.Add(t);
                var w = new WrapPanel();
                foreach (var (texto, activo, al) in fichas)
                {
                    var b = new ToggleButton { Style = (Style)FindResource("Ficha"), Content = texto, IsChecked = activo };
                    b.Click += (_, _) => { al(); Pintar(); }; w.Children.Add(b);
                }
                pila.Children.Add(w);
            }
            (string, bool, Action) Q(string c, string v, string n) => (n, partes.Contains($"{c}:{v}"), () => Termino(c, v, false));
            (string, bool, Action) O(Opciones o, string n) => (n, (_op & o) != 0, () => { _op ^= o; _ = Buscar(); });
            Grupo("Fecha", [Q("fecha", "hoy", "Hoy"), Q("fecha", "ayer", "Ayer"), Q("fecha", "semana", "7 días"), Q("fecha", "mes", "30 días"), Q("fecha", "año", "Un año")]);
            Grupo("Tamaño", [Q("tamaño", "<1mb", "< 1 MB"), Q("tamaño", ">10mb", "> 10 MB"), Q("tamaño", ">100mb", "> 100 MB"), Q("tamaño", ">1gb", "> 1 GB")]);
            Grupo("Lugar", [Q("en", "descargas", "Descargas"), Q("en", "escritorio", "Escritorio"), Q("en", "documentos", "Documentos"), .. Motor.Discos().Select(d => Q("en", d.Name[..2], d.Name[..2]))]);
            Grupo("Cómo buscar", [O(Opciones.Ruta, "También en la ruta"), O(Opciones.Mayusculas, "Mayúsculas exactas"), O(Opciones.PalabraCompleta, "Palabra completa"), O(Opciones.Regex, "Expresión regular")]);
            if (Filtrado)
            {
                var q = new Button { Style = (Style)FindResource("Boton"), Content = "Quitar filtros", HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) }; q.SetResourceReference(ForegroundProperty, "Acento");
                q.Click += (_, _) => { _op = 0; var t = string.Join(' ', Consulta.Trocear(Caja.Text).Where(x => !EsFiltro(x))); if (t == Caja.Text) _ = Buscar(); else Caja.Text = t; PintarFiltrado(); Pintar(); }; pila.Children.Add(q);
            }
        }
        Pintar();
        return Lamina(pila, 354);
    }
    static bool EsFiltro(string t) => t.StartsWith('>') || t.StartsWith('<') || new[] { "fecha:", "tamaño:", "tamano:", "en:" }.Any(p => t.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    bool Filtrado => _op != 0 || Consulta.Trocear(Caja.Text).Any(EsFiltro);
    void PintarFiltrado() { BFiltros.SetResourceReference(ForegroundProperty, Filtrado ? "Acento" : "Texto"); BFiltros.SetResourceReference(BackgroundProperty, Filtrado ? "Seleccion" : "Nada"); }
    void VerFiltros() => Flotar(BFiltros, PanelFiltros());
    void Flotar(FrameworkElement ancla, FrameworkElement panel)
    {
        var marco = new Border { Padding = new(14, 4, 14, 18), Child = new Grid() };
        var sombra = new Border { CornerRadius = new(12), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = .35 } };
        sombra.SetResourceReference(Border.BackgroundProperty, "Elevado"); ((Grid)marco.Child).Children.Add(sombra); ((Grid)marco.Child).Children.Add(panel);
        var p = new Popup { PlacementTarget = ancla, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade, Child = marco, HorizontalOffset = -((FrameworkElement)panel).Width / 2 };
        marco.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; p.IsOpen = false; Caja.Focus(); } };
        p.Opened += (_, _) => panel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); _flotante = p; p.IsOpen = true;
    }
    Popup? _flotante;

    static Border Lamina(UIElement hijo, double ancho)
    {
        var b = new Border { Child = hijo, Width = ancho, Padding = new(12), CornerRadius = new(14), BorderThickness = new(1) };
        b.SetResourceReference(Border.BackgroundProperty, "Elevado"); b.SetResourceReference(Border.BorderBrushProperty, "Borde"); b.SetResourceReference(TextElement.ForegroundProperty, "Texto"); return b;
    }
    static TextBlock Rotulo(string t, bool primero = false) { var x = new TextBlock { Text = t, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new(4, primero ? 0 : 10, 0, 6) }; x.SetResourceReference(TextBlock.ForegroundProperty, "Apagado"); return x; }
    /// <summary>Botón grande: icono arriba, nombre debajo.</summary>
    ToggleButton Losa(string icono, string t, Action a, bool activa = false, string? ayuda = null, string color = "Acento")
    {
        var i = new TextBlock { Text = icono, FontFamily = (FontFamily)FindResource("Iconos"), FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center }; i.SetResourceReference(TextBlock.ForegroundProperty, color);
        var n = new TextBlock { Text = t, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new(0, 7, 0, 0), LineHeight = 14 };
        var b = new ToggleButton { Style = (Style)FindResource("Losa"), Content = new StackPanel { Children = { i, n } }, IsChecked = activa, ToolTip = ayuda };
        System.Windows.Automation.AutomationProperties.SetName(b, t); b.Click += (_, _) => { if (_flotante != null) _flotante.IsOpen = false; a(); }; return b;
    }
    static UniformGrid Rejilla(int columnas, params UIElement[] hijos) { var g = new UniformGrid { Columns = columnas }; foreach (var h in hijos) g.Children.Add(h); return g; }

    public FrameworkElement PanelOrden()
    {
        ToggleButton O(string icono, string t, Orden o) => Losa(icono, t, () => { _aj.Orden = o; _aj.Relevancia = false; _aj.Guardar(); _ = Buscar(); }, !_aj.Relevancia && _aj.Orden == o);
        var p = new StackPanel();
        p.Children.Add(Rotulo("Ordenar por", true));
        p.Children.Add(Rejilla(3, Losa("\uE735", "Lo más probable", () => { _aj.Relevancia = true; _aj.Guardar(); _ = Buscar(); }, _aj.Relevancia), O("\uE823", "Más recientes", Orden.ModificadoDesc), O("\uE81C", "Más antiguos", Orden.Modificado),
            O("\uE74B", "Más grandes", Orden.TamanoDesc), O("\uE74A", "Más pequeños", Orden.Tamano), O("\uE8E5", "Los que más abres", Orden.UsosDesc),
            O("\uE8D2", "Nombre A–Z", Orden.Nombre), O("\uE8D2", "Nombre Z–A", Orden.NombreDesc), O("\uE8EC", "Por tipo", Orden.Extension)));
        return Lamina(p, 330);
    }
    public FrameworkElement PanelMas()
    {
        var p = new StackPanel();
        p.Children.Add(Rotulo("Cómo se ve", true));
        p.Children.Add(Rejilla(4, Losa("\uE8FD", "Lista", () => PonerVista(false), !_aj.Tabla && !_aj.Miniaturas), Losa("\uE80A", "Tabla", () => PonerVista(true), _aj.Tabla && !_aj.Miniaturas),
            Losa("\uF0E2", "Miniaturas", () => { if (!_aj.Miniaturas) AlternarMini(); }, _aj.Miniaturas), Losa("\uE8A1", "Vista previa", AlternarVista, _aj.Vista, "Ctrl+P")));
        p.Children.Add(Rotulo("Liberar espacio"));
        p.Children.Add(Rejilla(4, Losa("\uE8C8", "Archivos repetidos", () => _ = BuscarDuplicados()), Losa("\uE7C3", "Archivos gigantes", () => Poner("tipo:archivos", Categoria.Todo, Orden.TamanoDesc)),
            Losa("\uE8B7", "Carpetas pesadas", () => Poner("", Categoria.Carpetas, Orden.TamanoDesc)), Losa("\uE896", "Descargas viejas", () => Poner($"en:descargas fecha:<{DateTime.Today.AddMonths(-3):yyyy-MM-dd}", Categoria.Todo, Orden.TamanoDesc))));
        p.Children.Add(Rotulo("Buscar y sacar"));
        p.Children.Add(Rejilla(4, Losa("\uE823", "Cambiado hoy", () => Poner("fecha:hoy", Categoria.Todo, Orden.ModificadoDesc)), Losa("\uE721", "Dentro de archivos", DentroDe, false, "Ctrl+Mayús+F"),
            Losa("\uE838", "Carpetas vacías", () => Poner("empty:", Categoria.Todo)), Losa("\uEDE1", "Exportar a CSV", () => _ = Exportar(), false, "Ctrl+E")));
        p.Children.Add(Rotulo("Rastro"));
        var pie = Rejilla(4, Losa("\uE713", "Ajustes", VerAjustes, false, "Ctrl+,", "Tenue"), Losa("\uE897", "Trucos", VerTrucos, false, "F1", "Tenue"), Losa("\uE700", "Panel lateral", AlternarLateral, _aj.Lateral, "Ctrl+B", "Tenue"), Losa("\uE7E8", "Salir", Salir, false, null, "Peligro"));
        p.Children.Add(pie);
        if (_deshacer != null) p.Children.Add(Rejilla(4, Losa("\uE7A7", "Deshacer renombrado", Deshacer, false, "Ctrl+Z")));
        return Lamina(p, 388);
    }

    void PonerVista(bool tabla) { _aj.Tabla = tabla; if (_aj.Miniaturas) AlternarMini(); Lista.Refrescar(); Lista.Aparecer(); _aj.Guardar(); }
    public ContextMenu MenuMas()
    {
        var m = new ContextMenu();
        m.Items.Add(Cabecera("Vista"));
        m.Items.Add(Op("\uE8FD", "Cómoda", null, () => PonerVista(false), !_aj.Tabla && !_aj.Miniaturas)); m.Items.Add(Op("\uE80A", "Tabla con columnas", null, () => PonerVista(true), _aj.Tabla && !_aj.Miniaturas)); m.Items.Add(Op("\uF0E2", "Miniaturas", "Ctrl+M", AlternarMini, _aj.Miniaturas));
        m.Items.Add(Cabecera("Herramientas"));
        m.Items.Add(Sub("\uE74D", "Liberar espacio", Op("\uE8C8", "Archivos repetidos", null, () => _ = BuscarDuplicados()), Op("\uE74B", "Archivos más grandes", null, () => Poner("tipo:archivos", Categoria.Todo, Orden.TamanoDesc)), Op("\uE8B7", "Carpetas que más ocupan", null, () => Poner("", Categoria.Carpetas, Orden.TamanoDesc)), Op("\uE896", "Descargas de hace meses", null, () => Poner($"en:descargas fecha:<{DateTime.Today.AddMonths(-3):yyyy-MM-dd}", Categoria.Todo, Orden.TamanoDesc)), Op("\uE838", "Carpetas vacías", null, () => Poner("empty:", Categoria.Todo))));
        m.Items.Add(Op("\uE8A5", "Buscar dentro de archivos", "Ctrl+Mayús+F", DentroDe));
        m.Items.Add(Op("\uEDE1", "Exportar a CSV…", "Ctrl+E", () => _ = Exportar())); if (_deshacer != null) m.Items.Add(Op("\uE7A7", "Deshacer el renombrado", "Ctrl+Z", Deshacer));
        m.Items.Add(new Separator()); m.Items.Add(Op("\uE897", "Trucos de búsqueda", "F1", VerTrucos)); m.Items.Add(Op("\uE713", "Ajustes", "Ctrl+,", VerAjustes)); m.Items.Add(Op("\uE7E8", "Salir de Rastro", null, Salir)); return m;
    }
    void MenuBandeja() { var m = new ContextMenu { Placement = PlacementMode.MousePoint }; m.Items.Add(Op("\uE721", "Buscar", _aj.Atajo, () => Mostrar(""))); m.Items.Add(Op("\uE713", "Ajustes", null, () => { Mostrar(""); VerAjustes(); })); m.Items.Add(new Separator()); m.Items.Add(Op("\uE7E8", "Salir", null, Salir)); Nativo.SetForegroundWindow(_h); m.IsOpen = true; }

    public ContextMenu ConstruirMenuArchivo(List<Archivo> l, Point p)
    {
        var m = new ContextMenu(); bool uno = l.Count == 1; var f = l[0]; var rutas = l.Select(x => x.RutaCompleta).ToArray(); bool todoCarpetas = l.All(x => x.EsCarpeta);
        m.Items.Add(Cabecera(uno ? f.Nombre : $"{Formato.Numero(l.Count)} elementos"));
        var losas = new UniformGrid { Columns = 4, Width = 320 };
        var c = f.EsCarpeta ? f.RutaCompleta : f.Carpeta;
        void Rapida(string icono, string t, string atajo, Action a, string color = "Acento")
        {
            var b = Losa(icono, t, () => { m.IsOpen = false; a(); }, false, atajo, color); b.Margin = new(2); losas.Children.Add(b);
        }
        Rapida("\uE8E5", "Abrir", "Intro", () => _ = AbrirSel()); Rapida("\uE838", "Su carpeta", "Ctrl+Intro", () => AbrirUbicacion(l)); Rapida("\uE8C8", "Copiar", "Ctrl+C", () => Copiar(l)); Rapida("\uE71B", "Copiar ruta", "Ctrl+Mayús+C", () => CopiarTexto(rutas));
        Rapida("\uE8AC", "Renombrar", "F2", () => _ = RenombrarSel()); Rapida("\uE756", "Terminal", "", () => Nativo.Terminal(c.EndsWith(':') ? c + "\\" : c)); Rapida("\uE946", "Propiedades", "Alt+Intro", () => Nativo.Propiedades(_h, rutas[0])); Rapida("\uE74D", "Papelera", "Supr", () => _ = Borrar(), "Peligro");
        m.Items.Add(new MenuItem { Header = losas, Style = (Style)FindResource("FilaRapida") }); m.Items.Add(new Separator());
        if (uno && f.EsCarpeta) m.Items.Add(Op("\uE721", "Buscar aquí dentro", null, () => Poner($"en:\"{f.RutaCompleta}\" ", Categoria.Todo)));
        else if (uno && f.Extension is "exe" or "bat" or "cmd" or "msi" or "lnk") m.Items.Add(Op("\uE7EF", "Abrir como administrador", null, () => { if (Nativo.Abrir(rutas[0], "runas") is { } e) Avisar(e); }));
        if (uno) m.Items.Add(Sub("\uE712", "Más", [Op("\uE8C8", "Copiar nombre", null, () => CopiarTexto([f.Nombre])), .. f.EsCarpeta ? Array.Empty<object>() : [Op("\uE943", "Copiar huella SHA-256", null, () => _ = Huella(f)), Op("\uE721", "Otros con la misma extensión", null, () => Poner("tipo:" + f.Extension, Categoria.Todo))]]));
        m.Items.Add(Op("\uE8A9", "Menú de Windows…", "Mayús+F10", () => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { var s = Lista.PointToScreen(p); Nativo.MenuWindows(_h, rutas, (int)s.X, (int)s.Y); }))); return m;
    }
    async Task MenuArchivo(Point p)
    {
        var l = await Seleccion(); if (l.Count == 0) return;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { var s = Lista.PointToScreen(p); Nativo.MenuWindows(_h, l.Select(x => x.RutaCompleta).ToArray(), (int)s.X, (int)s.Y); return; }
        var m = ConstruirMenuArchivo(l, p); m.PlacementTarget = Lista; m.Placement = PlacementMode.RelativePoint; m.HorizontalOffset = p.X - 14; m.VerticalOffset = p.Y - 4; m.IsOpen = true;
    }

    // ---------- acciones ----------
    public async Task<List<Archivo>> Seleccion() => Lista.Sel.Count == 0 ? [] : (await Fuente.Traer(Lista.Sel.Order().ToArray())).ToList();
    async Task AbrirSel()
    {
        var l = await Seleccion(); if (l.Count == 0) return; if (l.Count > 10) { Avisar($"Son {Formato.Numero(l.Count)} archivos. Elige 10 o menos para abrirlos a la vez."); return; }
        _aj.Recordar(Caja.Text); foreach (var f in l) { var r = f.RutaCompleta; if (r.EndsWith(':')) r += "\\"; if (Nativo.Abrir(r) is { } e) Avisar(e); else _ = Task.Run(() => _motor.ContarUso(r)); }
    }
    void AbrirUbicacion(List<Archivo> l) { _aj.Recordar(Caja.Text); Nativo.AbrirUbicacion(l.Take(50).Select(x => x.RutaCompleta.EndsWith(':') ? x.RutaCompleta + "\\" : x.RutaCompleta).ToArray()); }
    void Copiar(List<Archivo> l) { var c = new StringCollection(); foreach (var f in l) c.Add(f.RutaCompleta); try { Clipboard.SetFileDropList(c); Avisar(l.Count == 1 ? "Copiado. Pégalo en cualquier carpeta" : $"{Formato.Numero(l.Count)} elementos copiados"); } catch { Avisar("Otro programa tiene ocupado el portapapeles. Inténtalo otra vez"); } }
    void CopiarTexto(string[] t) { try { Clipboard.SetText(string.Join("\r\n", t)); Avisar(t.Length == 1 ? "Copiado: " + t[0] : $"{t.Length} rutas copiadas"); } catch { Avisar("Otro programa tiene ocupado el portapapeles. Inténtalo otra vez"); } }
    async Task Huella(Archivo f) { Avisar("Calculando la huella…"); var h = await Task.Run(() => Disco.SoloEnNube(f.RutaCompleta) ? null : Duplicados.Completa(f.RutaCompleta, default)); if (h == null) Avisar("No se puede leer ese archivo"); else CopiarTexto([h]); }
    async Task Borrar()
    {
        var l = await Seleccion(); if (l.Count == 0) return;
        if (Fuente.Grupos is { } g && Lista.Sel.GroupBy(i => g[i]).Any(x => x.Count() == g.Count(k => k == x.Key))) { Avisar("En algún grupo has marcado todas las copias y perderías el archivo. Deja al menos una sin marcar."); return; }
        if (l.Any(x => x.Carpeta.Length == 0)) { Avisar("Un disco entero no se puede enviar a la papelera"); return; }
        long tam = l.Sum(x => Math.Max(0, x.Tamano));
        if (!Dialogo.Confirmar(this, l.Count == 1 ? $"¿Enviar «{l[0].Nombre}» a la papelera?" : $"¿Enviar {Formato.Numero(l.Count)} elementos a la papelera?", $"{(l.Count == 1 ? l[0].Carpeta : string.Join("\n", l.Take(5).Select(x => x.Nombre)) + (l.Count > 5 ? $"\ny {Formato.Numero(l.Count - 5)} más" : ""))}\n\n{Formato.Tamano(tam)}. Podrás recuperarlos desde la papelera.", "Enviar a la papelera")) return;
        bool ok = Nativo.Papelera(_h, l.Select(x => x.RutaCompleta)); Avisar(ok ? "Enviado a la papelera" : "No se han podido enviar todos a la papelera"); _base = null;
        if (Fuente.Grupos is { } gr && Fuente.Local is { } lo)
        {
            var quedan = Enumerable.Range(0, lo.Length).Where(i => File.Exists(lo[i].RutaCompleta)).GroupBy(i => gr[i]).Where(x => x.Count() > 1).ToArray();
            Fuente.PonerLocal(quedan.SelectMany(x => x.Select(i => lo[i])).ToArray(), quedan.SelectMany((x, i) => Enumerable.Repeat(i, x.Count())).ToArray()); Lista.Arriba(false); PintarEstado();
        }
        else { await Task.Delay(250); if (!_especial) await Refrescar(); }
    }
    async Task RenombrarSel()
    {
        var l = await Seleccion(); if (l.Count == 0) return; if (l.Count > 5000) { Avisar("Renombra como mucho 5.000 a la vez"); return; }
        var plan = Dialogo.Renombrar(this, l); if (plan == null) return;
        try { await Task.Run(() => Rastro.Core.Renombrar.Aplicar(plan)); var h = plan.Where(c => c.Origen != c.Destino).ToList(); _deshacer = h.Select(c => new Cambio(c.Destino, c.Origen, null)).ToList(); Avisar(h.Count == 1 ? "Renombrado. Ctrl+Z para deshacer" : $"{h.Count} renombrados. Ctrl+Z para deshacer"); }
        catch (Exception e) { Avisar("No se ha cambiado nada: " + e.Message); }
        _base = null; await Task.Delay(250); await Refrescar();
    }
    async void Deshacer() { if (_deshacer is not { } d) return; _deshacer = null; try { await Task.Run(() => Rastro.Core.Renombrar.Aplicar(d)); Avisar("Nombres restaurados"); } catch (Exception e) { Avisar("No se ha podido deshacer: " + e.Message); } _base = null; await Task.Delay(250); await Refrescar(); }
    async Task Exportar()
    {
        if (Fuente.Total == 0) return; var d = new Microsoft.Win32.SaveFileDialog { FileName = "resultados.csv", Filter = "CSV|*.csv" }; if (d.ShowDialog(this) != true) return;
        int n = Math.Min(Fuente.Total, 1_000_000); Avisar("Exportando…"); var l = Fuente.Local ?? (await _canalPag.Buscar(_ultimaConsulta, _op, OrdenMotor, 0, n))?.Filas; if (l == null) return;
        try { await Task.Run(() => EscribirCsv(d.FileName, l)); Avisar($"{Formato.Numero(l.Length)} filas guardadas en {Path.GetFileName(d.FileName)}"); } catch (Exception e) { Avisar("No se ha podido guardar: " + e.Message); }
    }
    public static void EscribirCsv(string ruta, Archivo[] l) { using var w = new StreamWriter(ruta, false, new UTF8Encoding(true)); w.WriteLine("Nombre;Carpeta;Bytes;Modificado"); foreach (var f in l) w.WriteLine($"\"{f.Nombre}\";\"{f.Carpeta}\";{(f.Tamano < 0 ? "" : f.Tamano)};{f.Fecha:yyyy-MM-dd HH:mm:ss}"); }
    void DentroDe() { var t = Caja.Text.TrimEnd(); if (!t.Contains("contiene:")) Caja.Text = (t + " contiene:\"\"").TrimStart(); Caja.Focus(); Caja.CaretIndex = Caja.Text.Length - 1; }
    void VerAjustes() { Dialogo.Ajustes(this, _aj, CambiarTema, PonerAtajo, () => { _motor.Reindexar(); _ = EsperarMotor(); }); PintarLateral(); }
    void VerTrucos() => Dialogo.Trucos(this);

    // ---------- vista previa ----------
    int _vistaTurno;
    public async Task PintarVista()
    {
        int t = ++_vistaTurno; if (!_aj.Vista) return; var x = Fuente[Lista.Foco]; VistaPila.Children.Clear();
        TextBlock L(string s, string color, double tam = 12.5, bool negrita = false) { var b = new TextBlock { Text = s, FontSize = tam, TextWrapping = TextWrapping.Wrap, FontWeight = negrita ? FontWeights.SemiBold : FontWeights.Normal, Margin = new(0, 0, 0, 5) }; b.SetResourceReference(ForegroundProperty, color); DockPanel.SetDock(b, Dock.Top); return b; }
        if (x is not { } f) { VistaPila.Children.Add(L("Selecciona un archivo para verlo aquí", "Apagado")); return; }
        var ruta = f.RutaCompleta; if (ruta.EndsWith(':')) ruta += "\\"; var caja = new Grid { Height = 190, Margin = new(0, 0, 0, 14) }; DockPanel.SetDock(caja, Dock.Top);
        var im = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Source = _img.Icono(f) }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); caja.Children.Add(im); VistaPila.Children.Add(caja);
        VistaPila.Children.Add(L(f.Nombre, "Texto", 14.5, true)); VistaPila.Children.Add(L(f.Carpeta, "Tenue")); VistaPila.Children.Add(L(string.Join("  ·  ", new[] { Formato.Tamano(f.Tamano), Formato.Fecha(f.Fecha) }.Where(s => s.Length > 0)), "Tenue"));
        var (mini, texto, nube) = await Task.Run(() => { bool n = Disco.SoloEnNube(ruta); return (Nativo.Miniatura(ruta, 512, n), n ? null : LeerTexto(f), n && Path.Exists(ruta)); });
        if (t != _vistaTurno) return; if (nube) VistaPila.Children.Add(L("Solo está en la nube; no se descarga para la vista previa.", "Apagado", 12));
        if (texto != null)
        {
            caja.Height = 40; im.HorizontalAlignment = HorizontalAlignment.Left;
            var c = new TextBox { Text = texto, IsReadOnly = true, FontFamily = new("Cascadia Mono, Consolas"), FontSize = 11.5, Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0), Margin = new(0, 8, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap }; c.SetResourceReference(ForegroundProperty, "Texto"); VistaPila.Children.Add(c); c.BeginAnimation(OpacityProperty, A(0, 1, 140));
        }
        else { if (mini != null) { im.Source = mini; im.BeginAnimation(OpacityProperty, A(.2, 1, 160)); } VistaPila.Children.Add(new Border()); }
    }
    static readonly HashSet<string> Textos = new("txt md log csv json xml yml yaml ini cfg conf cs js mjs cjs ts tsx jsx py rs go java kt c cpp h hpp php rb swift html css scss sql sh ps1 bat cmd toml xaml vue svelte env gitignore srt reg inf".Split(' '));
    static string? LeerTexto(Archivo f)
    {
        if (f.EsCarpeta || !Textos.Contains(f.Extension)) return null;
        try { using var h = File.OpenHandle(f.RutaCompleta, share: FileShare.ReadWrite | FileShare.Delete); var b = new byte[24 * 1024]; int n = RandomAccess.Read(h, b, 0); if (n == b.Length) while (n > 0 && b[n - 1] != 10) n--; return n == 0 ? null : Rastro.Core.Contenido.Descodificar(b.AsSpan(0, n)); } catch { return null; }
    }

    // ---------- teclado ----------
    void Teclas(object s, KeyEventArgs e) { var k = e.Key == Key.System ? e.SystemKey : e.Key; if (Pulsar(k, Keyboard.Modifiers, Keyboard.FocusedElement == Caja)) e.Handled = true; }
    public bool Pulsar(Key k, ModifierKeys m, bool enCaja)
    {
        const ModifierKeys C = ModifierKeys.Control, S = ModifierKeys.Shift, Al = ModifierKeys.Alt; bool enLista = Lista.IsKeyboardFocused || enCaja;
        if (m == C) switch (k)
            {
                case Key.F or Key.L: Caja.Focus(); Caja.SelectAll(); return true; case Key.B: AlternarLateral(); return true; case Key.P: AlternarVista(); return true; case Key.M: AlternarMini(); return true;
                case Key.D: AlternarFavorita(); return true; case Key.E: _ = Exportar(); return true; case Key.OemComma: VerAjustes(); return true; case Key.Enter: _ = Con(AbrirUbicacion); return true;
                case >= Key.D1 and <= Key.D9: PonerCategoria((Categoria)(k - Key.D1)); return true;
                case Key.C when !enCaja || Caja.SelectionLength == 0: _ = Con(Copiar); return true; case Key.A when !enCaja: Lista.MarcarTodo(); return true; case Key.Z when !enCaja && _deshacer != null: Deshacer(); return true;
            }
        if (m == (C | S)) { if (k == Key.C) { _ = Con(l => CopiarTexto(l.Select(x => x.RutaCompleta).ToArray())); return true; } if (k == Key.F) { DentroDe(); return true; } }
        if (m == Al && k == Key.F4) { Close(); return true; }
        if (m == Al && k == Key.Enter) { _ = Con(l => Nativo.Propiedades(_h, l[0].RutaCompleta)); return true; }
        if (k == Key.F1) { VerTrucos(); return true; } if (k == Key.F2) { _ = RenombrarSel(); return true; } if (k == Key.F5) { _base = null; _memoria.Clear(); _turnoMemoria.Clear(); _filasMemoria = 0; _ = Buscar(); return true; }
        if (k == Key.Escape) { if (Caja.Text.Length > 0) { _aj.Recordar(Caja.Text); Caja.Clear(); Caja.Focus(); } else if (!_prueba) Close(); return true; }
        if (!enLista) return false;
        if (k == Key.Enter && m == 0) { _ = AbrirSel(); return true; } if (k == Key.Delete && m == 0 && !enCaja) { _ = Borrar(); return true; }
        if (k == Key.Apps || k == Key.F10 && m == S) { _ = MenuArchivo(Lista.PuntoFoco()); return true; }
        if (enCaja && k is Key.Home or Key.End or Key.Left or Key.Right && enCaja) return false;
        if (m is 0 or S && Lista.Tecla(k, m)) return true;
        // Escribir con la lista enfocada vuelve a la caja; la propia tecla entra en ella.
        if (!enCaja && m is 0 or S && !enCaja && (k is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or Key.Back)) { Caja.Focus(); Caja.CaretIndex = Caja.Text.Length; }
        return false;
    }
    async Task Con(Action<List<Archivo>> a) { var l = await Seleccion(); if (l.Count > 0) a(l); }
}
