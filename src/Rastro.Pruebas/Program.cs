using System.Diagnostics;
using Rastro.Core;
if (args.Length > 0 && args[0] == "logica") return await Logica.Probar();
var datos = args.Length > 0 ? args[0] : "C:/Claude/rastro/.datos";
var motor = new Motor(datos, "RastroDev");
if (args.Length > 1 && args[1] == "motor") { motor.Arrancar(); while (true) Thread.Sleep(1000); }
var sw = Stopwatch.StartNew();
motor.Arrancar();
while (motor.Estado() != EstadoMotor.Listo && sw.Elapsed.TotalSeconds < 45) Thread.Sleep(50);
Console.WriteLine($"motor {motor.Estado()} en {sw.ElapsedMilliseconds} ms");
using var c = new Canal(motor.Ventana);
async Task<(int, double)> T(string q, Orden o, int n = 200, Opciones op = 0)
{
    var ts = new List<double>(); int tot = -1;
    for (int i = 0; i < 15; i++)
    { var t = Stopwatch.GetTimestamp(); var r = await c.Buscar(q + (i % 2 == 0 ? "" : " "), op, o, 0, n); ts.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds); tot = r?.Total ?? -1; }
    ts.Sort(); return (tot, ts[7]);
}
foreach (var o in new[] { Orden.Nombre, Orden.TamanoDesc })
    foreach (var q in new[] { "", "a", "ever", "everything", "ext:jpg;png", "node_modules\\ index", "folder:", "zzqqxx" })
    { var (n, ms) = await T(q, o); Console.WriteLine($"{o,-15} {q,-22} {n,9} {ms,8:F2} ms"); }
var p = await c.Buscar("everything", 0, Orden.UsosDesc, 0, 5);
foreach (var f in p!.Filas) Console.WriteLine($"{f.RutaCompleta} {f.Tamano} {f.Fecha} {f.EsCarpeta}");
p = await c.Buscar("folder:", 0, Orden.TamanoDesc, 0, 5);
foreach (var f in p!.Filas) Console.WriteLine($"{f.RutaCompleta} {f.Tamano}");
p = await c.Buscar("f:\\", 0, Orden.Nombre, 0, 1); Console.WriteLine("en F: " + p!.Total);
foreach (var n in new[] { 60, 256, 2000, 10000 }) foreach (var q in new[] { "a", "ever", "jpg" }) { var (t, ms) = await T(q, Orden.ModificadoDesc, n); Console.WriteLine($"filas {n,-6} {q,-6} {ms:F1} ms"); }
foreach (var q in new[] { "tipo:fotos fecha:mes", ">1gb", "en:descargas", "fecha:hoy", "tipo:carpetas ever" }) { var (t, ms) = await T(Consulta.Traducir(q).Motor, Orden.ModificadoDesc); Console.WriteLine($"{q,-24}{t,8} {ms:F1} ms"); }
return 0;
