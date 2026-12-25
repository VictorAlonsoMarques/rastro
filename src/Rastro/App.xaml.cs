using System.IO;
using System.IO.Pipes;
using System.Windows;
using Rastro.Core;
namespace Rastro;

public partial class App : Application
{
    public static string? Argumento(string[] a, string n) { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
    static Mutex? _unico;

    [STAThread]
    public static void Main(string[] args)
    {
        var datos = Argumento(args, "--datos") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rastro");
        var instancia = Argumento(args, "--instancia") ?? "Rastro";
        string orden = Argumento(args, "--en") is { } en ? "en:\"" + en.TrimEnd('\\', '"') + "\" " : Argumento(args, "--buscar") ?? "";
        bool prueba = args.Contains("--probar"), bandeja = args.Contains("--bandeja"); var canal = "Rastro-" + instancia + "-" + Environment.UserName;
        if (!prueba)
        {
            _unico = new Mutex(true, canal, out bool nuevo);
            if (!nuevo)
            {   // Ya está abierta: se le pasa el recado y listo.
                if (!bandeja) try { using var c = new NamedPipeClientStream(".", canal, PipeDirection.Out); c.Connect(1500); using var w = new StreamWriter(c); w.Write("ver\n" + orden); } catch { }
                return;
            }
        }
        var app = new App(); app.InitializeComponent();
        // Sin esto, los await lanzados antes de Run() volverían en otro hilo.
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(app.Dispatcher));
        app.DispatcherUnhandledException += (_, e) => { try { File.AppendAllText(Path.Combine(datos, "errores.log"), $"{DateTime.Now:s} {e.Exception}\n"); } catch { } e.Handled = !prueba; };
        var aj = Ajustes.Cargar(datos); Tema.Aplicar(aj.Tema, prueba);
        var motor = new Motor(Path.Combine(datos, "motor"), instancia);
        var v = new MainWindow(aj, motor, prueba);
        app.SessionEnding += (_, _) => aj.Guardar();
        if (prueba) { _ = Prueba.Ejecutar(v, Argumento(args, "--probar")!); app.Run(); return; }
        Escuchar(canal, v); if (instancia == "Rastro") app.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, aj.CrearAcceso);
        if (bandeja) v.PrepararOculta(); else v.Mostrar(orden);
        app.Run();
        GC.KeepAlive(_unico);
    }

    static void Escuchar(string canal, MainWindow v) => Task.Run(async () =>
    {
        while (true)
        {
            try
            {
                using var s = new NamedPipeServerStream(canal, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await s.WaitForConnectionAsync(); using var r = new StreamReader(s); var t = await r.ReadToEndAsync();
                if (t.StartsWith("ver\n")) _ = v.Dispatcher.BeginInvoke(() => v.Mostrar(t[4..]));
            }
            catch { await Task.Delay(300); }
        }
    });
}
