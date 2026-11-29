using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Con Play activo, muestra junto al raton las propiedades de la pieza (#8).
// Un boton alterna entre la vista exterior e interior
// Va en el mismo objeto que CargarVehiculo.
public class InfoPieza : MonoBehaviour
{
    public bool interior;

    readonly List<(Renderer r, Collider c)> blindaje = new(), modulos = new();
    Pieza actual;
    bool listo;

    IEnumerator Start()
    {
        var carga = GetComponent<CargarVehiculo>();
        while (!carga.listo) yield return null;

        // glTFast no crea colliders, sin ellos el rayo del raton no encuentra ninguna pieza.
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var p = mf.GetComponentInParent<Pieza>();
            if (p == null) continue;
            var c = mf.gameObject.AddComponent<MeshCollider>();
            c.sharedMesh = mf.sharedMesh;
            (p.name.StartsWith("ARM_") ? blindaje : modulos).Add((mf.GetComponent<Renderer>(), c));
        }
        listo = true;
        Aplicar();
    }

    // Lo que no se ve tampoco se puede señalar, se apagan a la vez el renderer y el collider.
    void Aplicar()
    {
        foreach (var (r, c) in blindaje) { r.enabled = !interior; c.enabled = !interior; }
        foreach (var (r, c) in modulos) { r.enabled = interior; c.enabled = interior; }
    }

    void Update()
    {
        actual = null;
        var cam = Camera.main;
        if (!listo || cam == null || Mouse.current == null) return;
        if (Physics.Raycast(cam.ScreenPointToRay(Mouse.current.position.ReadValue()), out var h))
            actual = h.collider.GetComponentInParent<Pieza>();
    }

    void OnGUI()
    {
        if (!listo) return;
        if (GUI.Button(new Rect(10, 10, 220, 30), interior ? "Vista interior (modulos)" : "Vista exterior (blindaje)"))
        {
            interior = !interior;
            Aplicar();
        }

        if (actual == null) return;
        var e = actual.propiedades;
        string texto = actual.name.StartsWith("ARM_")
            ? $"{actual.name}\n{e.Thickness_mm} mm · {e.Armour_Material}"
            : $"{actual.name}\n{e.Module_Type} · Health {e.Health} · {e.Armour_Material}";
        var m = Event.current.mousePosition;
        GUI.Box(new Rect(m.x + 16, m.y + 16, 300, 44), texto);
    }
}
