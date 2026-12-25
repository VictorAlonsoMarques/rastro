using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Rastro.Core;
namespace Rastro;

public sealed record Favorita(string Nombre, string Texto, Categoria Categoria);

public sealed class Ajustes
{
    public string Tema { get; set; } = "sistema";
    public string Atajo { get; set; } = "Ctrl+Alt+F";
    public bool CerrarABandeja { get; set; } = true;
    public bool Lateral { get; set; }
    public bool Vista { get; set; }
    public bool Miniaturas { get; set; }
    public bool Compacta { get; set; }
    public bool Relevancia { get; set; } = true;
    public Orden Orden { get; set; } = Orden.ModificadoDesc;
    public double AnchoCarpeta { get; set; } = 300;
    public double AnchoTamano { get; set; } = 90;
    public double AnchoFecha { get; set; } = 130;
    public double Ancho { get; set; } = 1180;
    public double Alto { get; set; } = 720;
    public bool AccesoCreado { get; set; }
    public List<Favorita> Favoritas { get; set; } = [];
    public List<string> Historial { get; set; } = [];

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    static string _ruta = "";
    public static string Datos { get; private set; } = "";

    public static Ajustes Cargar(string datos)
    {
        Datos = datos; Directory.CreateDirectory(datos); _ruta = Path.Combine(datos, "ajustes.json");
        try { if (File.Exists(_ruta)) return JsonSerializer.Deserialize<Ajustes>(File.ReadAllText(_ruta)) ?? new(); }
        catch { try { File.Copy(_ruta, _ruta + ".roto", true); } catch { } }
        return new();
    }
    public void Guardar()
    {
        try { File.WriteAllText(_ruta + ".tmp", JsonSerializer.Serialize(this, Json)); File.Move(_ruta + ".tmp", _ruta, true); } catch { }
    }
    public void Recordar(string texto)
    {
        texto = texto.Trim(); if (texto.Length < 2) return;
        Historial.RemoveAll(h => h.Equals(texto, StringComparison.OrdinalIgnoreCase));
        Historial.Insert(0, texto); if (Historial.Count > 30) Historial.RemoveRange(30, Historial.Count - 30);
    }

    /// <summary>Acceso en el menú Inicio, una sola vez: si el usuario lo borra, no vuelve.</summary>
    public void CrearAcceso()
    {
        if (AccesoCreado) return;
        try
        {
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic l = sh.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Rastro.lnk"));
            l.TargetPath = Environment.ProcessPath; l.Description = "Buscador de archivos"; l.Save(); AccesoCreado = true; Guardar();
        }
        catch { }
    }

    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Clic = @"Software\Classes\Directory\shell\Rastro";
    public static bool ConWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Run); return k?.GetValue("Rastro") != null; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Run); if (value) k.SetValue("Rastro", $"\"{Environment.ProcessPath}\" --bandeja"); else k.DeleteValue("Rastro", false); }
    }
    public static bool EnExplorador
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Clic); return k != null; }
        set
        {
            if (!value) { Registry.CurrentUser.DeleteSubKeyTree(Clic, false); return; }
            using var k = Registry.CurrentUser.CreateSubKey(Clic);
            k.SetValue("", "Buscar aquí con Rastro"); k.SetValue("Icon", Environment.ProcessPath!);
            using var c = k.CreateSubKey("command"); c.SetValue("", $"\"{Environment.ProcessPath}\" --en \"%1\"");
        }
    }
}
