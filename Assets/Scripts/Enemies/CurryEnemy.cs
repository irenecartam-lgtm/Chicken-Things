using System.Collections.Generic;
using UnityEngine;

// POLLO AL CURRY: enemigo que se construye entero por codigo (no hace falta prefab ni modelo 3D).
// Un cuenco de ceramica con curry humeante, trozos de pollo, patata y hojas de cilantro. Sin cara: es un plato real.
// Avanza en ZIGZAG (diagonales a izquierda y derecha), asi que es mas dificil apuntarle que a los demas.
// Es un EnemyChaser con el zigzag activado, por eso ya funciona con miel, queso, fuego, StuckRescue, barra de vida, etc.
// WaveSpawner lo crea con CurryEnemy.Create(posicion) a partir de la oleada 5.
public class CurryEnemy : MonoBehaviour
{
    private const float HalfHeight = 0.7f;
    private const float ModelScale = 1.1f;

    private Transform model;
    private Transform[] chunks;
    private Vector3[] chunkStart;
    private Rigidbody rb;
    private float phase;

    // Crea el enemigo ya montado y lo coloca en "position".
    public static GameObject Create(Vector3 position)
    {
        GameObject root = new GameObject("PolloAlCurry");
        root.SetActive(false);     // las vidas y los colores se leen en Awake: se configura todo antes de activarlo
        root.transform.position = position;

        // Cuerpo fisico: capsula centrada en el objeto (igual que el resto de enemigos de tierra).
        CapsuleCollider col = root.AddComponent<CapsuleCollider>();
        col.radius = 0.7f;
        col.height = HalfHeight * 2f;
        col.center = Vector3.zero;

        Rigidbody body = root.AddComponent<Rigidbody>();
        body.mass = 1.5f;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        CurryEnemy self = root.AddComponent<CurryEnemy>();
        self.BuildModel();

        // Restos al morir: manchas de curry.
        DeathDebris debris = root.AddComponent<DeathDebris>();
        debris.pieceCount = 14;
        debris.useEnemyColor = false;
        debris.fallbackColor = new Color(0.9f, 0.55f, 0.1f);

        EnemyHealth health = root.AddComponent<EnemyHealth>();
        health.maxHealth = 5;
        health.scoreOnDeath = 100;

        EnemyChaser chaser = root.AddComponent<EnemyChaser>();
        chaser.speed = 5f;
        chaser.acceleration = 25f;
        chaser.turnSpeed = 12f;
        chaser.zigzagAngle = 50f;
        chaser.zigzagPeriod = 1.1f;
        chaser.damageAmount = 1;

        root.SetActive(true);
        return root;
    }

    // ------------------------------------------------------------------ Modelo

    // ---- Modelo 3D propio (opcional) ----
    // Si en Assets/Resources hay un modelo llamado "pollo_curry" (.fbx o .glb), se usa ese en vez del plato hecho por codigo.
    private const string ModelResourceName = "pollo_curry";
    private const float ModelTargetHeight = 1.3f;   // alto del modelo 3D en metros
    private const float ModelMaxWidth = 1.7f;     // si el modelo es muy ancho, se reduce hasta que quepa
    private const float ModelYawOffset = 0f;      // grados: gira el modelo si mira hacia un lado (prueba 90, 180 o -90)

    // Pone el modelo 3D con los pies en el suelo y centrado. Devuelve false si no hay modelo en Resources.
    private bool TryBuildFromModel()
    {
        GameObject prefab = Resources.Load<GameObject>(ModelResourceName);
        if (prefab == null) return false;

        // Mide el modelo con una copia temporal (esquinas de la caja de cada malla).
        GameObject tmp = Instantiate(prefab, Vector3.zero, Quaternion.identity);
        List<Vector3> pts = new List<Vector3>();
        foreach (MeshFilter mf in tmp.GetComponentsInChildren<MeshFilter>())
            AddCorners(pts, mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(), mf.sharedMesh != null, mf.transform.localToWorldMatrix);
        foreach (SkinnedMeshRenderer sm in tmp.GetComponentsInChildren<SkinnedMeshRenderer>())
            AddCorners(pts, sm.localBounds, true, sm.transform.localToWorldMatrix);
        tmp.SetActive(false);
        Destroy(tmp);

        if (pts.Count == 0) return false;

        Bounds b = new Bounds(pts[0], Vector3.zero);
        for (int i = 1; i < pts.Count; i++) b.Encapsulate(pts[i]);

        float fit = ModelTargetHeight / Mathf.Max(0.0001f, b.size.y);
        float width = Mathf.Max(b.size.x, b.size.z) * fit;
        if (width > ModelMaxWidth) fit *= ModelMaxWidth / width;

        model = new GameObject("Modelo").transform;
        model.SetParent(transform, false);
        model.localPosition = new Vector3(0f, -HalfHeight, 0f);   // los pies donde acaba la capsula
        model.localRotation = Quaternion.Euler(0f, ModelYawOffset, 0f);

        GameObject inst = Instantiate(prefab, model);
        inst.name = "ModeloCurry";
        inst.transform.localScale = Vector3.one * fit;
        inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z) * fit;

        foreach (Collider c in inst.GetComponentsInChildren<Collider>()) Destroy(c);   // la fisica es solo la capsula del cuerpo

        chunks = new Transform[0];
        chunkStart = new Vector3[0];
        phase = Random.value * 6.28f;
        return true;
    }

    private static void AddCorners(List<Vector3> pts, Bounds mb, bool valid, Matrix4x4 m)
    {
        if (!valid) return;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            pts.Add(m.MultiplyPoint3x4(corner));
        }
    }

    private void BuildModel()
    {
        if (TryBuildFromModel()) return;

        Random.State saved = Random.state;
        Random.InitState(Random.Range(0, 100000));

        model = new GameObject("Modelo").transform;
        model.SetParent(transform, false);
        model.localPosition = new Vector3(0f, -HalfHeight, 0f);
        model.localScale = Vector3.one * ModelScale;

        // Las texturas son en tonos de gris y el color va en el material: asi el parpadeo blanco al recibir un disparo se nota.
        Texture2D speckle = MakeSpeckleTexture(0.78f, 0.12f, 91);
        Texture2D sauce = MakeSauceTexture();

        Material ceramic = MakeLit(new Color(0.93f, 0.91f, 0.85f), 0.75f, null);
        Material curry = MakeLit(new Color(0.9f, 0.52f, 0.1f), 0.85f, sauce);
        Material chicken = MakeLit(new Color(0.96f, 0.8f, 0.55f), 0.3f, speckle);
        Material roasted = MakeLit(new Color(0.8f, 0.5f, 0.2f), 0.3f, speckle);
        Material potato = MakeLit(new Color(0.97f, 0.78f, 0.35f), 0.25f, speckle);
        Material herb = MakeLit(new Color(0.22f, 0.5f, 0.15f), 0.4f, null);
        Material cream = MakeLit(new Color(0.98f, 0.95f, 0.85f), 0.7f, null);

        // Cuenco de ceramica (pieza de revolucion) y la superficie del curry.
        Mesh bowl = BuildBowlMesh();
        Part(bowl, ceramic, Vector3.zero, Vector3.one, Quaternion.identity);
        Part(BuildCurrySurface(0.6f), curry, new Vector3(0f, 0.5f, 0f), Vector3.one, Quaternion.identity);

        // Trozos de pollo (unos mas tostados), de patata y alguna hoja de cilantro.
        List<Transform> list = new List<Transform>();
        List<Vector3> starts = new List<Vector3>();
        const int pieces = 9;
        for (int i = 0; i < pieces; i++)
        {
            float a = i / (float)pieces * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
            float r = i == 0 ? 0.08f : Random.Range(0.22f, 0.4f);
            Vector3 pos = new Vector3(Mathf.Cos(a) * r, 0.52f, Mathf.Sin(a) * r);

            bool isPotato = i % 4 == 3;
            Material mat = isPotato ? potato : (i % 3 == 0 ? roasted : chicken);
            Vector3 size = isPotato
                ? new Vector3(0.2f, 0.17f, 0.2f)
                : new Vector3(Random.Range(0.28f, 0.36f), Random.Range(0.17f, 0.22f), Random.Range(0.22f, 0.3f));

            Mesh lump = BuildLump(isPotato ? 0.12f : 0.3f, Random.Range(0, 1000));
            Transform t = Part(lump, mat, pos, size, Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 360f), Random.Range(-15f, 15f)));
            list.Add(t);
            starts.Add(pos);
        }

        for (int i = 0; i < 7; i++)
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(0.05f, 0.45f);
            Part(BuildLump(0.2f, Random.Range(0, 1000)), herb,
                 new Vector3(Mathf.Cos(a) * r, 0.7f, Mathf.Sin(a) * r),
                 new Vector3(0.14f, 0.012f, 0.09f),
                 Quaternion.Euler(Random.Range(-12f, 12f), Random.Range(0f, 360f), Random.Range(-12f, 12f)));
        }

        // Un hilo de nata por encima.
        Part(BuildLump(0.15f, 7), cream, new Vector3(-0.1f, 0.585f, 0.12f), new Vector3(0.36f, 0.035f, 0.1f), Quaternion.Euler(0f, 25f, 0f));

        chunks = list.ToArray();
        chunkStart = starts.ToArray();
        phase = Random.value * 6.28f;

        Random.state = saved;
    }

    private Transform Part(Mesh mesh, Material mat, Vector3 localPos, Vector3 scale, Quaternion rot)
    {
        GameObject go = new GameObject("Pieza", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(model, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;

        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    // ---------------------------------------------------------------- Mallas

    // Cuenco: perfil (radio, altura) girado alrededor del eje Y. Pie, pared exterior, borde redondeado y pared interior.
    private static Mesh BuildBowlMesh()
    {
        Vector2[] profile =
        {
            new Vector2(0f, 0f),
            new Vector2(0.28f, 0f),
            new Vector2(0.31f, 0.025f),
            new Vector2(0.33f, 0.07f),
            new Vector2(0.4f, 0.14f),
            new Vector2(0.52f, 0.25f),
            new Vector2(0.63f, 0.38f),
            new Vector2(0.7f, 0.52f),
            new Vector2(0.72f, 0.6f),
            new Vector2(0.71f, 0.635f),
            new Vector2(0.68f, 0.645f),
            new Vector2(0.65f, 0.63f),
            new Vector2(0.64f, 0.58f),
            new Vector2(0.58f, 0.48f),
            new Vector2(0.45f, 0.4f),
            new Vector2(0f, 0.38f)
        };
        return Lathe(profile, 40);
    }

    private static Mesh Lathe(Vector2[] profile, int segments)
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

        // La base (primer tramo, plano) tiene que mirar hacia abajo; si sale hacia arriba se da la vuelta a todo.
        Vector3 n = Vector3.Cross(verts[tris[1]] - verts[tris[0]], verts[tris[2]] - verts[tris[0]]);
        if (n.y > 0f) Flip(tris);

        return MakeMesh("Cuenco", verts, uvs, tris);
    }

    // Disco con pequeñas ondulaciones: la superficie del curry.
    private static Mesh BuildCurrySurface(float radius)
    {
        const int rings = 10, segments = 36;
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();

        verts.Add(Vector3.zero);
        uvs.Add(new Vector2(0.5f, 0.5f));
        for (int i = 1; i <= rings; i++)
        {
            float s = i / (float)rings;
            for (int j = 0; j < segments; j++)
            {
                float a = Mathf.PI * 2f * j / segments;
                float x = Mathf.Cos(a) * s * radius, z = Mathf.Sin(a) * s * radius;
                float y = (Mathf.PerlinNoise(x * 7f + 20f, z * 7f + 20f) - 0.5f) * 0.03f;
                verts.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(0.5f + x / (radius * 2f), 0.5f + z / (radius * 2f)));
            }
        }

        List<int> tris = new List<int>();
        for (int j = 0; j < segments; j++)
        {
            int j1 = (j + 1) % segments;
            tris.Add(0); tris.Add(1 + j1); tris.Add(1 + j);
        }
        for (int i = 1; i < rings; i++)
        {
            int r0 = 1 + (i - 1) * segments, r1 = 1 + i * segments;
            for (int j = 0; j < segments; j++)
            {
                int j1 = (j + 1) % segments;
                tris.Add(r0 + j); tris.Add(r1 + j1); tris.Add(r1 + j);
                tris.Add(r0 + j); tris.Add(r0 + j1); tris.Add(r1 + j1);
            }
        }

        // Tiene que mirar hacia arriba.
        Vector3 n = Vector3.Cross(verts[tris[1]] - verts[tris[0]], verts[tris[2]] - verts[tris[0]]);
        if (n.y < 0f) Flip(tris);

        return MakeMesh("SuperficieCurry", verts, uvs, tris);
    }

    // Esfera irregular (con ruido) para trozos de comida: nunca son bolas perfectas.
    private static Mesh BuildLump(float roughness, int seed)
    {
        const int lat = 12, lon = 16;
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();

        for (int i = 0; i <= lat; i++)
        {
            float v = i / (float)lat;
            float theta = v * Mathf.PI;
            for (int j = 0; j <= lon; j++)
            {
                float u = j / (float)lon;
                float phi = u * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));

                // El ruido se calcula con la direccion (no con u,v) para que no se vea la costura.
                float n = Mathf.PerlinNoise(dir.x * 1.6f + seed * 0.37f + 5f, dir.y * 1.6f + dir.z * 1.1f + seed * 0.21f + 5f);
                float radius = 0.5f * (1f + (n - 0.5f) * roughness * 2f);
                verts.Add(dir * radius);
                uvs.Add(new Vector2(u, v));
            }
        }

        List<int> tris = new List<int>();
        int stride = lon + 1;
        for (int i = 0; i < lat; i++)
        {
            for (int j = 0; j < lon; j++)
            {
                int a = i * stride + j, b = a + 1, c = a + stride, d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(b);
            }
        }

        // Mallas cerradas: si la mayoria de normales apuntan hacia dentro, se da la vuelta.
        float outward = 0f;
        for (int k = 0; k < tris.Count; k += 3)
        {
            Vector3 p0 = verts[tris[k]], p1 = verts[tris[k + 1]], p2 = verts[tris[k + 2]];
            outward += Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), (p0 + p1 + p2) / 3f);
        }
        if (outward < 0f) Flip(tris);

        return MakeMesh("Trozo", verts, uvs, tris);
    }

    private static void Flip(List<int> tris)
    {
        for (int k = 0; k < tris.Count; k += 3)
        {
            int tmp = tris[k + 1];
            tris[k + 1] = tris[k + 2];
            tris[k + 2] = tmp;
        }
    }

    private static Mesh MakeMesh(string name, List<Vector3> verts, List<Vector2> uvs, List<int> tris)
    {
        Mesh mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // ------------------------------------------------------------- Texturas y materiales

    // Granulado en gris: base clara con motas mas oscuras (carne, patata).
    private static Texture2D MakeSpeckleTexture(float baseValue, float variation, int seed)
    {
        const int res = 64;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGB24, true);
        tex.wrapMode = TextureWrapMode.Repeat;

        Color[] px = new Color[res * res];
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float big = Mathf.PerlinNoise(x * 0.12f + seed, y * 0.12f + seed);
                float fine = Mathf.PerlinNoise(x * 0.6f + seed, y * 0.6f + seed);
                float v = Mathf.Clamp01(baseValue + (big - 0.5f) * variation * 2f - (fine > 0.72f ? 0.25f : 0f));
                px[y * res + x] = new Color(v, v, v);
            }

        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    // Salsa de curry: tonos de gris con remolinos de especias y gotitas de aceite mas claras.
    private static Texture2D MakeSauceTexture()
    {
        const int res = 128;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGB24, true);
        tex.wrapMode = TextureWrapMode.Clamp;

        Color[] px = new Color[res * res];
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float u = x / (float)res, v = y / (float)res;
                float swirl = Mathf.PerlinNoise(u * 4f + 11f, v * 4f + 11f);
                float spice = Mathf.PerlinNoise(u * 22f + 3f, v * 22f + 3f);
                float oil = Mathf.PerlinNoise(u * 10f + 40f, v * 10f + 40f);

                float val = 0.72f + swirl * 0.28f - (spice > 0.7f ? 0.14f : 0f);
                if (oil > 0.66f) val = Mathf.Min(1f, val + (oil - 0.66f) * 1.6f);
                px[y * res + x] = new Color(val, val, val);
            }

        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    private static Material MakeLit(Color color, float smoothness, Texture2D texture)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material m = new Material(shader);
        m.color = color;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (texture != null) m.mainTexture = texture;
        return m;
    }

    // ----------------------------------------------------------------- Animacion

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    // Se bambolea un poco al moverse y los trozos se mueven con el hervor del curry.
    private void Update()
    {
        if (model == null) return;

        float speed = rb != null ? new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude : 0f;
        float t = Time.time * 9f + phase;
        float amount = Mathf.Clamp01(speed / 4f);

        model.localPosition = new Vector3(0f, -HalfHeight + Mathf.Abs(Mathf.Sin(t)) * 0.07f * amount, 0f);
        model.localRotation = Quaternion.Euler(Mathf.Sin(t * 0.5f) * 3f * amount, 0f, Mathf.Cos(t * 0.5f) * 4f * amount);

        for (int i = 0; i < chunks.Length; i++)
        {
            if (chunks[i] == null) continue;
            float bob = Mathf.Sin(Time.time * 4f + i * 1.7f + phase) * 0.012f;
            chunks[i].localPosition = chunkStart[i] + Vector3.up * bob;
        }
    }
}
