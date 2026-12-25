using Rastro.Core;
static class Logica
{
    static int mal, bien;
    static void Es<T>(string q, T v, T esperado) { if (Equals(v, esperado)) bien++; else { mal++; Console.WriteLine($"MAL {q}: «{v}» esperaba «{esperado}»"); } }
    static Archivo A(string ruta, bool dir = false) { var i = new FileInfo(ruta); return new(Path.GetFileName(ruta), Path.GetDirectoryName(ruta)!, dir ? 0 : i.Length, i.LastWriteTimeUtc.ToFileTimeUtc(), dir); }

    public static async Task<int> Probar()
    {
        string M(string s) => Consulta.Traducir(s).Motor;
        var perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Es("simple", M("informe final"), "informe final");
        Es("tipo", M("tipo:carpetas x"), "folder: x");
        Es("fotos", M("tipo:fotos"), Consulta.Filtro(Categoria.Imagenes));
        Es("música", M("tipo:música"), Consulta.Filtro(Categoria.Audio));
        Es("imágenes", M("tipo:imágenes"), Consulta.Filtro(Categoria.Imagenes));
        Es("ext suelta", M("tipo:pdf"), "ext:pdf");
        Es("fecha", M("fecha:hoy"), "dm:today"); Es("año", M("fecha:año"), "dm:last365days");
        Es("peso", M(">100mb"), "size:>100mb"); Es("peso2", M("tamaño:<5kb"), "size:<5kb");
        Es("en", M("en:descargas a"), $"\"{perfil}\\Downloads\\\" a"); Es("en disco", M("en:d"), "\"d:\\\""); Es("en C:", M("en:C:"), "\"C:\\\"");
        Es("en espacios", M("en:\"C:\\Program Files\""), "\"C:\\Program Files\\\"");
        Es("no", M("a no:b"), "a !\"b\""); Es("ruta", M("C:\\Users"), "C:\\Users"); Es("motor", M("ext:cs;js"), "ext:cs;js");
        Es("incompleto", M("tipo:"), ""); Es("contiene", Consulta.Traducir("ext:md contiene:\"hola mundo\"").Contenido, "hola mundo");
        Es("simple sí", Consulta.Traducir("ever").Simple, true); Es("simple no", Consulta.Traducir("a|b").Simple, false);
        Es("acentos", Relevancia.Contiene("Camión.txt", "camion"), true); Es("acentos no", Relevancia.Contiene("Camino.txt", "camion"), false);
        long h = DateTime.UtcNow.ToFileTimeUtc();
        var r = Relevancia.Ordenar([new("everything.log", @"C:\Windows\Temp", 1, h, false), new("whenever.txt", @"D:\x", 1, h, false), new("Everything.exe", @"C:\Program Files\Everything", 1, 1, false)], ["ever"]);
        Es("relevancia", r[0].Nombre, "Everything.exe");
        var fa = Relevancia.Ordenar([new("factura.ibd", @"C:\ProgramData\MySQL\Data", 1, h, false), new("factura_id_2555.pdf", @"C:\Users\x\Downloads", 1, h - TimeSpan.TicksPerDay * 90, false)], ["factura"]);
        Es("lo tuyo primero", fa[0].Nombre, "factura_id_2555.pdf");

        var d = Path.Combine(AppContext.BaseDirectory, "banco-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d);
        string F(string n, byte[] b) { var p = Path.Combine(d, n); File.WriteAllBytes(p, b); return p; }
        var g = new byte[300_000]; new Random(1).NextBytes(g); var g2 = (byte[])g.Clone(); g2[150_000] ^= 1;
        var fs = new[] { F("a.bin", g), F("b.bin", g), F("c.bin", g2), F("p1", [1, 2]), F("p2", [1, 2]), F("p3", [1, 3]) };
        var dup = await Duplicados.Buscar(fs.Select(x => A(x)), null, default);
        Es("dup grupos", dup.Count, 2); Es("dup medio distinto", dup[0].Any(x => x.Nombre == "c.bin"), false); Es("dup pequeños", dup[1].Length, 2);

        var utf = F("t1.txt", System.Text.Encoding.UTF8.GetBytes("línea\nel Camión rojo\nfin")); var u16 = F("t2.txt", [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("camión")]); var lat = F("t3.txt", System.Text.Encoding.Latin1.GetBytes("un camión"));
        Es("contenido utf8", Contenido.Mirar(A(utf), "camión"), "el Camión rojo"); Es("utf16", Contenido.Mirar(A(u16), "camión"), "camión"); Es("latin1", Contenido.Mirar(A(lat), "camión"), "un camión"); Es("binario", Contenido.Mirar(A(fs[0]), "x"), null);
        var docx = Path.Combine(d, "x.docx");
        using (var z = System.IO.Compression.ZipFile.Open(docx, System.IO.Compression.ZipArchiveMode.Create)) { using var w = new StreamWriter(z.CreateEntry("word/document.xml").Open()); w.Write("<w:p><w:r><w:t>pre</w:t></w:r><w:r><w:t>supuesto</w:t></w:r></w:p><w:p>otro</w:p>"); }
        Es("docx", Contenido.Mirar(A(docx), "presupuesto"), "presupuesto otro");

        var plan = Renombrar.Planear([A(utf), A(u16)], "viaje {nn}", "", "", 1);
        Es("ren", Path.GetFileName(plan[1].Destino), "viaje 02.txt"); Renombrar.Aplicar(plan); Es("ren hecho", File.Exists(Path.Combine(d, "viaje 01.txt")), true);
        Renombrar.Aplicar(plan.Select(c => new Cambio(c.Destino, c.Origen, null))); Es("ren deshecho", File.Exists(utf), true);
        Renombrar.Aplicar([new(utf, u16, null), new(u16, utf, null)]); Es("intercambio", File.ReadAllBytes(utf)[0], (byte)0xFF);
        Es("ren choque", Renombrar.Planear([A(utf), A(u16)], "igual", "", "", 1)[1].Problema != null, true);
        Es("ren existe", Renombrar.Planear([A(utf)], "t3", "", "", 1)[0].Problema, "Ya existe"); Es("ren malo", Renombrar.Planear([A(utf)], "a/b", "", "", 1)[0].Problema != null, true);
        Directory.Delete(d, true);
        Console.WriteLine($"lógica: {bien} bien, {mal} mal"); return mal;
    }
}
