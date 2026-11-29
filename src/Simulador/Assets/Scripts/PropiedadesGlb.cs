using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

// Lee las propiedades personalizadas de Blender (extras de cada nodo) directamente del .glb,
// igual que tools/validate_glb.py (#7). glTFast no las pasa a los GameObjects sin su Add-on API.
public static class PropiedadesGlb
{
    [Serializable]
    public class Extras
    {
        public float Thickness_mm;      // solo ARM_*
        public string Armour_Material;
        public string Module_Type;      // solo MOD_*
        public float Health;            // solo MOD_*
    }

    [Serializable] class Nodo { public string name; public Extras extras; }
    [Serializable] class Gltf { public Nodo[] nodes; }

    // Nombre del nodo -> propiedades. Los nodos sin Armour_Material (Empty, Plane...) no entran.
    public static Dictionary<string, Extras> Leer(string ruta)
    {
        var b = File.ReadAllBytes(ruta);
        if (BitConverter.ToUInt32(b, 0) != 0x46546C67) throw new InvalidDataException($"{ruta} no es un .glb");
        int largo = BitConverter.ToInt32(b, 12);   // el primer chunk es el JSON
        var gltf = JsonUtility.FromJson<Gltf>(Encoding.UTF8.GetString(b, 20, largo));
        var d = new Dictionary<string, Extras>();
        foreach (var n in gltf.nodes)
            if (n.extras != null && !string.IsNullOrEmpty(n.extras.Armour_Material)) d[n.name] = n.extras;
        return d;
    }
}
