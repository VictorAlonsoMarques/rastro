using System.Globalization;
using System.Windows;
using System.Windows.Media;
namespace Rastro;

/// <summary>Texto por GlyphRun: varias veces más barato que FormattedText, que solo se usa si la fuente no tiene algún carácter.</summary>
public sealed class Letra
{
    readonly GlyphTypeface _g; readonly Typeface _t;
    readonly ushort[] _idx = new ushort[0x3000]; readonly float[] _ancho = new float[0x3000];
    readonly ushort _puntos;
    public Letra(string familia, FontWeight peso)
    {
        _t = new Typeface(new FontFamily(familia), FontStyles.Normal, peso, FontStretches.Normal);
        if (!_t.TryGetGlyphTypeface(out _g!)) new Typeface("Arial").TryGetGlyphTypeface(out _g!);
        for (int c = 32; c < _idx.Length; c++) if (_g.CharacterToGlyphMap.TryGetValue(c, out var i)) { _idx[c] = i; _ancho[c] = (float)_g.AdvanceWidths[i]; }
        _puntos = _idx['…'];
    }

    public double Medir(ReadOnlySpan<char> s, double tam) { double w = 0; foreach (var c in s) w += c < _ancho.Length ? _ancho[c] : 0.6; return w * tam; }

    /// <summary>Dibuja en una línea con «…» si no cabe. Devuelve el ancho usado.</summary>
    public double Dibujar(DrawingContext dc, string s, double x, double y, double alto, double tam, Brush b, double max, float dpi, bool derecha = false)
    {
        if (s.Length == 0 || max < 8) return 0;
        int n = Math.Min(s.Length, 400);
        for (int i = 0; i < n; i++)
            if (s[i] >= _idx.Length || _idx[s[i]] == 0) return Lento(dc, s, x, y, alto, tam, b, max, dpi, derecha);
        double w = 0; int k = 0;
        for (; k < n; k++) { double a = _ancho[s[k]] * tam; if (w + a > max) break; w += a; }
        bool corta = k < s.Length;
        if (corta) { double e = _ancho['…'] * tam; while (k > 0 && w + e > max) w -= _ancho[s[--k]] * tam; w += e; }
        int m = corta ? k + 1 : k; if (m == 0) return 0;
        var gi = new ushort[m]; var ga = new double[m];
        for (int i = 0; i < k; i++) { gi[i] = _idx[s[i]]; ga[i] = _ancho[s[i]] * tam; }
        if (corta) { gi[k] = _puntos; ga[k] = _ancho['…'] * tam; }
        double px = derecha ? x + max - w : x;
        double basey = y + (alto - _g.Height * tam) / 2 + _g.Baseline * tam;
        basey = Math.Round(basey * dpi) / dpi; px = Math.Round(px * dpi) / dpi;
        dc.DrawGlyphRun(b, new GlyphRun(_g, 0, false, tam, dpi, gi, new Point(px, basey), ga, null, null, null, null, null, null));
        return w;
    }
    double Lento(DrawingContext dc, string s, double x, double y, double alto, double tam, Brush b, double max, float dpi, bool der)
    {
        var f = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _t, tam, b, dpi) { MaxTextWidth = max, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        dc.DrawText(f, new Point(der ? x + max - f.Width : x, y + (alto - f.Height) / 2)); return f.Width;
    }
}
