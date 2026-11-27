using System.IO;
using GLTFast;
using UnityEngine;

// Carga un .glb del repositorio al darle a Play, sin copiarlo a Assets/ (#5): models/ y data/
// existen una sola vez. Las rutas son relativas a la raiz del repositorio; el proyecto vive en src/Simulador/.
public class CargarVehiculo : MonoBehaviour
{
    public string fichero = "models/Pz IV H.glb";
    [HideInInspector] public bool listo;
    GltfImport gltf;

    // ponytail: solo vale en el editor; en una build Application.dataPath cambia y habra que copiar
    // models/ y data/ a StreamingAssets (E5).
    public static string Raiz => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));

    async void Start()
    {
        string ruta = Path.Combine(Raiz, fichero);
        if (!File.Exists(ruta)) { Debug.LogError($"No existe {ruta}"); return; }
        gltf = new GltfImport();
        if (await gltf.LoadFile(ruta) && await gltf.InstantiateMainSceneAsync(transform)) listo = true;
        else Debug.LogError($"glTFast no ha podido cargar {ruta}");
    }

    void OnDestroy() => gltf?.Dispose();
}
