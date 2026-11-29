using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Comprobacion de #11 desde el menu Simulador > Comprobar tablas
// Comprobacion de menu porque aun no esta el Test Runner, con #10 pasa a ser una prueba automatica
static class ComprobarTablas
{
    [MenuItem("Simulador/Comprobar tablas (#11)")]
    static void Comprobar()
    {
        var d = new DatosBalisticos(Path.Combine(CargarVehiculo.Raiz, "data"));
        const string pzgr39 = "PzGr39_75_L48";
        Exigir(d.Nominal(pzgr39, 500, 0) == (123.0, false), "penetracion tabulada del PzGr. 39 a 500 m y 0 grados: 123 mm");
        Exigir(d.Velocidad(pzgr39, 500) == (691.0, false), "velocidad tabulada del PzGr. 39 a 500 m: 691 m/s");
        Exigir(Math.Round(d.Exponente(pzgr39, 300), 3) == 1.415, "exponente de De Marre del PzGr. 39 de 100 a 500 m: 1,415");
        Exigir(d.Datos("PzGr40_75_L48").MasaPenetrador_kg == 0.85, "el PzGr. 40 (APCR) penetra con el nucleo: 0,85 kg");
        Debug.Log($"Tablas OK: {d.Proyectiles.Count} proyectiles, {d.Materiales.Count} materiales, {d.Parametros.Count} parametros");
    }

    static void Exigir(bool ok, string que)
    {
        if (!ok) throw new Exception("No se cumple: " + que);
    }
}
