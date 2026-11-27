using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Visor de la linea temporal de disparo.py (§7). Lee el JSON tal cual sale de:
//   python tools/disparo.py --out "..\L1U (BB)\Assets\disparo.json"
// y lo reproduce con el tiempo no uniforme de §7.2: aproximacion, perforacion de la primera capa e interior.
public class VisorDisparo : MonoBehaviour
{
    public TextAsset json;
    public Transform tanque;   // raiz del Pz IV H importado

    [Header("Duracion en pantalla, s (§7.2)")]
    public float aproximacion = 1.5f;
    public float perforacion = 1.5f;
    public float interior = 2f;
    public float espera = 1f;
    public float metrosAproximacion = 5f;

    [Header("Reproduccion")]
    public bool pausa;
    [Range(0, 1)] public float avance;

    [Serializable] class Meta { public float[] direction; public double impact_velocity_ms; }
    [Serializable] class Ev { public string type; public double t_s; public int ray_id; public string @object; public float[] pos; public int n_fragments; public bool out_of_service; }
    [Serializable] class Capa { public string[] objects; }
    [Serializable] class Disparo { public Meta meta; public Ev[] events; public Capa[] layers; }

    struct Punto { public double t; public Vector3 p; public Punto(double t, Vector3 p) { this.t = t; this.p = p; } }

    readonly Dictionary<int, List<Punto>> rayos = new();
    readonly Dictionary<string, List<(double t, bool fuera)>> golpes = new();
    readonly Dictionary<Renderer, string> piezas = new();
    readonly Dictionary<Renderer, int> estado = new();   // 0 intacto, 1 tocado, 2 fuera de servicio
    Material intacto, tocado, fuera;
    Mesh lineas;
    Transform punta;
    double tAprox, tPerf, tFin;

    // Ejes de Blender (Z arriba) a Unity tal como los convierte glTFast.
    // Comprobado el 21/11: el impacto de referencia cae en la placa frontal, delante del conductor.
    static Vector3 U(float[] b) => new Vector3(-b[0], b[2], -b[1]);

    IEnumerator Start()
    {
        // El tanque se carga al darle a Play (CargarVehiculo, #5): hay que esperar a que este entero.
        var carga = tanque.GetComponent<CargarVehiculo>();
        while (carga != null && !carga.listo) yield return null;

        var d = JsonUtility.FromJson<Disparo>(json.text);
        var ev = d.events;
        Vector3 dir = U(d.meta.direction);
        tAprox = metrosAproximacion / d.meta.impact_velocity_ms;
        tFin = ev[ev.Length - 1].t_s;
        tPerf = Array.Find(ev, e => e.ray_id == 0 && e.type == "perforation")?.t_s ?? tFin;

        // ponytail: un fragmento no dice de que fragment_spawn sale (§7.1). Se deduce de que disparo.py
        // numera los ray_id seguidos en orden de spawn; si eso cambia, salta el error de abajo.
        var spawns = new List<(int primero, int n, Punto p)>();
        int siguiente = 1;
        foreach (var e in ev)
        {
            var p = new Punto(e.t_s, U(e.pos));
            if (!rayos.TryGetValue(e.ray_id, out var r))
            {
                rayos[e.ray_id] = r = new List<Punto>();
                if (e.ray_id == 0) r.Add(new Punto(-tAprox, p.p - dir * metrosAproximacion));
                else
                {
                    var s = spawns.Find(x => e.ray_id >= x.primero && e.ray_id < x.primero + x.n);
                    if (s.n == 0) Debug.LogError($"Fragmento {e.ray_id} sin fragment_spawn");
                    else r.Add(s.p);
                }
            }
            r.Add(p);
            if (e.type == "fragment_spawn") { spawns.Add((siguiente, e.n_fragments, p)); siguiente += e.n_fragments; }
            if (e.type == "module_hit" || e.type == "detonation")
            {
                if (!golpes.TryGetValue(e.@object, out var g)) golpes[e.@object] = g = new();
                g.Add((e.t_s, e.out_of_service));
            }
        }

        // Rayos X (§7.2): blindaje al 20 % sin escribir profundidad, salvo la capa golpeada.
        var capa0 = new HashSet<string>(d.layers.Length > 0 ? d.layers[0].objects : new string[0]);
        var blindaje = Lit(new Color(0.6f, 0.65f, 0.7f, 0.2f), true);
        var placa = Lit(new Color(0.6f, 0.65f, 0.7f), false);
        intacto = Lit(new Color(0.8f, 0.8f, 0.8f), false);
        tocado = Lit(new Color(1f, 0.6f, 0.1f), false);
        fuera = Lit(new Color(0.8f, 0.1f, 0.1f), false);
        foreach (var rd in tanque.GetComponentsInChildren<Renderer>())
        {
            var n = Nombre(rd.transform);
            if (n.StartsWith("ARM_")) rd.sharedMaterial = capa0.Contains(n) ? placa : blindaje;
            else if (n.StartsWith("MOD_")) { piezas[rd] = n; estado[rd] = 0; rd.sharedMaterial = intacto; }
        }

        var go = new GameObject("Rayos", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(tanque, false);
        go.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        lineas = new Mesh();
        go.GetComponent<MeshFilter>().sharedMesh = lineas;

        punta = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
        Destroy(punta.GetComponent<Collider>());
        punta.SetParent(tanque, false);
        punta.localScale = Vector3.one * 0.075f;   // calibre
        punta.GetComponent<Renderer>().sharedMaterial = Lit(Color.yellow, false);
    }

    void Update()
    {
        float total = aproximacion + perforacion + interior + espera;
        float s = pausa ? avance * total : Time.time % total;
        avance = s / total;
        double t = s < aproximacion ? -tAprox * (1 - s / aproximacion)
                 : s < aproximacion + perforacion ? tPerf * (s - aproximacion) / perforacion
                 : tPerf + (tFin - tPerf) * Math.Min(1.0, (s - aproximacion - perforacion) / interior);
        Dibujar(t);

        foreach (var kv in piezas)
        {
            int e = 0;
            if (golpes.TryGetValue(kv.Value, out var g))
                foreach (var (tg, f) in g) if (tg <= t) e = Math.Max(e, f ? 2 : 1);
            if (estado[kv.Key] != e)
            {
                estado[kv.Key] = e;
                kv.Key.sharedMaterial = e == 0 ? intacto : e == 1 ? tocado : fuera;
            }
        }
    }

    readonly List<Vector3> v = new();
    readonly List<Color> c = new();
    readonly List<int> idx = new();

    // Cada rayo es una polilinea que crece hasta el instante t.
    void Dibujar(double t)
    {
        v.Clear(); c.Clear(); idx.Clear();
        foreach (var kv in rayos)
        {
            var r = kv.Value;
            var col = kv.Key == 0 ? Color.yellow : new Color(1f, 0.5f, 0f, 0.6f);
            for (int i = 1; i < r.Count && r[i - 1].t <= t; i++)
            {
                double dt = r[i].t - r[i - 1].t;
                float k = dt > 0 ? (float)Math.Min(1.0, (t - r[i - 1].t) / dt) : 1f;
                idx.Add(v.Count); v.Add(r[i - 1].p); c.Add(col);
                idx.Add(v.Count); v.Add(Vector3.Lerp(r[i - 1].p, r[i].p, k)); c.Add(col);
                if (kv.Key == 0) punta.localPosition = v[^1];
            }
        }
        lineas.Clear();
        lineas.SetVertices(v);
        lineas.SetColors(c);
        lineas.SetIndices(idx, MeshTopology.Lines, 0);
    }

    static Material Lit(Color c, bool transparente)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = c };
        if (transparente)
        {
            m.SetFloat("_Surface", 1);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        return m;
    }

    // glTFast puede colgar la malla de un hijo; el nombre que cuenta es el del nodo del glb.
    static string Nombre(Transform t)
    {
        for (; t != null; t = t.parent)
            if (t.name.StartsWith("ARM_") || t.name.StartsWith("MOD_")) return t.name;
        return "";
    }
}
