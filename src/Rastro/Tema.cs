using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
namespace Rastro;

public static class Tema
{
    public static bool Oscuro { get; private set; } = true;
    public static void Aplicar(string t, bool opaco = false)
    {
        Oscuro = t == "oscuro" || t != "claro" && (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) as int? ?? 0) == 0;
        var r = Application.Current.Resources;
        void P(string n, string o, string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Oscuro ? o : c)); b.Freeze(); r[n] = b; }
        P("Fondo", opaco ? "#17171B" : "#D917171B", opaco ? "#F8F8F6" : "#E6F8F8F6");
        P("Panel", "#0AFFFFFF", "#08000000"); P("Campo", "#14FFFFFF", "#FFFFFFFF"); P("Elevado", "#26262C", "#FFFFFF");
        P("Borde", "#1CFFFFFF", "#1A000000"); P("Texto", "#EFEFF2", "#1A1A1E"); P("Tenue", "#A3A3AF", "#5C5C66"); P("Apagado", "#8A8A96", "#6E6E78");
        P("Acento", "#FF9130", "#B85000"); P("SobreAcento", "#1A1208", "#FFFFFF"); P("Seleccion", "#33FF9130", "#2EFF9130"); P("Encima", "#12FFFFFF", "#0D000000");
        P("Marca", "#55FF9130", "#66FFB061"); P("Banda", "#08FFFFFF", "#07000000"); P("Nada", "#00000000", "#00000000"); P("Peligro", "#FF6B5E", "#C2281B");
    }
}
