using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rastro.Core;

public enum Categoria { Todo, Carpetas, Documentos, Imagenes, Videos, Audio, Programas, Comprimidos, Codigo }

/// <summary>Traduce lo que escribe el usuario (con palabras en español) a la sintaxis del motor.</summary>
public sealed partial record Consulta(string Motor, string? Contenido, string[] Palabras, bool Simple)
{
    static readonly Dictionary<Categoria, string> Filtros = new()
    {
        [Categoria.Todo] = "",
        [Categoria.Carpetas] = "folder:",
        [Categoria.Documentos] = "ext:pdf;doc;docx;docm;dotx;xls;xlsx;xlsm;csv;ppt;pptx;odt;ods;odp;rtf;txt;md;epub;pages;numbers;key",
        [Categoria.Imagenes] = "ext:jpg;jpeg;png;gif;webp;bmp;heic;heif;avif;svg;tif;tiff;ico;psd;ai;raw;cr2;cr3;nef;arw;dng",
        [Categoria.Videos] = "ext:mp4;mkv;avi;mov;wmv;webm;m4v;mpg;mpeg;flv;m2ts;3gp",
        [Categoria.Audio] = "ext:mp3;flac;wav;m4a;aac;ogg;opus;wma;aiff;mid",
        [Categoria.Programas] = "ext:exe;msi;msix;appx;bat;cmd;ps1;lnk;scr",
        [Categoria.Comprimidos] = "ext:zip;rar;7z;tar;gz;bz2;xz;zst;tgz;iso;img;cab",
        [Categoria.Codigo] = "ext:cs;js;mjs;cjs;ts;tsx;jsx;py;rs;go;java;kt;c;cpp;h;hpp;php;rb;swift;html;css;scss;json;yml;yaml;toml;xml;sql;sh;ps1;xaml;vue;svelte",
    };
    public static string Filtro(Categoria c) => Filtros[c];

    static readonly Dictionary<string, Categoria> Tipos = new()
    {
        ["carpeta"] = Categoria.Carpetas, ["documento"] = Categoria.Documentos, ["doc"] = Categoria.Documentos,
        ["foto"] = Categoria.Imagenes, ["imagen"] = Categoria.Imagenes, ["imagene"] = Categoria.Imagenes, ["video"] = Categoria.Videos, ["pelicula"] = Categoria.Videos,
        ["audio"] = Categoria.Audio, ["musica"] = Categoria.Audio, ["programa"] = Categoria.Programas, ["app"] = Categoria.Programas,
        ["comprimido"] = Categoria.Comprimidos, ["zip"] = Categoria.Comprimidos, ["codigo"] = Categoria.Codigo,
    };
    static readonly Dictionary<string, string> Fechas = new()
    {
        ["hoy"] = "today", ["ayer"] = "yesterday", ["semana"] = "last7days", ["mes"] = "last30days", ["ano"] = "last365days",
        ["estasemana"] = "thisweek", ["estemes"] = "thismonth", ["esteano"] = "thisyear",
    };

    public static string? Lugar(string nombre)
    {
        string P(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var perfil = P(Environment.SpecialFolder.UserProfile);
        return Plano(nombre) switch
        {
            "descargas" => Path.Combine(perfil, "Downloads"),
            "escritorio" => P(Environment.SpecialFolder.DesktopDirectory),
            "documentos" => P(Environment.SpecialFolder.MyDocuments),
            "imagenes" or "fotos" => P(Environment.SpecialFolder.MyPictures),
            "videos" => P(Environment.SpecialFolder.MyVideos),
            "musica" => P(Environment.SpecialFolder.MyMusic),
            "usuario" or "casa" => perfil,
            "programas" => P(Environment.SpecialFolder.ProgramFiles),
            _ => null,
        };
    }

    public static string Plano(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    public static string EnCarpeta(string ruta) => $"\"{ruta.TrimEnd('\\')}\\\"";

    public static IEnumerable<string> Trocear(string s)
    {
        var sb = new StringBuilder(); bool comillas = false;
        foreach (var c in s)
        {
            if (c == '"') comillas = !comillas;
            if (c == ' ' && !comillas) { if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); } }
            else sb.Append(c);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    public static Consulta Traducir(string texto, bool regex = false)
    {
        if (regex) return new(texto, null, [], false);
        var fuera = new List<string>(); var palabras = new List<string>();
        string? contenido = null; bool simple = true;
        foreach (var t in Trocear(texto))
        {
            if (Peso().IsMatch(t)) { fuera.Add("size:" + t); simple = false; continue; }
            int dp = t.IndexOf(':');
            if (dp > 0 && !t.StartsWith('"'))
            {
                bool niega = t[0] == '!';
                var clave = Plano(t[(niega ? 1 : 0)..dp]);
                var valor = t[(dp + 1)..].Trim('"');
                var plano = Plano(valor);
                string? r = null;
                switch (clave)
                {
                    case "tipo":
                        if (valor.Length == 0) { simple = false; continue; }
                        r = plano == "archivo" || plano == "archivos" ? "file:"
                            : Tipos.TryGetValue(plano.TrimEnd('s'), out var cat) || Tipos.TryGetValue(plano, out cat) ? Filtros[cat] : "ext:" + valor;
                        break;
                    case "fecha":
                        if (valor.Length == 0) { simple = false; continue; }
                        r = "dm:" + (Fechas.TryGetValue(plano, out var f) ? f : valor);
                        break;
                    case "tam" or "tamano" or "peso":
                        if (valor.Length == 0) { simple = false; continue; }
                        r = "size:" + valor;
                        break;
                    case "en":
                        if (valor.Length == 0) { simple = false; continue; }
                        r = Lugar(valor) is { } l ? EnCarpeta(l) : valor.Length == 1 ? $"\"{valor}:\\\"" : $"\"{valor.TrimEnd('\\')}\\\"";
                        break;
                    case "contiene" or "contenido" or "content":
                        if (valor.Length > 0) contenido = valor;
                        simple = false; continue;
                    case "no":
                        if (valor.Length > 0) fuera.Add($"!\"{valor}\"");
                        simple = false; continue;
                }
                fuera.Add(r == null ? t : (niega ? "!" : "") + r);
                simple = false; continue;
            }
            fuera.Add(t);
            if (Palabra().IsMatch(t)) palabras.Add(t);
            else { simple = false; if (t.Length > 2 && t[0] == '"' && t[^1] == '"') palabras.Add(t.Trim('"')); }
        }
        return new(string.Join(' ', fuera), contenido, palabras.ToArray(), simple);
    }

    [GeneratedRegex(@"^(<|>|<=|>=)\d+([.,]\d+)?(b|kb|mb|gb|tb)$", RegexOptions.IgnoreCase)] private static partial Regex Peso();
    [GeneratedRegex(@"^[\p{L}\p{N}._\-]+$")] private static partial Regex Palabra();
}
