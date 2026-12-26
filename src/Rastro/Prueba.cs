using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rastro.Core;
namespace Rastro;

/// <summary>Recorre la app fuera de pantalla, sin robar el foco ni tocar el escritorio, y guarda capturas y medidas.</summary>
static class Prueba
{
    static void Foto(FrameworkElement e, string ruta) { e.UpdateLayout(); var r = new RenderTargetBitmap((int)(e.ActualWidth * 1.25), (int)(e.ActualHeight * 1.25), 120, 120, PixelFormats.Pbgra32); r.Render(e); var c = new PngBitmapEncoder(); c.Frames.Add(BitmapFrame.Create(r)); using var f = File.Create(ruta); c.Save(f); }
    public static async Task Ejecutar(MainWindow v, string dir)
    {
        Directory.CreateDirectory(dir); var log = new StreamWriter(Path.Combine(dir, "prueba.txt")) { AutoFlush = true };
        void Fuera(Window w) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -20000; w.Top = -20000; w.ShowActivated = false; w.ShowInTaskbar = false; }
        try
        {
            // Como al arrancar con Windows: oculta, y la ventana se enseña más tarde.
            if (Environment.GetEnvironmentVariable("RASTRO_OCULTA") == "1")
            {
                v.PrepararOculta(); await Task.Delay(30000); log.WriteLine($"oculta: {v.Fuente.Total} resultados antes de enseñar la ventana");
            }
            Fuera(v); v.Show(); var t0 = Stopwatch.StartNew();
            // Pantalla de carga: una vez visible, su opacidad no debe volver a bajar (eso es parpadeo).
            double previa = 0; int bajadas = 0, muestras = 0; bool bajando = false;
            while (v.Fuente.Total == 0 && t0.Elapsed.TotalSeconds < 45)
            {
                if (v.Vacio.Visibility == Visibility.Visible && v.VacioTitulo.Text.StartsWith("Preparando")) { muestras++; if (v.Vacio.Opacity < previa - .02) bajando = true; else if (bajando && v.Vacio.Opacity > previa + .02) { bajadas++; bajando = false; } previa = v.Vacio.Opacity; if (muestras == 40) Foto(v.Raiz, Path.Combine(dir, "0-preparando.png")); }
                await Task.Delay(30);
            }
            log.WriteLine($"carga: {muestras} muestras, {bajadas} parpadeos");
            while (v.Fuente.Total == 0 && t0.Elapsed.TotalSeconds < 30) await Task.Delay(20); log.WriteLine($"lista llena a los {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:F0} ms del arranque, total {v.Fuente.Total}");
            async Task Teclear(string s) { v.Caja.Clear(); await Task.Delay(120); foreach (var c in s) { v.Caja.Text += c; await Task.Delay(90); } await Task.Delay(700); }
            await Task.Delay(3000); // precarga, como en uso normal
            // tecla → resultados pintados
            var tiempos = new List<double>(); double pint = 0;
            var porTecla = new List<string>(); foreach (var palabra in new[] { "everything", "factura", "readme", "windows", "marina" })
            {
                v.Caja.Clear(); await Task.Delay(150);
                foreach (var c in palabra)
                {
                    var tc = new TaskCompletionSource(); void P() => tc.TrySetResult(); bool cambio = false; void F() { cambio = true; }
                    v.Fuente.Cambio += F; void Q() { if (cambio) P(); } v.Lista.Pintado += Q; var t = Stopwatch.GetTimestamp(); v.Caja.Text += c;
                    await Task.WhenAny(tc.Task, Task.Delay(1000)); tiempos.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds); v.Fuente.Cambio -= F; v.Lista.Pintado -= Q; porTecla.Add($"{v.Caja.Text}={tiempos[^1]:F0}"); await Task.Delay(60);
                }
            }
            log.WriteLine(string.Join(" ", porTecla)); tiempos.Sort(); log.WriteLine($"tecla → pintado: mediana {tiempos[tiempos.Count / 2]:F1} ms, p90 {tiempos[(int)(tiempos.Count * .9)]:F1} ms, máx {tiempos[^1]:F1} ms, n={tiempos.Count}");
            await Teclear("everything"); log.WriteLine($"primero: {v.Fuente[0]?.RutaCompleta}"); Foto(v.Raiz, Path.Combine(dir, "1-buscar.png"));
            // coste de pintar y de desplazarse
            v.Caja.Clear(); await Task.Delay(300); int n = 0; void Cuenta() => n++; v.Lista.Pintado += Cuenta; var g = Stopwatch.StartNew(); for (int i = 0; i < 200; i++) { v.Lista.InvalidateVisual(); v.Dispatcher.Invoke(() => { }, DispatcherPriority.Render); } pint = g.Elapsed.TotalMilliseconds / Math.Max(1, n); v.Lista.Pintado -= Cuenta; log.WriteLine($"pintar la lista: {pint:F2} ms");
            v.Barra.Value = v.Barra.Maximum / 2; g.Restart(); while (v.Fuente[v.Fuente.Total / 2] == null && g.ElapsedMilliseconds < 3000) await Task.Delay(1); log.WriteLine($"saltar a la fila {v.Fuente.Total / 2}: {g.ElapsedMilliseconds} ms");
            v.Barra.Value = 0; v.AlternarLateral(); v.AlternarVista(); v.Poner("tipo:código en:C:\\Claude\\rastro", Categoria.Todo); await Task.Delay(500); v.Lista.Marcar(2, false, false); await Task.Delay(900); Foto(v.Raiz, Path.Combine(dir, "2-paneles.png"));
            log.WriteLine("flecha: " + v.Pulsar(Key.Down, 0, true) + " foco " + v.Lista.Foco); v.Pulsar(Key.Down, ModifierKeys.Shift, true); log.WriteLine("mayús+flecha: " + v.Lista.Sel.Count);
            v.AlternarLateral(); v.AlternarVista(); v.AlternarMini(); v.Poner("en:C:\\Claude\\smooth", Categoria.Imagenes); await Task.Delay(2500); Foto(v.Raiz, Path.Combine(dir, "3-miniaturas.png")); v.AlternarMini();
            v.Poner("en:C:\\Claude\\rastro\\src contiene:\"desplazarse\"", Categoria.Todo); await Task.Delay(1500); log.WriteLine($"contenido: {v.Fuente.Total} · {v.Estado.Text}"); Foto(v.Raiz, Path.Combine(dir, "4-contenido.png"));
            v.Poner("en:C:\\Claude", Categoria.Imagenes); await Task.Delay(400); g.Restart(); await v.BuscarDuplicados(); log.WriteLine($"duplicados: {v.Estado.Text} en {g.ElapsedMilliseconds} ms"); await Task.Delay(400); Foto(v.Raiz, Path.Combine(dir, "5-duplicados.png"));
            v.Poner("zzqqxxnada", Categoria.Todo); await Task.Delay(700); Foto(v.Raiz, Path.Combine(dir, "6-vacio.png"));
            v.Caja.Text = "x"; v.Termino("fecha", "hoy"); v.Termino("fecha", "mes"); log.WriteLine("término: " + v.Caja.Text); v.Termino("fecha", "mes"); log.WriteLine("término quitado: " + v.Caja.Text);
            var l = new List<Archivo> { new("foto playa.jpg", @"C:\x", 1, DateTime.Now.ToFileTime(), false), new("foto cena.jpg", @"C:\x", 1, DateTime.Now.ToFileTime(), false) };
            foreach (var (w, nombre) in new[] { (Dialogo.CrearAjustes(null, Ajustes.Cargar(Ajustes.Datos), _ => { }, () => true, () => { }), "7-ajustes"), (Dialogo.CrearTrucos(null), "8-trucos"), (Dialogo.CrearRenombrar(null, l, out _), "9-renombrar") }) { Fuera(w); w.Show(); await Task.Delay(400); var b = new System.Windows.Controls.Border { Background = (Brush)Application.Current.FindResource("Elevado") }; w.Content = null; b.Child = w.Pila; w.Content = b; await Task.Delay(60); Foto(b, Path.Combine(dir, nombre + ".png")); w.Close(); }
            foreach (var (pf2, nombre) in new[] { (v.PanelOrden(), "10-panel-orden"), (v.PanelMas(), "11-panel-menu") }) { pf2.Measure(new Size(420, 900)); pf2.Arrange(new Rect(pf2.DesiredSize)); await Task.Delay(150); Foto(pf2, Path.Combine(dir, nombre + ".png")); }
            { var m = v.ConstruirMenuArchivo([new("Informe.pdf", @"C:\x", 1, 1, false)], new()); m.PlacementTarget = v.Lista; m.ApplyTemplate(); m.Measure(new Size(600, 900)); m.Arrange(new Rect(m.DesiredSize)); await Task.Delay(250); Foto(m, Path.Combine(dir, "12-menu-archivo.png")); }
            { var pf = v.PanelFiltros(); pf.Measure(new Size(400, 900)); pf.Arrange(new Rect(pf.DesiredSize)); await Task.Delay(150); Foto(pf, Path.Combine(dir, "14-filtros.png")); }
            v.Poner("factura", Categoria.Todo); await Task.Delay(600); v.Lista.Marcar(2, false, false); await Task.Delay(400); Foto(v.Raiz, Path.Combine(dir, "15-comoda.png"));
            Tema.Aplicar("claro", true); v.Poner("everything", Categoria.Todo); await Task.Delay(700); Foto(v.Raiz, Path.Combine(dir, "13-claro.png"));
            v.Ocultar(); await Task.Delay(100); v.Mostrar("en:descargas "); await Task.Delay(500); log.WriteLine($"ocultar y volver: visible {v.IsVisible}, {v.Fuente.Total} resultados, opacidad {v.Contenido.Opacity}");
            log.WriteLine($"botones de Windows: {((Nativo.GetWindowLongW(new System.Windows.Interop.WindowInteropHelper(v).Handle, -16) & 0x80000) == 0 ? "quitados" : "PRESENTES")}");
            log.WriteLine($"memoria {Process.GetCurrentProcess().PrivateMemorySize64 >> 20} MB"); log.WriteLine("FIN");
        }
        catch (Exception e) { log.WriteLine("ERROR " + e); }
        log.Dispose(); Environment.Exit(0);
    }
}
