using System.Collections.Generic;
using UnityEngine;

// Zonas que frenan al jugador sin ser solidas: arbustos, guisantes... Se pueden atravesar, pero se va mas lento.
// No usa colliders (asi no molesta a las balas, a los enemigos ni a las comprobaciones de suelo): es una lista de
// "manchas" con posicion, radio y factor de velocidad. MapDecorator las registra y PlayerController pregunta por ellas.
public static class SlowPatch
{
    private struct Patch
    {
        public Transform t;
        public float radius;
        public float height;
        public float factor;
    }

    private static readonly List<Patch> patches = new List<Patch>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        patches.Clear();
        logged = false;
    }

    // radius = hasta donde frena (en horizontal), height = altura del objeto (si saltas por encima, no frena),
    // factor = multiplicador de velocidad (0.5 = a la mitad).
    public static void Register(Transform t, float radius, float height, float factor)
    {
        patches.Add(new Patch { t = t, radius = radius, height = height, factor = factor });
    }

    // Multiplicador de velocidad para un jugador con los pies en "feet": 1 = sin frenar. Si hay varios, manda el que mas frena.
    private static bool logged;

    public static float FactorAt(Vector3 feet)
    {
        if (!logged)
        {
            logged = true;
            Debug.Log("[SlowPatch] Zonas que frenan registradas: " + patches.Count);
        }

        float result = 1f;

        for (int i = patches.Count - 1; i >= 0; i--)
        {
            Patch p = patches[i];
            if (p.t == null)
            {
                patches[i] = patches[patches.Count - 1];   // objeto destruido: se quita de la lista
                patches.RemoveAt(patches.Count - 1);
                continue;
            }

            Vector3 pos = p.t.position;
            float dx = feet.x - pos.x, dz = feet.z - pos.z;
            if (dx * dx + dz * dz > p.radius * p.radius) continue;
            if (feet.y > pos.y + p.height) continue;   // vas por encima (saltando)

            if (p.factor < result) result = p.factor;
        }

        return result;
    }
}