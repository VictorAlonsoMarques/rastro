using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using Rastro.Core;
namespace Rastro;

/// <summary>Cuadros pequeños con el mismo aspecto que la ventana principal.</summary>
public sealed class Dialogo : Window
{
    public readonly StackPanel Pila = new() { Margin = new(24, 20, 24, 20) }; readonly StackPanel _pie = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
    public Dialogo(Window? due, string titulo, double ancho)
    {
        if (due is { IsVisible: true }) Owner = due; Title = titulo; Width = ancho; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = Owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen; ShowInTaskbar = false; UseLayoutRounding = true; FontSize = 13; FontFamily = new("Segoe UI Variable Text, Segoe UI"); MaxHeight = SystemParameters.WorkArea.Height * .92;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, GlassFrameThickness = new(-1), ResizeBorderThickness = new(0), UseAeroCaptionButtons = false }); SetResourceReference(BackgroundProperty, "Elevado"); SetResourceReference(ForegroundProperty, "Texto");
        Content = Pila; Pila.Children.Add(Texto(titulo, "Texto", 17, true));
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape || e.Key == Key.System && e.SystemKey == Key.F4) { e.Handled = true; Close(); } };
        SourceInitialized += (_, _) => { var h = new WindowInteropHelper(this).Handle; Nativo.Aspecto(h, Tema.Oscuro); Nativo.SinBotonesDeWindows(h); };
        if (ListaRapida.Animar) Loaded += (_, _) => { var t = new TranslateTransform(); Pila.RenderTransform = t; var c = new CubicEase { EasingMode = EasingMode.EaseOut }; t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = c }); Pila.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))); };
    }
    static object R(string n) => Application.Current.FindResource(n);
    public static TextBlock Texto(string s, string color, double tam = 13, bool negrita = false) { var t = new TextBlock { Text = s, FontSize = tam, TextWrapping = TextWrapping.Wrap, FontWeight = negrita ? FontWeights.SemiBold : FontWeights.Normal, Margin = new(0, 0, 0, 8), LineHeight = tam * 1.5 }; t.SetResourceReference(TextBlock.ForegroundProperty, color); return t; }
    Button Pie(string t, bool principal, Action a) { if (_pie.Parent == null) Pila.Children.Add(_pie); var b = new Button { Content = t, Style = (Style)R(principal ? "Principal" : "Boton"), Margin = new(8, 0, 0, 0) }; b.Click += (_, _) => a(); _pie.Children.Add(b); return b; }
    TextBox Campo(string etiqueta, string valor) { Pila.Children.Add(Texto(etiqueta, "Tenue", 12)); var c = new TextBox { Text = valor, Style = (Style)R("CampoTexto"), Margin = new(0, -3, 0, 10) }; System.Windows.Automation.AutomationProperties.SetName(c, etiqueta); Pila.Children.Add(c); return c; }

    public static bool Confirmar(Window w, string titulo, string texto, string si)
    {
        var d = new Dialogo(w, titulo, 430); bool ok = false; d.Pila.Children.Add(Texto(texto, "Tenue"));
        d.Pie("Cancelar", false, d.Close); var b = d.Pie(si, true, () => { ok = true; d.Close(); }); b.IsDefault = true; d.Loaded += (_, _) => b.Focus(); d.ShowDialog(); return ok;
    }

    public static List<Cambio>? Renombrar(Window w, List<Archivo> l) { var d = CrearRenombrar(w, l, out var res); d.ShowDialog(); return res(); }
    public static Dialogo CrearRenombrar(Window? w, List<Archivo> l, out Func<List<Cambio>?> resultado)
    {
        bool uno = l.Count == 1; var d = new Dialogo(w, uno ? "Renombrar" : $"Renombrar {l.Count} archivos", uno ? 460 : 620); List<Cambio>? plan = null, fin = null; Button ok = null!;
        var error = Texto("", "Peligro", 12); var muestra = new StackPanel(); TextBox a, b, c = null!, n = null!;
        if (uno) { a = d.Campo("Nombre nuevo", l[0].Nombre); b = a; }
        else
        {
            a = d.Campo("Nombre nuevo", "{nombre}"); var ayuda = new WrapPanel { Margin = new(0, -4, 0, 8) };
            foreach (var (t, q) in new[] { ("{nombre}", "nombre actual"), ("{nn}", "número 01, 02…"), ("{fecha}", "fecha del archivo") }) { var x = new Button { Style = (Style)R("Boton"), Height = 26, Content = $"{t}  {q}", FontSize = 12 }; x.Click += (_, _) => { int i = a.CaretIndex; a.Text = a.Text.Insert(i, t); a.CaretIndex = i + t.Length; a.Focus(); }; ayuda.Children.Add(x); }
            d.Pila.Children.Add(ayuda); b = d.Campo("Buscar en el nombre", ""); c = d.Campo("Cambiarlo por", ""); n = d.Campo("Empezar a numerar en", "1");
            d.Pila.Children.Add(Texto("Así quedarán", "Tenue", 12)); d.Pila.Children.Add(new ScrollViewer { MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = muestra });
        }
        d.Pila.Children.Add(error); d.Pie("Cancelar", false, d.Close); ok = d.Pie("Renombrar", true, () => { fin = plan; d.Close(); }); ok.IsDefault = true;
        void Pintar()
        {
            if (uno) { var f = l[0]; var nuevo = a.Text.Trim(); var destino = System.IO.Path.Combine(f.Carpeta, nuevo.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ? "x" : nuevo); bool mismo = destino.Equals(f.RutaCompleta, StringComparison.OrdinalIgnoreCase); plan = [new(f.RutaCompleta, destino, nuevo.Length == 0 ? "Escribe un nombre" : nuevo.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ? "Un nombre no puede llevar \\ / : * ? \" < > |" : !mismo && System.IO.Path.Exists(destino) ? "Ya hay un archivo con ese nombre" : null)]; }
            else
            {
                plan = Core.Renombrar.Planear(l, a.Text, b.Text, c.Text, int.TryParse(n.Text, out var k) ? k : 1); muestra.Children.Clear();
                foreach (var x in plan.Where(x => x.Problema != null).Concat(plan.Where(x => x.Problema == null)).Take(40)) { var t = Texto(System.IO.Path.GetFileName(x.Origen) + "  →  " + System.IO.Path.GetFileName(x.Destino) + (x.Problema != null ? "   " + x.Problema : ""), x.Problema != null ? "Peligro" : "Texto", 12.5); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new(0, 0, 0, 2); muestra.Children.Add(t); }
            }
            int mal = plan.Count(x => x.Problema != null); error.Text = mal == 0 ? "" : uno ? plan[0].Problema! : $"{mal} con problemas. Cambia el nombre para seguir."; error.Visibility = mal == 0 ? Visibility.Collapsed : Visibility.Visible; ok.IsEnabled = mal == 0 && plan.Any(x => x.Origen != x.Destino);
        }
        foreach (var x in new[] { a, b, c, n }.Where(x => x != null).Distinct()) x.TextChanged += (_, _) => Pintar(); Pintar();
        d.Loaded += (_, _) => { a.Focus(); if (uno && !l[0].EsCarpeta && l[0].Nombre.LastIndexOf('.') is > 0 and var p) a.Select(0, p); else a.SelectAll(); }; resultado = () => fin; return d;
    }

    public static void Ajustes(Window w, Rastro.Ajustes aj, Action<string> tema, Func<bool> atajo, Action reindexar) => CrearAjustes(w, aj, tema, atajo, reindexar).ShowDialog();
    public static Dialogo CrearAjustes(Window? w, Rastro.Ajustes aj, Action<string> tema, Func<bool> atajo, Action reindexar)
    {
        var d = new Dialogo(w, "Ajustes", 460); var p = d.Pila; p.Children.Add(Texto("Aspecto", "Tenue", 12)); var fila = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(-4, -4, 0, 12) };
        foreach (var (v, n) in new[] { ("sistema", "Como Windows"), ("oscuro", "Oscuro"), ("claro", "Claro") }) { var b = new RadioButton { Style = (Style)R("Boton"), Content = n, IsChecked = aj.Tema == v, Margin = new(0, 0, 4, 0) }; b.Checked += (_, _) => tema(v); fila.Children.Add(b); } p.Children.Add(fila);
        var tecla = d.Campo("Atajo para abrir Rastro desde cualquier sitio (pulsa la combinación)", aj.Atajo); tecla.IsReadOnly = true; var aviso = Texto("", "Peligro", 12); aviso.Visibility = Visibility.Collapsed; p.Children.Add(aviso);
        tecla.PreviewKeyDown += (_, e) =>
        {
            var k = e.Key == Key.System ? e.SystemKey : e.Key; if (k is Key.Tab or Key.Escape) return; e.Handled = true; if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            var m = Keyboard.Modifiers; if ((m & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0) return;
            var antes = aj.Atajo; aj.Atajo = string.Join('+', new[] { (m & ModifierKeys.Control) != 0 ? "Ctrl" : null, (m & ModifierKeys.Alt) != 0 ? "Alt" : null, (m & ModifierKeys.Shift) != 0 ? "Mayús" : null, (m & ModifierKeys.Windows) != 0 ? "Win" : null, k == Key.Space ? "Espacio" : k.ToString() }.Where(x => x != null));
            bool ok = atajo(); aviso.Text = ok ? "" : $"{aj.Atajo} ya lo usa otro programa. Prueba otra combinación."; aviso.Visibility = ok ? Visibility.Collapsed : Visibility.Visible; if (!ok) { aj.Atajo = antes; atajo(); } tecla.Text = aj.Atajo; aj.Guardar();
        };
        void Int(string t, bool v, Action<bool> a) { var c = new CheckBox { Style = (Style)R("Interruptor"), Content = t, IsChecked = v }; c.Click += (_, _) => { try { a(c.IsChecked == true); } catch { c.IsChecked = !c.IsChecked; } aj.Guardar(); }; p.Children.Add(c); }
        Int("Abrir al iniciar Windows, sin ventana", Rastro.Ajustes.ConWindows, v => Rastro.Ajustes.ConWindows = v); Int("Seguir en segundo plano al cerrar", aj.CerrarABandeja, v => aj.CerrarABandeja = v); Int("«Buscar aquí» en el clic derecho de las carpetas", Rastro.Ajustes.EnExplorador, v => Rastro.Ajustes.EnExplorador = v);
        var r = new Button { Style = (Style)R("Boton"), Content = "Volver a leer todos los discos", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(-10, 12, 0, 0) }; r.Click += (_, _) => { d.Close(); reindexar(); }; p.Children.Add(r); p.Children.Add(Texto("Rastro 1.0 · Usa el motor de Everything, de voidtools", "Apagado", 11.5)); d.Pie("Listo", true, d.Close).IsDefault = false; return d;
    }

    public static void Trucos(Window w) => CrearTrucos(w).ShowDialog();
    public static Dialogo CrearTrucos(Window? w)
    {
        var d = new Dialogo(w, "Trucos de búsqueda", 540); var g = new Grid(); g.ColumnDefinitions.Add(new() { Width = new(215) }); g.ColumnDefinitions.Add(new());
        foreach (var (a, b) in new[] { ("informe 2026", "Nombres con las dos palabras"), ("\"informe final\"", "La frase exacta"), ("tipo:fotos", "También vídeos, audio, documentos, programas, pdf…"), ("fecha:hoy", "También ayer, semana, mes, año"), (">100mb", "Más grandes de 100 MB; con < más pequeños"), ("en:descargas", "Solo en esa carpeta; también en:F:"), ("no:copia", "Quita los que llevan esa palabra"), ("contiene:\"texto\"", "Busca dentro de textos, código, Word y Excel"), ("*.psd   foto|imagen", "Comodines, y «una cosa u otra»") })
        { int f = g.RowDefinitions.Count; g.RowDefinitions.Add(new() { Height = GridLength.Auto }); var x = Texto(a, "Acento"); x.FontFamily = new("Cascadia Mono, Consolas"); x.FontSize = 12.5; var y = Texto(b, "Texto"); Grid.SetRow(x, f); Grid.SetRow(y, f); Grid.SetColumn(y, 1); g.Children.Add(x); g.Children.Add(y); }
        g.Margin = new(0, 6, 0, 0); d.Pila.Children.Add(g); d.Pila.Children.Add(Texto("Se pueden combinar:  tipo:vídeos fecha:mes >500mb en:F:", "Tenue")); d.Pie("Entendido", true, d.Close).IsDefault = true; return d;
    }
}
