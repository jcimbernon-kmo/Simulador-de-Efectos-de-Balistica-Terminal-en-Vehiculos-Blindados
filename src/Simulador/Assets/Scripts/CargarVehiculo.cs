using System.IO;
using GLTFast;
using UnityEngine;

//Carga el .glb del repositorio al darle a Play
public class CargarVehiculo : MonoBehaviour
{
    public string fichero = "models/Pz IV H.glb";
    [HideInInspector] public bool listo;
    GltfImport gltf;

    public static string Raiz => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));

    async void Start()
    {
        string ruta = Path.Combine(Raiz, fichero);
        if (!File.Exists(ruta)) { Debug.LogError($"No existe {ruta}"); return; }
        gltf = new GltfImport();
        if (!(await gltf.LoadFile(ruta) && await gltf.InstantiateMainSceneAsync(transform)))
        {
            Debug.LogError($"glTFast no ha podido cargar {ruta}");
            return;
        }

        // glTFast no conserva las propiedades de Blender: se leen del .glb y se cuelgan de cada pieza (#7).
        var props = PropiedadesGlb.Leer(ruta);
        int arm = 0, mod = 0;
        foreach (var t in GetComponentsInChildren<Transform>())
        {
            if (!t.name.StartsWith("ARM_") && !t.name.StartsWith("MOD_")) continue;
            if (!props.TryGetValue(t.name, out var e)) { Debug.LogWarning($"{t.name} no tiene propiedades en {fichero}"); continue; }
            t.gameObject.AddComponent<Pieza>().propiedades = e;
            if (t.name.StartsWith("ARM_")) arm++; else mod++;
        }
        Debug.Log($"{fichero}: {arm} piezas ARM_ y {mod} MOD_ con propiedades");
        listo = true;
    }

    void OnDestroy() => gltf?.Dispose();
}
