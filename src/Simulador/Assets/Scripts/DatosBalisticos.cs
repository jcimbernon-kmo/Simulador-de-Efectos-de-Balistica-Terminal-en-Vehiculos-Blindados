using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

// Carga las tablas de data/ e interpola la penetracion y la velocidad (#11). Port de tools/ballistic_data.py,
// con una diferencia: si falta un dato, lanza un error en vez de devolver None.
// Sin UnityEngine, para que el nucleo en C# se pueda probar fuera de Unity.
public class DatosBalisticos
{
    public class Proyectil
    {
        public string Id, Tipo;
        public double Calibre_mm, Masa_kg;
        public double? DiametroNucleo_mm, MasaNucleo_kg;
        // El nucleo en los subcalibres, el proyectil entero en el resto.
        public double MasaPenetrador_kg => MasaNucleo_kg ?? Masa_kg;
        public double DiametroPenetrador_mm => DiametroNucleo_mm ?? Calibre_mm;
    }

    public readonly Dictionary<string, Proyectil> Proyectiles = new Dictionary<string, Proyectil>();
    public readonly Dictionary<string, (double resistencia, double spall)> Materiales = new Dictionary<string, (double, double)>();
    public readonly Dictionary<string, double> Parametros = new Dictionary<string, double>();
    // shell_id -> angulo -> distancia -> mm nominales
    readonly Dictionary<string, SortedDictionary<double, SortedDictionary<double, double>>> penetracion =
        new Dictionary<string, SortedDictionary<double, SortedDictionary<double, double>>>();
    // shell_id -> [(distancia_m, velocidad_ms)] ordenado
    readonly Dictionary<string, List<(double x, double y)>> velocidades = new Dictionary<string, List<(double, double)>>();

    public DatosBalisticos(string carpeta)
    {
        foreach (var f in Filas(carpeta, "shells.csv"))
        {
            var p = new Proyectil
            {
                Id = Texto(f, "shell_id"), Tipo = Texto(f, "type"),
                Calibre_mm = Req(f, "caliber_mm"), Masa_kg = Req(f, "mass_kg"),
                DiametroNucleo_mm = Num(f, "core_diameter_mm"), MasaNucleo_kg = Num(f, "core_mass_kg"),
            };
            if (p.Tipo == "APCR" && (p.MasaNucleo_kg == null || p.DiametroNucleo_mm == null))
                throw new InvalidDataException($"shells.csv: {p.Id} es APCR y le falta core_mass_kg o core_diameter_mm");
            Proyectiles[p.Id] = p;
        }

        foreach (var f in Filas(carpeta, "materials.csv"))
        {
            Materiales[Texto(f, "id")] = (Req(f, "resistance"), Req(f, "spall"));
        }

        foreach (var f in Filas(carpeta, "parametros.csv"))
        {
            Parametros[Texto(f, "key")] = Req(f, "value");
        }

        foreach (var f in Filas(carpeta, "penetration.csv"))
        {
            var mm = Num(f, "penetration_mm");
            if (mm == null) continue;   // celda vacia en la fuente: ese angulo no esta tabulado
            string id = Texto(f, "shell_id");
            if (!penetracion.TryGetValue(id, out var porAngulo))
                penetracion[id] = porAngulo = new SortedDictionary<double, SortedDictionary<double, double>>();
            double ang = Req(f, "angle_deg");
            if (!porAngulo.TryGetValue(ang, out var porDistancia))
                porAngulo[ang] = porDistancia = new SortedDictionary<double, double>();
            porDistancia[Req(f, "distance_m")] = mm.Value;
        }

        foreach (var f in Filas(carpeta, "velocity.csv"))
        {
            string id = Texto(f, "shell_id");
            if (!velocidades.TryGetValue(id, out var pares)) velocidades[id] = pares = new List<(double, double)>();
            pares.Add((Req(f, "distance_m"), Req(f, "velocity_ms")));
        }
        foreach (var pares in velocidades.Values) pares.Sort();
    }

    public Proyectil Datos(string id) =>
        Proyectiles.TryGetValue(id, out var p) ? p : throw new KeyNotFoundException($"shells.csv: no existe {id}");

    // Interpola en [(x, y)] ordenada, extrapolando con el tramo extremo.
    static (double valor, bool extrapolado) Interp(IList<(double x, double y)> pares, double x)
    {
        if (pares.Count == 1) return (pares[0].y, x != pares[0].x);
        int i = 1;
        while (i < pares.Count - 1 && x > pares[i].x) i++;
        var (x0, y0) = pares[i - 1];
        var (x1, y1) = pares[i];
        return (y0 + (y1 - y0) * (x - x0) / (x1 - x0), !(pares[0].x <= x && x <= pares[pares.Count - 1].x));
    }

    // mm nominales perforables, primero en distancia y luego en angulo.
    public (double mm, bool extrapolado) Nominal(string id, double distancia_m, double angulo_deg)
    {
        if (!penetracion.TryGetValue(id, out var porAngulo))
            throw new KeyNotFoundException($"penetration.csv: no hay penetraciones de {id}");
        var filas = porAngulo.Select(a => (a.Key, Interp(a.Value.Select(d => (d.Key, d.Value)).ToList(), distancia_m))).ToList();
        var r = Interp(filas.Select(f => (f.Key, f.Item2.valor)).ToList(), angulo_deg);
        return (r.valor, r.extrapolado || filas.Any(f => f.Item2.extrapolado));
    }

    // Velocidad de impacto, Pasada la tabla se recorta al ultimo valor, la recta llegaria a dar velocidades negativas
    public (double ms, bool extrapolado) Velocidad(string id, double distancia_m)
    {
        if (!velocidades.TryGetValue(id, out var pares))
            throw new KeyNotFoundException($"velocity.csv: no hay velocidades de {id}");
        var r = Interp(pares, distancia_m);
        return r.valor <= 0 ? (pares[pares.Count - 1].y, true) : r;
    }

    // Exponente de De Marre (P proporcional a v^n) en el tramo a 0 grados que contiene distancia_m;
    // fuera de rango, el tramo extremo
    public double Exponente(string id, double distancia_m)
    {
        if (!penetracion.TryGetValue(id, out var porAngulo) || !porAngulo.TryGetValue(0, out var a0) || a0.Count < 2)
            throw new InvalidDataException($"{id}: el exponente de De Marre necesita dos distancias con penetracion a 0 grados");
        var filas = a0.ToList();
        int i = 1;
        while (i < filas.Count - 1 && distancia_m > filas[i].Key) i++;
        double d0 = filas[i - 1].Key, p0 = filas[i - 1].Value, d1 = filas[i].Key, p1 = filas[i].Value;
        double v0 = Velocidad(id, d0).ms, v1 = Velocidad(id, d1).ms;
        if (v0 == v1 || p0 == p1)
            throw new InvalidDataException($"{id}: entre {d0} y {d1} m no cambia la velocidad o la penetracion; no se puede medir el exponente de De Marre");
        return Math.Log(p0 / p1) / Math.Log(v0 / v1);
    }

    // lectura de los CSV

    static List<Dictionary<string, string>> Filas(string carpeta, string nombre)
    {
        var lineas = File.ReadAllLines(Path.Combine(carpeta, nombre)).Where(l => l.Trim().Length > 0).ToList();
        var cabecera = Campos(lineas[0]);
        var filas = new List<Dictionary<string, string>>();
        foreach (var l in lineas.Skip(1))
        {
            var c = Campos(l);
            var f = new Dictionary<string, string> { ["~fichero"] = nombre };
            for (int i = 0; i < cabecera.Count; i++) f[cabecera[i]] = i < c.Count ? c[i] : "";
            filas.Add(f);
        }
        return filas;
    }

    // pasar las comillas
    static List<string> Campos(string linea)
    {
        var r = new List<string>();
        var sb = new StringBuilder();
        bool comillas = false;
        foreach (char ch in linea)
        {
            if (ch == '"') comillas = !comillas;
            else if (ch == ',' && !comillas) { r.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        r.Add(sb.ToString());
        return r;
    }

    static string Texto(Dictionary<string, string> f, string col)
    {
        if (!f.TryGetValue(col, out var s)) throw new InvalidDataException($"{f["~fichero"]}: falta la columna {col}");
        s = s.Trim();
        return s.Length > 0 ? s : throw new InvalidDataException($"{f["~fichero"]}: {col} vacio en una fila");
    }

    // Coma decimal (parametros.csv, shells.csv...) o punto
    static double? Num(Dictionary<string, string> f, string col)
    {
        if (!f.TryGetValue(col, out var s)) throw new InvalidDataException($"{f["~fichero"]}: falta la columna {col}");
        s = s.Trim();
        return s.Length == 0 ? (double?)null : double.Parse(s.Replace(',', '.'), CultureInfo.InvariantCulture);
    }

    static double Req(Dictionary<string, string> f, string col) =>
        Num(f, col) ?? throw new InvalidDataException($"{f["~fichero"]}: {col} vacio en la fila de {f.Values.Skip(1).FirstOrDefault()}");
}
