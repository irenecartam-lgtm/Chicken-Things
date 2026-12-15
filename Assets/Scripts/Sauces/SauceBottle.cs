using System.Collections.Generic;
using UnityEngine;

// Bote de salsa que flota y gira: es lo que deja caer un enemigo al morir (sustituye a las bolitas).
// El modelo se construye por codigo (cuerpo, hombros, cuello, tapon y etiqueta), no hace falta ningun archivo 3D.
// Cada bote lleva el color de una de las salsas del juego. Al recogerlo suma su "value" al contador de SauceInventory.
// Lo crea DeathDebris.Burst() con SauceBottle.Create(...).
public class SauceBottle : MonoBehaviour
{
    [Header("Movimiento")]
    public float spinSpeed = 90f;      // grados por segundo
    public float bobHeight = 0.05f;
    public float bobSpeed = 2.2f;
    public float tilt = 12f;

    private Transform visual;
    private float phase;
    private Vector3 visualBase;

    // Si en Assets/Resources hay un modelo llamado "ketchup_bottle" (el .glb del bote de ketchup), se usa ese.
    // Si no esta, se usa el bote que se construye por codigo.
    private const string ModelResourceName = "ketchup_bottle";
    // El bote de ketchup del .glb viene colocado con el tapon hacia abajo: se da la vuelta. Pon false si lo ves al reves.
    public static bool flipModel = true;

    private static GameObject modelPrefab;
    private static bool modelChecked;
    private static Quaternion modelRotation = Quaternion.identity;
    private static float modelFit = 1f;
    private static Vector3 modelOffset;

    private static Mesh bodyMesh, capMesh, labelMesh;
    private static readonly Dictionary<Color, Material> bodyMaterials = new Dictionary<Color, Material>();
    private static Material capMaterial, labelMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        bodyMesh = capMesh = labelMesh = null;
        modelPrefab = null;
        modelChecked = false;
        loggedGround = false;
        bodyMaterials.Clear();
        capMaterial = labelMaterial = null;
    }

    // Crea un bote con su recogida (DebrisPickup) ya puesta. "from" es donde nace (el enemigo) y "to" donde se queda flotando.
    public static GameObject Create(Vector3 from, Vector3 to, Color color, float size, int value)
    {
        GameObject root = new GameObject("BoteSalsa");
        root.transform.position = to;

        GameObject vis = new GameObject("Modelo");
        vis.transform.SetParent(root.transform, false);
        vis.transform.localScale = Vector3.one * size;

        if (!TryAddModel(vis.transform))
        {
            // Sin modelo 3D: bote hecho por codigo, del color de una salsa.
            EnsureAssets();
            vis.transform.localPosition = Vector3.zero;   // la base del bote queda en el punto de recogida (casi pegada al suelo)

            AddPart(vis.transform, "Cuerpo", bodyMesh, GetBodyMaterial(color));
            AddPart(vis.transform, "Tapon", capMesh, capMaterial);
            AddPart(vis.transform, "Etiqueta", labelMesh, labelMaterial);
        }

        SauceBottle bottle = root.AddComponent<SauceBottle>();
        bottle.visual = vis.transform;
        bottle.visualBase = vis.transform.localPosition;
        bottle.phase = Random.value * 6.28f;

        DebrisPickup pickup = root.AddComponent<DebrisPickup>();
        pickup.value = Mathf.Max(1, value);
        pickup.Launch(from, to);

        return root;
    }

    // Pone una copia del modelo 3D dentro de "parent", centrada y escalada para que su lado mas largo mida 1 (luego "size" lo escala).
    private static bool TryAddModel(Transform parent)
    {
        if (!modelChecked)
        {
            modelChecked = true;
            modelPrefab = Resources.Load<GameObject>(ModelResourceName);
            if (modelPrefab != null) { MeasureModel(); Debug.Log("[SauceBottle] Usando el modelo 3D ketchup_bottle (tapon arriba: " + (flipModel ? "dado la vuelta" : "tal cual") + ")."); }
            else Debug.Log("[SauceBottle] No hay Assets/Resources/" + ModelResourceName + ": se usa el bote hecho por codigo.");
        }

        if (modelPrefab == null) return false;

        GameObject inst = Object.Instantiate(modelPrefab, parent);
        inst.name = "ModeloBote";
        inst.transform.localRotation = modelRotation;
        inst.transform.localScale = Vector3.one * modelFit;
        inst.transform.localPosition = -modelOffset * modelFit;

        foreach (Collider c in inst.GetComponentsInChildren<Collider>()) Object.Destroy(c);
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        return true;
    }

    // Mide el modelo una vez: lo endereza si viene tumbado, calcula su centro y cuanto hay que escalarlo.
    private static void MeasureModel()
    {
        GameObject tmp = Object.Instantiate(modelPrefab, Vector3.zero, Quaternion.identity);

        // Puntos (esquinas de la caja de cada malla) en el espacio del modelo, sin girar.
        List<Vector3> pts = new List<Vector3>();
        foreach (MeshFilter mf in tmp.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                pts.Add(m.MultiplyPoint3x4(corner));
            }
        }
        foreach (SkinnedMeshRenderer sm in tmp.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Bounds mb = sm.localBounds;
            Matrix4x4 m = sm.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                pts.Add(m.MultiplyPoint3x4(corner));
            }
        }

        tmp.SetActive(false);
        Object.Destroy(tmp);

        if (pts.Count == 0) { modelRotation = Quaternion.identity; modelFit = 1f; modelOffset = Vector3.zero; return; }

        Vector3 size = BoundsOf(pts, Quaternion.identity).size;

        modelRotation = Quaternion.identity;
        if (size.y < Mathf.Max(size.x, size.z) * 0.9f)
            modelRotation = size.x >= size.z ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 0f);

        if (flipModel) modelRotation = Quaternion.Euler(180f, 0f, 0f) * modelRotation;

        Bounds b = BoundsOf(pts, modelRotation);
        float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        modelFit = longest > 0.0001f ? 1f / longest : 1f;
        modelOffset = new Vector3(b.center.x, b.min.y, b.center.z);   // centrado en horizontal y con la base en y = 0
    }

    private static Bounds BoundsOf(List<Vector3> pts, Quaternion rot)
    {
        Bounds b = new Bounds(rot * pts[0], Vector3.zero);
        for (int i = 1; i < pts.Count; i++) b.Encapsulate(rot * pts[i]);
        return b;
    }

    private static void AddPart(Transform parent, string name, Mesh mesh, Material mat)
    {
        GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static bool loggedGround;

    // UNICO sitio donde se calcula la altura del suelo para los botes (lo usa DeathDebris al soltarlos).
    // Lanza un rayo hacia abajo desde "fromY" e ignora arboles, enemigos, jugador, otros botes y bolas de fuego.
    public static bool TryGroundY(Vector3 xz, float fromY, out float groundY)
    {
        groundY = 0f;
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(xz.x, fromY, xz.z), Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;

        foreach (RaycastHit h in hits)
        {
            Collider c = h.collider;
            if (c.GetComponentInParent<EnemyHealth>() != null) continue;
            if (c.GetComponentInParent<PlayerController>() != null) continue;
            if (c.GetComponentInParent<SauceBottle>() != null) continue;
            if (c.GetComponentInParent<BossFireball>() != null) continue;
            if (c.transform.root.name == "Decoracion" || (c.transform.parent != null && c.transform.parent.name == "Decoracion")) continue;
            if (h.distance < best) { best = h.distance; groundY = h.point.y; found = true; }
        }

        if (found && !loggedGround)
        {
            loggedGround = true;
            Debug.Log($"[SauceBottle] Suelo detectado en y={groundY:0.00} (rayo desde y={fromY:0.00}).");
        }
        return found;
    }

    private void Update()
    {
        if (visual == null) return;


        float t = Time.time * bobSpeed + phase;
        visual.localPosition = visualBase + Vector3.up * ((Mathf.Sin(t) * 0.5f + 0.5f) * bobHeight);   // solo sube desde el suelo, nunca se hunde
        visual.localRotation = Quaternion.Euler(tilt, Time.time * spinSpeed + phase * 57f, Mathf.Sin(t * 0.7f) * 4f);
    }

    // ------------------------------------------------------------------ Modelo

    private static void EnsureAssets()
    {
        if (bodyMesh != null) return;

        // Perfil (radio, altura) del bote, de 0 a ~0.8 de alto. Se gira alrededor del eje Y.
        bodyMesh = Lathe(new[]
        {
            new Vector2(0f, 0f),
            new Vector2(0.19f, 0f),
            new Vector2(0.24f, 0.025f),
            new Vector2(0.26f, 0.09f),
            new Vector2(0.26f, 0.5f),
            new Vector2(0.245f, 0.58f),
            new Vector2(0.19f, 0.66f),
            new Vector2(0.12f, 0.71f),
            new Vector2(0.095f, 0.75f),
            new Vector2(0.095f, 0.8f)
        }, 24, true, "BoteCuerpo");

        capMesh = Lathe(new[]
        {
            new Vector2(0f, 0.79f),
            new Vector2(0.125f, 0.79f),
            new Vector2(0.125f, 0.9f),
            new Vector2(0.1f, 0.94f),
            new Vector2(0f, 0.94f)
        }, 20, true, "BoteTapon");

        // Etiqueta: una banda fina pegada al cuerpo.
        labelMesh = Lathe(new[]
        {
            new Vector2(0.2625f, 0.2f),
            new Vector2(0.2625f, 0.44f)
        }, 24, false, "BoteEtiqueta");

        capMaterial = MakeLit(new Color(0.92f, 0.92f, 0.9f), 0.5f);
        labelMaterial = MakeLit(new Color(0.98f, 0.95f, 0.86f), 0.3f);
    }

    private static Material GetBodyMaterial(Color color)
    {
        if (bodyMaterials.TryGetValue(color, out Material m) && m != null) return m;

        m = MakeLit(color, 0.85f);

        // Un poco de brillo propio para que se vean de lejos entre los enemigos.
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", color * 0.35f);
        }

        bodyMaterials[color] = m;
        return m;
    }

    private static Material MakeLit(Color color, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material m = new Material(shader);
        m.color = color;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        return m;
    }

    // Pieza de revolucion. "startsAtBottom": el primer tramo es una tapa que debe mirar hacia abajo; si no, es una pared que mira hacia fuera.
    private static Mesh Lathe(Vector2[] profile, int segments, bool startsAtBottom, string name)
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();

        for (int i = 0; i < profile.Length; i++)
        {
            for (int j = 0; j <= segments; j++)
            {
                float a = Mathf.PI * 2f * j / segments;
                verts.Add(new Vector3(Mathf.Cos(a) * profile[i].x, profile[i].y, Mathf.Sin(a) * profile[i].x));
                uvs.Add(new Vector2(j / (float)segments, i / (float)(profile.Length - 1)));
            }
        }

        int stride = segments + 1;
        List<int> tris = new List<int>();
        for (int i = 0; i < profile.Length - 1; i++)
        {
            for (int j = 0; j < segments; j++)
            {
                int a = i * stride + j, b = a + 1, c = a + stride, d = c + 1;
                tris.Add(a); tris.Add(d); tris.Add(c);
                tris.Add(a); tris.Add(b); tris.Add(d);
            }
        }

        // Se comprueba el primer triangulo: tapa de abajo -> normal hacia abajo; pared -> normal hacia fuera. Si no, se da la vuelta.
        Vector3 p0 = verts[tris[0]], p1 = verts[tris[1]], p2 = verts[tris[2]];
        Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
        bool wrong;
        if (startsAtBottom)
        {
            wrong = n.y > 0f;
        }
        else
        {
            Vector3 centroid = (p0 + p1 + p2) / 3f;
            wrong = Vector3.Dot(n, new Vector3(centroid.x, 0f, centroid.z)) < 0f;
        }

        if (wrong)
        {
            for (int k = 0; k < tris.Count; k += 3)
            {
                int tmp = tris[k + 1];
                tris[k + 1] = tris[k + 2];
                tris[k + 2] = tmp;
            }
        }

        Mesh mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}