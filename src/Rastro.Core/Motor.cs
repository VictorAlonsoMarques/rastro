using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Rastro.Core;

public enum EstadoMotor { Falta, Arrancando, Indexando, Listo }

/// <summary>Arranca y vigila una instancia propia y oculta del motor de Everything, sin tocar la del usuario.</summary>
public sealed unsafe class Motor(string carpetaDatos, string instancia = "Rastro")
{
    const uint WM_USER = 0x400;
    nint _hwnd;

    public static string? Ejecutable()
    {
        foreach (var raiz in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            if (string.IsNullOrEmpty(raiz)) continue;
            var p = Path.Combine(raiz, "Everything", "Everything.exe");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    public nint Ventana()
    {
        if (_hwnd != 0 && IsWindow(_hwnd)) return _hwnd;
        return _hwnd = FindWindowW($"EVERYTHING_TASKBAR_NOTIFICATION_({instancia})", null);
    }

    public EstadoMotor Estado()
    {
        if (Ejecutable() == null) return EstadoMotor.Falta;
        if (Ventana() == 0) return EstadoMotor.Arrancando;
        return Orden(401) != 0 ? EstadoMotor.Listo : EstadoMotor.Indexando;
    }

    nint Orden(int comando, nint dato = 0)
    {
        nint h = Ventana(), r = 0;
        if (h == 0) return 0;
        return Canal.SendMessageTimeoutW(h, WM_USER, comando, dato, 2, 1500, &r) == 0 ? 0 : r;
    }

    public void Reindexar() => Orden(405);
    public void Cerrar() => Orden(4);
    public bool OrdenRapido(Orden o) => Orden(410, (nint)(uint)o) != 0;

    /// <summary>Apunta que se ha abierto un archivo, para poder ordenar por los más usados.</summary>
    public void ContarUso(string ruta)
    {
        nint h = Ventana(); if (h == 0) return;
        var b = Encoding.Unicode.GetBytes(ruta + "\0");
        fixed (byte* p = b)
        {
            var c = new Canal.COPYDATA { dwData = 24, cbData = b.Length, lpData = (nint)p };
            nint r; Canal.SendMessageTimeoutW(h, 0x4A, 0, (nint)(&c), 2, 1000, &r);
        }
    }

    public bool Arrancar()
    {
        if (Ventana() != 0) return true;
        var exe = Ejecutable(); if (exe == null) return false;
        Directory.CreateDirectory(carpetaDatos);
        var ini = Path.Combine(carpetaDatos, "motor.ini");
        if (!File.Exists(ini)) File.WriteAllText(ini, Configuracion());
        var i = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = carpetaDatos };
        foreach (var a in new[] { "-instance", instancia, "-config", ini, "-db", Path.Combine(carpetaDatos, "indice.db"), "-startup" }) i.ArgumentList.Add(a);
        Process.Start(i)?.Dispose();
        return true;
    }

    public static DriveInfo[] Discos() => DriveInfo.GetDrives().Where(d => { try { return d.DriveType == DriveType.Fixed && d.IsReady && EsFisico(d.Name[..2]); } catch { return false; } }).ToArray();

    static string Configuracion()
    {
        // Los discos que no son NTFS (exFAT, FAT32) no tienen MFT: se indexan como carpetas vigiladas.
        var otros = Discos().Where(d => d.DriveFormat is "exFAT" or "FAT32").Select(d => d.Name[..2]).ToArray();
        string L(Func<string, string> f) => string.Join(",", otros.Select(f));
        return $"""
            [Everything]
            app_data=0
            run_as_admin=0
            run_in_background=1
            show_tray_icon=0
            allow_http_server=0
            allow_etp_server=0
            check_for_updates_on_startup=0
            language=1034
            ipc=1
            service_pipe_name=\\.\PIPE\Everything Service
            index_size=1
            fast_size_sort=1
            index_date_modified=1
            fast_date_modified_sort=1
            fast_path_sort=1
            fast_extension_sort=1
            index_folder_size=1
            index_recent_changes=1
            run_history_enabled=1
            auto_include_fixed_volumes=1
            auto_include_removable_volumes=0
            folders={L(d => $"\"{d}\"")}
            folder_monitor_changes={L(_ => "1")}
            folder_update_types={L(_ => "1")}
            folder_update_days={L(_ => "0")}
            folder_update_ats={L(_ => "3")}
            """.ReplaceLineEndings("\r\n");
    }

    /// <summary>Google Drive y similares se anuncian como FAT32 fijo; recorrerlos bajaría media nube.</summary>
    static bool EsFisico(string letra)
    {
        var sb = new StringBuilder(512);
        return QueryDosDeviceW(letra, sb, sb.Capacity) != 0 && sb.ToString().StartsWith(@"\Device\HarddiskVolume", StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern uint QueryDosDeviceW(string d, StringBuilder t, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string c, string? t);
    [DllImport("user32")] static extern bool IsWindow(nint h);
}
