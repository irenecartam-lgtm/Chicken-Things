using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Decora el mapa por codigo con el concepto del juego (un mundo hecho de comida): arboles de BROCOLI, montañas de PURE DE PATATA
// (recolorea los "Monte" de la escena), suelo de rebozado dorado con migas, guisantes, trozos de pan, perejil, un bosque de
// brocolis alrededor del mapa, cielo con nubes y niebla calida.
// Se crea solo al dar a Play en cualquier escena que tenga un objeto "Plane" (no hace falta tocar la escena).
// Todo lo que se genera cuelga de un objeto "Decoracion". Los parametros se cambian aqui abajo o desde el Inspector
// si lo pones tu en la escena (si ya hay un MapDecorator en la escena, se usa ese y no se crea otro).
// Los troncos de los arboles de dentro del mapa tienen collider fino; arbustos, rocas y hierba se atraviesan.
public class MapDecorator : MonoBehaviour
{
    [Header("Cantidad (dentro del mapa)")]
    public int groves = 22;          // grupos de arboles
    public int loneTrees = 60;       // arboles sueltos
    public int bushes = 260;
    public int rocks = 110;
    public int grassTufts = 450;     // matas de perejil
    public int peaClusters = 90;     // montoncitos de guisantes

    [Header("Bosque alrededor del mapa")]
    public int forestTrees = 320;
    public float forestDepth = 45f;  // hasta cuantos metros fuera del borde llega

    [Header("Espacios libres")]
    [Tooltip("Sin arboles cerca del jugador al empezar.")]
    public float clearRadiusAroundPlayer = 9f;
    [Tooltip("Sin arboles alrededor de los puntos de aparicion (Spawn Points del WaveSpawner).")]
    public float clearRadiusAroundSpawns = 4f;

    [Header("Aspecto")]
    public bool improveGround = true;   // suelo de rebozado dorado con migas
    public bool recolorMountains = true; // las montañas (objetos "Monte") pasan a ser pure de patata
    public bool improveSky = true;      // cielo nuevo con nubes
    public int clouds = 36;
    public bool addFog = true;          // niebla suave que da profundidad
    public bool windSway = true;        // los arboles y la hierba se mecen
    public string groundName = "Plane";
    public int seed = 2026;

    private System.Random rng;
    private Transform root;
    private GameObject ground;
    private Bounds groundBounds;
    private float top;

    private Material[][] treeMats;
    private Material[] bushMats, rockMats, tuftMats;
    private Mesh[] treeMeshes, bushMeshes, rockMeshes;
    private float[] treeHeights;
    private Mesh tuftMesh, peaMesh;
    private Material[] peaMats;
    private readonly List<Transform> cloudList = new List<Transform>();
    private Transform cloudPivot;

    private readonly List<Vector2> placedTrees = new List<Vector2>();
    private readonly List<Vector3> clearZones = new List<Vector3>();   // x, z, radio
    private readonly Collider[] overlapBuffer = new Collider[16];

    private struct Sway
    {
        public Transform t;
        public float yaw, phase, amp;
    }
    private readonly List<Sway> sways = new List<Sway>();

    // AfterSceneLoad solo se dispara con la primera escena (el menu): por eso tambien se escucha sceneLoaded.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AutoCreate();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AutoCreate();

    private static void AutoCreate()
    {
        if (FindFirstObjectByType<MapDecorator>() != null) return;
        if (GameObject.Find("Plane") == null) return;   // el menu principal no tiene suelo
        new GameObject("MapDecorator").AddComponent<MapDecorator>();
    }

    private void Start()
    {
        Generate();
    }

    private void Update()
    {
        UpdateClouds();

        if (!windSway || sways.Count == 0) return;

        float time = Time.time;
        for (int i = 0; i < sways.Count; i++)
        {
            Sway s = sways[i];
            if (s.t == null) continue;

            float a = Mathf.Sin(time * 1.1f + s.phase) * s.amp;
            float b = Mathf.Cos(time * 0.8f + s.phase * 1.7f) * s.amp;
            s.t.localRotation = Quaternion.Euler(a, s.yaw, b);
        }
    }

    // ------------------------------------------------------------------ Generacion

    private void Generate()
    {
        ground = GameObject.Find(groundName);
        if (ground == null) return;

        Renderer groundRenderer = ground.GetComponent<Renderer>();
        if (groundRenderer == null) return;

        groundBounds = groundRenderer.bounds;
        top = groundBounds.max.y;

        rng = new System.Random(seed);
        root = new GameObject("Decoracion").transform;

        BuildMaterials();
        BuildMeshes();

        if (improveGround) ImproveGround(groundRenderer);
        if (addFog) SetupFog();
        if (recolorMountains) RecolorMountains();
        if (improveSky) SetupSky();

        FindClearZones();

        // Grupos de arboles.
        for (int g = 0; g < groves; g++)
        {
            float cx = Rand(groundBounds.min.x + 10f, groundBounds.max.x - 10f);
            float cz = Rand(groundBounds.min.z + 10f, groundBounds.max.z - 10f);
            int count = rng.Next(5, 11);

            for (int n = 0; n < count; n++)
            {
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    float angle = Rand(0f, Mathf.PI * 2f);
                    float dist = 12f * Mathf.Sqrt(Rand(0f, 1f));
                    if (TryPlaceTree(cx + Mathf.Cos(angle) * dist, cz + Mathf.Sin(angle) * dist, 0.9f, 1.5f, 3.4f)) break;
                }
            }
        }

        // Arboles sueltos.
        for (int n = 0; n < loneTrees; n++)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                if (TryPlaceTree(Rand(groundBounds.min.x, groundBounds.max.x), Rand(groundBounds.min.z, groundBounds.max.z), 0.8f, 1.35f, 5f)) break;
            }
        }

        // Arbustos: la mayoria pegados a los arboles.
        for (int n = 0; n < bushes; n++)
        {
            Vector2 p;
            if (placedTrees.Count > 0 && rng.NextDouble() < 0.75)
            {
                Vector2 t = placedTrees[rng.Next(placedTrees.Count)];
                float angle = Rand(0f, Mathf.PI * 2f);
                float dist = Rand(1.6f, 4.2f);
                p = t + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * dist;
            }
            else
            {
                p = new Vector2(Rand(groundBounds.min.x, groundBounds.max.x), Rand(groundBounds.min.z, groundBounds.max.z));
            }

            TryPlaceSmall("Arbusto", bushMeshes[rng.Next(bushMeshes.Length)], bushMats, p, 0.5f, 0.45f, 0.9f, 0.1f, 1.2f);
        }

        // Rocas.
        for (int n = 0; n < rocks; n++)
        {
            Vector2 p = new Vector2(Rand(groundBounds.min.x, groundBounds.max.x), Rand(groundBounds.min.z, groundBounds.max.z));
            TryPlaceSmall("Roca", rockMeshes[rng.Next(rockMeshes.Length)], rockMats, p, 0.7f, 0.5f, 1.7f, 0.25f, 0f);
        }

        // Guisantes: montoncitos de 3 a 6 bolitas verdes.
        for (int c = 0; c < peaClusters; c++)
        {
            Vector2 center = new Vector2(Rand(groundBounds.min.x, groundBounds.max.x), Rand(groundBounds.min.z, groundBounds.max.z));
            int count = rng.Next(3, 7);
            for (int n = 0; n < count; n++)
            {
                float angle = Rand(0f, Mathf.PI * 2f);
                Vector2 p = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Rand(0f, 0.7f);
                TryPlaceSmall("Guisante", peaMesh, peaMats, p, 0.2f, 0.22f, 0.36f, -0.85f, 0f);
            }
        }

        // Matas de perejil.
        for (int n = 0; n < grassTufts; n++)
        {
            Vector2 p;
            if (placedTrees.Count > 0 && rng.NextDouble() < 0.4)
            {
                Vector2 t = placedTrees[rng.Next(placedTrees.Count)];
                float angle = Rand(0f, Mathf.PI * 2f);
                p = t + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Rand(0.8f, 5f);
            }
            else
            {
                p = new Vector2(Rand(groundBounds.min.x, groundBounds.max.x), Rand(groundBounds.min.z, groundBounds.max.z));
            }

            TryPlaceSmall("Perejil", tuftMesh, tuftMats, p, 0.25f, 0.8f, 1.6f, 0f, 3.2f);
        }

        BuildForest();
    }

    private void FindClearZones()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
            clearZones.Add(new Vector3(player.transform.position.x, player.transform.position.z, clearRadiusAroundPlayer));

        WaveSpawner spawner = FindFirstObjectByType<WaveSpawner>();
        if (spawner != null && spawner.spawnPoints != null)
        {
            foreach (Transform sp in spawner.spawnPoints)
                if (sp != null) clearZones.Add(new Vector3(sp.position.x, sp.position.z, clearRadiusAroundSpawns));
        }
    }

    private bool InClearZone(float x, float z)
    {
        for (int i = 0; i < clearZones.Count; i++)
        {
            float dx = x - clearZones[i].x, dz = z - clearZones[i].y;
            float r = clearZones[i].z;
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    private bool InsideMargin(float x, float z, float margin)
    {
        return x > groundBounds.min.x + margin && x < groundBounds.max.x - margin
            && z > groundBounds.min.z + margin && z < groundBounds.max.z - margin;
    }

    // Busca el suelo en (x, z): solo vale si el primer golpe es el suelo llano (no una montana, un muro...) y no hay nada pegado.
    private bool TryGround(float x, float z, float clearance, out Vector3 position)
    {
        position = Vector3.zero;

        Vector3 from = new Vector3(x, top + 60f, z);
        if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 140f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (hit.collider.gameObject != ground || hit.normal.y < 0.95f) return false;

        int n = Physics.OverlapSphereNonAlloc(hit.point + Vector3.up * (clearance + 0.3f), clearance, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (overlapBuffer[i].gameObject != ground) return false;

        position = hit.point;
        return true;
    }

    private bool TryPlaceTree(float x, float z, float scaleMin, float scaleMax, float minSeparation)
    {
        if (!InsideMargin(x, z, 6f) || InClearZone(x, z)) return false;

        float sep2 = minSeparation * minSeparation;
        for (int i = 0; i < placedTrees.Count; i++)
        {
            float dx = placedTrees[i].x - x, dz = placedTrees[i].y - z;
            if (dx * dx + dz * dz < sep2) return false;
        }

        if (!TryGround(x, z, 0.9f, out Vector3 pos)) return false;

        int variant = rng.Next(treeMeshes.Length);
        float s = Rand(scaleMin, scaleMax);
        float yaw = Rand(0f, 360f);

        GameObject go = NewDecor("Brocoli", treeMeshes[variant], treeMats[rng.Next(treeMats.Length)], pos, s, yaw);

        // Collider fino en el tronco: las balas y los enemigos chocan con el tronco, no con la copa.
        CapsuleCollider cc = go.AddComponent<CapsuleCollider>();
        cc.radius = 0.32f;
        cc.height = treeHeights[variant] * 0.8f;
        cc.center = new Vector3(0f, treeHeights[variant] * 0.4f, 0f);

        AddSway(go.transform, yaw, 1.3f);
        placedTrees.Add(new Vector2(x, z));
        return true;
    }

    // Objetos pequeños sin collider (arbustos, rocas, hierba).
    private void TryPlaceSmall(string objName, Mesh mesh, Material[] mats, Vector2 p, float clearance,
                               float scaleMin, float scaleMax, float sink, float swayAmp)
    {
        if (!InsideMargin(p.x, p.y, 3f)) return;
        if (InClearZone(p.x, p.y) && objName != "Perejil") return;
        if (!TryGround(p.x, p.y, clearance, out Vector3 pos)) return;

        float s = Rand(scaleMin, scaleMax);
        float yaw = Rand(0f, 360f);
        pos.y -= sink * s;

        GameObject go = NewDecor(objName, mesh, mats, pos, s, yaw);
        if (swayAmp > 0f) AddSway(go.transform, yaw, swayAmp);

        // Se pueden atravesar, pero frenan al jugador (arbustos mas que guisantes).
        if (objName == "Arbusto" || objName == "Guisante")
        {
            Vector3 ext = mesh.bounds.extents;
            float radius = Mathf.Max(ext.x, ext.z) * s;
            float height = mesh.bounds.size.y * s;
            // Las matas son pequeñas: se amplia la zona para que el frenazo se note al cruzarlas.
            if (objName == "Arbusto") SlowPatch.Register(go.transform, Mathf.Max(1.1f, radius * 2f), height + 0.8f, 0.4f);
            else SlowPatch.Register(go.transform, Mathf.Max(0.8f, radius * 3f), height + 0.8f, 0.6f);
        }
    }

    // Bosque alrededor del mapa: arboles altos y densos que tapan el borde y llenan el horizonte.
    private void BuildForest()
    {
        // Suelo exterior para que el mapa no flote en el vacio.
        GameObject outer = GameObject.CreatePrimitive(PrimitiveType.Plane);
        outer.name = "TerrenoExterior";
        Destroy(outer.GetComponent<Collider>());
        outer.transform.SetParent(root, false);
        outer.transform.position = new Vector3(groundBounds.center.x, top - 0.12f, groundBounds.center.z);
        outer.transform.localScale = new Vector3(80f, 1f, 80f);   // 800 x 800 m

        Renderer orr = outer.GetComponent<Renderer>();
        Material mat = new Material(groundMaterialTemplate != null ? groundMaterialTemplate : orr.sharedMaterial);
        SetColor(mat, new Color(0.78f, 0.86f, 0.74f));
        if (grassTexture != null)
        {
            mat.mainTexture = grassTexture;
            mat.mainTextureScale = new Vector2(150f, 150f);
        }
        orr.sharedMaterial = mat;
        orr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Vector3 min = groundBounds.min, max = groundBounds.max;
        float w = max.x - min.x, d = max.z - min.z;
        float perimeter = 2f * (w + d);
        List<Vector2> forest = new List<Vector2>();

        for (int n = 0; n < forestTrees; n++)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float along = Rand(0f, perimeter);
                float outDist = 1f + (forestDepth - 1f) * Mathf.Pow(Rand(0f, 1f), 1.6f);   // mas densos cerca del borde
                float x, z;

                if (along < w) { x = min.x + along; z = min.z - outDist; }
                else if (along < w + d) { x = max.x + outDist; z = min.z + (along - w); }
                else if (along < 2f * w + d) { x = max.x - (along - w - d); z = max.z + outDist; }
                else { x = min.x - outDist; z = max.z - (along - 2f * w - d); }

                bool tooClose = false;
                for (int i = 0; i < forest.Count; i++)
                {
                    float dx = forest[i].x - x, dz = forest[i].y - z;
                    if (dx * dx + dz * dz < 6.25f) { tooClose = true; break; }
                }
                if (tooClose) continue;

                float s = Rand(1.9f, 3.4f) * (1f + outDist / forestDepth * 0.4f);
                int variant = rng.Next(treeMeshes.Length);
                float yaw = Rand(0f, 360f);
                Vector3 pos = new Vector3(x, top - 0.12f, z);

                GameObject go = NewDecor("BrocoliBosque", treeMeshes[variant], treeMats[rng.Next(treeMats.Length)], pos, s, yaw);
                AddSway(go.transform, yaw, 0.9f);
                forest.Add(new Vector2(x, z));
                break;
            }
        }
    }

    private GameObject NewDecor(string objName, Mesh mesh, Material[] mats, Vector3 position, float scale, float yaw)
    {
        GameObject go = new GameObject(objName, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(root, false);
        go.transform.position = position;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scale;

        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterials = mats;
        return go;
    }

    private void AddSway(Transform t, float yaw, float amplitude)
    {
        if (!windSway) return;
        sways.Add(new Sway { t = t, yaw = yaw, phase = Rand(0f, 6.28f), amp = amplitude * Rand(0.6f, 1.2f) });
    }

    private float Rand(float a, float b)
    {
        return a + (float)rng.NextDouble() * (b - a);
    }

    // ----------------------------------------------------------- Suelo y ambiente

    private Texture2D grassTexture;
    private Material groundMaterialTemplate;

    private void ImproveGround(Renderer groundRenderer)
    {
        grassTexture = MakeGroundTexture();

        Material m = new Material(groundRenderer.sharedMaterial);
        groundMaterialTemplate = m;
        SetColor(m, Color.white);
        m.mainTexture = grassTexture;
        m.mainTextureScale = new Vector2(40f, 28f);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.04f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        groundRenderer.sharedMaterial = m;
    }

    private void SetupFog()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.93f, 0.83f, 0.70f);   // bruma calida, como vapor de comida caliente
        RenderSettings.fogDensity = 0.0045f;
    }

    // Textura de rebozado dorado (pan rallado frito) que se repite sin costuras: marrones dorados, migas claras y puntitos tostados.
    private Texture2D MakeGroundTexture()
    {
        const int res = 256;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGB24, true);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        tex.anisoLevel = 4;

        Color baseA = new Color(0.58f, 0.35f, 0.13f);
        Color baseB = new Color(0.80f, 0.57f, 0.25f);
        Color crumb = new Color(0.94f, 0.77f, 0.46f);
        Color burnt = new Color(0.36f, 0.19f, 0.07f);

        Color[] px = new Color[res * res];
        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float u = x / (float)res, v = y / (float)res;

                float big = Seamless(u, v, 3f, 11f);
                float mid = Seamless(u, v, 10f, 37f);
                float fine = Seamless(u, v, 60f, 73f);
                float speck = Seamless(u, v, 110f, 29f);

                Color c = Color.Lerp(baseA, baseB, Mathf.Clamp01(big * 0.6f + mid * 0.4f));
                if (speck > 0.66f) c = Color.Lerp(c, crumb, Mathf.Clamp01((speck - 0.66f) * 6f));          // migas claras
                else if (speck < 0.30f) c = Color.Lerp(c, burnt, Mathf.Clamp01((0.30f - speck) * 5f) * 0.7f); // puntitos tostados
                c *= 0.94f + 0.12f * fine;

                px[y * res + x] = c;
            }
        }

        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    // Ruido de Perlin que encaja consigo mismo en los bordes (mezcla de 4 muestras desplazadas).
    private static float Seamless(float u, float v, float freq, float offset)
    {
        float x = u * freq, y = v * freq;
        float a = Mathf.PerlinNoise(x + offset, y + offset);
        float b = Mathf.PerlinNoise(x - freq + offset, y + offset);
        float c = Mathf.PerlinNoise(x + offset, y - freq + offset);
        float d = Mathf.PerlinNoise(x - freq + offset, y - freq + offset);
        return a * (1f - u) * (1f - v) + b * u * (1f - v) + c * (1f - u) * v + d * u * v;
    }

    // Las montañas de la escena (objetos "Monte") pasan a ser pure de patata cremoso.
    private void RecolorMountains()
    {
        Material pure = MakeMaterial(new Color(0.97f, 0.89f, 0.62f), 0.4f);

        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r.gameObject.name != "Monte") continue;

            Material[] mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++) mats[i] = pure;
            r.sharedMaterials = mats;
        }
    }

    // ------------------------------------------------------------------------ Cielo

    private void SetupSky()
    {
        Shader sky = Shader.Find("Skybox/Procedural");
        if (sky != null)
        {
            Material m = new Material(sky);
            if (m.HasProperty("_SkyTint")) m.SetColor("_SkyTint", new Color(0.78f, 0.68f, 0.76f));
            if (m.HasProperty("_GroundColor")) m.SetColor("_GroundColor", new Color(0.80f, 0.66f, 0.48f));
            if (m.HasProperty("_AtmosphereThickness")) m.SetFloat("_AtmosphereThickness", 1.35f);
            if (m.HasProperty("_Exposure")) m.SetFloat("_Exposure", 1.3f);
            if (m.HasProperty("_SunSize")) m.SetFloat("_SunSize", 0.05f);
            RenderSettings.skybox = m;
            DynamicGI.UpdateEnvironment();
        }

        // Luz del sol un poco calida.
        foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) l.color = Color.Lerp(l.color, new Color(1f, 0.92f, 0.78f), 0.8f);

        // Las nubes estan lejos: la camara tiene que verlas.
        Camera cam = Camera.main;
        if (cam != null && cam.farClipPlane < 1400f) cam.farClipPlane = 1400f;

        BuildClouds();
    }

    private void BuildClouds()
    {
        cloudPivot = new GameObject("Nubes").transform;
        cloudPivot.SetParent(root, false);
        cloudPivot.position = groundBounds.center;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) return;

        Sprite[] sprites = new Sprite[3];
        for (int i = 0; i < sprites.Length; i++)
        {
            Texture2D tex = MakeCloudTexture(20f + i * 17f);
            sprites[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        for (int n = 0; n < clouds; n++)
        {
            GameObject go = new GameObject("Nube");
            go.transform.SetParent(cloudPivot, false);

            float angle = Rand(0f, Mathf.PI * 2f);
            float dist = Rand(260f, 480f);
            go.transform.localPosition = new Vector3(Mathf.Cos(angle) * dist, Rand(60f, 170f), Mathf.Sin(angle) * dist);

            // Sprite de 1.28 m a escala 1: 90-190 m de ancho a esa distancia.
            float size = Rand(90f, 190f);
            go.transform.localScale = new Vector3(size / 1.28f, size / 1.28f * Rand(0.55f, 0.8f), 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprites[rng.Next(sprites.Length)];
            sr.color = new Color(1f, 0.97f, 0.93f, Rand(0.75f, 0.95f));
            sr.sortingOrder = -100;

            cloudList.Add(go.transform);
        }
    }

    // Nube blanda: ruido a varias escalas dentro de una elipse, mas clara arriba y algo gris por debajo.
    private static Texture2D MakeCloudTexture(float seed)
    {
        const int res = 128;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color[] px = new Color[res * res];
        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float nx = (x + 0.5f) / res * 2f - 1f;
                float ny = ((y + 0.5f) / res * 2f - 1f) * 1.6f;
                float d = Mathf.Sqrt(nx * nx + ny * ny);

                float falloff = 1f - Mathf.SmoothStep(0.25f, 1f, d);
                float n = Mathf.PerlinNoise(x * 0.05f + seed, y * 0.05f + seed) * 0.55f
                        + Mathf.PerlinNoise(x * 0.12f + seed, y * 0.12f + seed) * 0.3f
                        + Mathf.PerlinNoise(x * 0.25f + seed, y * 0.25f + seed) * 0.15f;

                float alpha = Mathf.Clamp01((falloff * 1.35f + (n - 0.5f) * 1.2f) - 0.2f);
                alpha = Mathf.SmoothStep(0f, 1f, alpha);

                float shade = Mathf.Lerp(0.80f, 1f, (y + 0.5f) / res);
                px[y * res + x] = new Color(shade, shade, shade * 1.02f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // Las nubes miran siempre a la camara y dan la vuelta al mapa muy despacio.
    private void UpdateClouds()
    {
        if (cloudPivot == null) return;

        cloudPivot.Rotate(0f, 0.35f * Time.deltaTime, 0f, Space.World);

        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 camPos = cam.transform.position;
        for (int i = 0; i < cloudList.Count; i++)
        {
            Transform t = cloudList[i];
            if (t != null) t.rotation = Quaternion.LookRotation(t.position - camPos);
        }
    }

    // ------------------------------------------------------------------- Materiales

    private static Material MakeMaterial(Color color, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        Material m = new Material(shader);
        SetColor(m, color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        return m;
    }

    private static void SetColor(Material m, Color c)
    {
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
    }

    private void BuildMaterials()
    {
        Material stem = MakeMaterial(new Color(0.55f, 0.72f, 0.32f), 0.15f);
        Material darkA = MakeMaterial(new Color(0.10f, 0.40f, 0.09f), 0.25f);
        Material lightA = MakeMaterial(new Color(0.30f, 0.64f, 0.15f), 0.3f);
        Material darkB = MakeMaterial(new Color(0.16f, 0.44f, 0.07f), 0.25f);
        Material lightB = MakeMaterial(new Color(0.46f, 0.70f, 0.14f), 0.3f);

        // Orden de submallas: 0 tronco, 1 florete oscuro, 2 florete claro.
        treeMats = new[]
        {
            new[] { stem, darkA, lightA },
            new[] { stem, darkB, lightB }
        };

        bushMats = new[] { stem, darkB, lightA };
        rockMats = new[] { MakeMaterial(new Color(0.66f, 0.42f, 0.19f), 0.1f) };    // trozos de pan rebozado
        tuftMats = new[] { MakeMaterial(new Color(0.20f, 0.50f, 0.13f), 0f) };     // perejil
        peaMats = new[] { MakeMaterial(new Color(0.38f, 0.72f, 0.20f), 0.65f) };   // guisantes brillantes
    }

    // ---------------------------------------------------------------------- Mallas

    private void BuildMeshes()
    {
        treeMeshes = new Mesh[4];
        treeHeights = new float[4];
        for (int i = 0; i < treeMeshes.Length; i++)
        {
            float h = 3.2f + i * 0.45f;
            treeHeights[i] = h;
            treeMeshes[i] = BuildBroccoli(100 + i * 17, h, 3 + (i % 3), 1f);
        }

        bushMeshes = new[]
        {
            BuildBroccoli(300, 0.35f, 0, 0.7f),
            BuildBroccoli(311, 0.45f, 2, 0.55f)
        };

        rockMeshes = new Mesh[3];
        for (int i = 0; i < rockMeshes.Length; i++)
        {
            MeshBuilder b = new MeshBuilder();
            b.Sphere(Vector3.zero, new Vector3(1f, 0.62f, 0.85f), 0, 0.3f, 1.5f, 40f + i * 9f, 6, 9);
            rockMeshes[i] = b.ToMesh(1, "Roca" + i);
        }

        tuftMesh = BuildTuft();

        MeshBuilder pea = new MeshBuilder();
        pea.Sphere(Vector3.zero, Vector3.one, 0, 0.04f, 1.2f, 7f, 8, 12);
        peaMesh = pea.ToMesh(1, "Guisante");
    }

    // Arbol de brocoli: tronco claro, ramas y copas de floretes con bultos (dos tonos de verde).
    private Mesh BuildBroccoli(int meshSeed, float height, int branches, float floretScale)
    {
        System.Random r = new System.Random(meshSeed);
        System.Func<float, float, float> rnd = (a, b) => a + (float)r.NextDouble() * (b - a);

        MeshBuilder b = new MeshBuilder();

        if (height > 0.2f)
            b.Cylinder(new Vector3(0f, -0.1f, 0f), new Vector3(0f, height, 0f), 0.30f * Mathf.Min(1f, floretScale + 0.3f), 0.17f * Mathf.Min(1f, floretScale + 0.3f), 8, 0);

        for (int k = 0; k < branches; k++)
        {
            float angle = (360f / branches * k + rnd(-25f, 25f)) * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(angle) * 0.75f, 1f, Mathf.Sin(angle) * 0.75f).normalized;
            Vector3 start = new Vector3(0f, height * rnd(0.45f, 0.72f), 0f);
            Vector3 end = start + dir * rnd(0.9f, 1.5f) * floretScale;

            b.Cylinder(start, end, 0.13f * floretScale, 0.08f * floretScale, 6, 0);
            AddFloret(b, r, end + Vector3.up * 0.3f * floretScale, rnd(0.85f, 1.15f) * floretScale, meshSeed + k * 7);
        }

        // Copa central.
        AddFloret(b, r, new Vector3(0f, height + 0.5f * floretScale, 0f), 1.25f * floretScale, meshSeed + 99);

        return b.ToMesh(3, "Brocoli" + meshSeed);
    }

    private static void AddFloret(MeshBuilder b, System.Random r, Vector3 center, float radius, int noiseSeed)
    {
        b.Sphere(center, new Vector3(radius, radius * 0.85f, radius), 1, 0.22f, 2.3f, noiseSeed, 8, 12);

        // Bultitos claros por encima, como los floretes de un brocoli de verdad.
        for (int q = 0; q < 5; q++)
        {
            Vector3 dir = new Vector3((float)r.NextDouble() * 2f - 1f, 0.25f + (float)r.NextDouble() * 0.9f, (float)r.NextDouble() * 2f - 1f).normalized;
            float s = radius * (0.34f + (float)r.NextDouble() * 0.12f);
            b.Sphere(center + dir * radius * 0.78f, new Vector3(s, s, s), 2, 0.28f, 3f, noiseSeed + q * 13, 6, 8);
        }
    }

    // Mata de hierba: un manojo de hojitas finas y ligeramente inclinadas.
    private Mesh BuildTuft()
    {
        System.Random r = new System.Random(555);
        MeshBuilder b = new MeshBuilder();

        for (int i = 0; i < 9; i++)
        {
            float a = (float)r.NextDouble() * Mathf.PI * 2f;
            float dist = (float)r.NextDouble() * 0.14f;
            Vector3 baseP = new Vector3(Mathf.Cos(a) * dist, 0f, Mathf.Sin(a) * dist);

            float lean = (float)r.NextDouble() * Mathf.PI * 2f;
            float h = 0.35f + (float)r.NextDouble() * 0.4f;
            Vector3 tip = baseP + new Vector3(Mathf.Cos(lean) * 0.16f, h, Mathf.Sin(lean) * 0.16f);

            b.Cylinder(baseP, tip, 0.035f, 0.003f, 3, 0);
        }

        return b.ToMesh(1, "MataHierba");
    }

    // Constructor de mallas: esferas con bultos y cilindros, con hasta 3 submallas (una por material).
    private class MeshBuilder
    {
        private readonly List<Vector3> verts = new List<Vector3>();
        private readonly List<int>[] tris = { new List<int>(), new List<int>(), new List<int>() };

        private static float Noise3(Vector3 p)
        {
            const float o = 100f;
            return (Mathf.PerlinNoise(p.x + o, p.y + o) + Mathf.PerlinNoise(p.y + o, p.z + o) + Mathf.PerlinNoise(p.z + o, p.x + o)) / 3f;
        }

        // Esfera (radios por eje) deformada con ruido para que tenga bultos.
        public void Sphere(Vector3 center, Vector3 radii, int sub, float noiseAmp, float noiseFreq, float noiseSeed, int lat, int lon)
        {
            int start = verts.Count;

            verts.Add(Displace(center, radii, Vector3.up, noiseAmp, noiseFreq, noiseSeed));
            for (int i = 1; i < lat; i++)
            {
                float theta = Mathf.PI * i / lat;
                for (int j = 0; j < lon; j++)
                {
                    float phi = Mathf.PI * 2f * j / lon;
                    Vector3 dir = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    verts.Add(Displace(center, radii, dir, noiseAmp, noiseFreq, noiseSeed));
                }
            }
            verts.Add(Displace(center, radii, Vector3.down, noiseAmp, noiseFreq, noiseSeed));

            int bottom = verts.Count - 1;
            List<int> t = tris[sub];

            for (int j = 0; j < lon; j++)
            {
                int j1 = (j + 1) % lon;
                t.Add(start); t.Add(start + 1 + j1); t.Add(start + 1 + j);
            }

            for (int i = 1; i < lat - 1; i++)
            {
                for (int j = 0; j < lon; j++)
                {
                    int j1 = (j + 1) % lon;
                    int a = start + 1 + (i - 1) * lon + j;
                    int b = start + 1 + (i - 1) * lon + j1;
                    int c = start + 1 + i * lon + j;
                    int d = start + 1 + i * lon + j1;
                    t.Add(a); t.Add(b); t.Add(c);
                    t.Add(b); t.Add(d); t.Add(c);
                }
            }

            int lastRing = start + 1 + (lat - 2) * lon;
            for (int j = 0; j < lon; j++)
            {
                int j1 = (j + 1) % lon;
                t.Add(bottom); t.Add(lastRing + j); t.Add(lastRing + j1);
            }
        }

        private static Vector3 Displace(Vector3 center, Vector3 radii, Vector3 dir, float amp, float freq, float seed)
        {
            float n = Noise3(dir * freq + new Vector3(seed, seed * 0.7f, seed * 1.3f));
            float scale = 1f + amp * (n - 0.5f) * 2f;
            return center + Vector3.Scale(dir, radii) * scale;
        }

        // Cilindro cónico de "a" a "b" (sin tapas: quedan dentro del suelo o de la copa).
        public void Cylinder(Vector3 a, Vector3 b, float ra, float rb, int segments, int sub)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 w = Vector3.Cross(axis, u);

            int start = verts.Count;
            for (int j = 0; j < segments; j++)
            {
                float phi = Mathf.PI * 2f * j / segments;
                Vector3 radial = u * Mathf.Cos(phi) + w * Mathf.Sin(phi);
                verts.Add(a + radial * ra);
                verts.Add(b + radial * rb);
            }

            List<int> t = tris[sub];
            for (int j = 0; j < segments; j++)
            {
                int j1 = (j + 1) % segments;
                int a0 = start + j * 2, b0 = start + j * 2 + 1;
                int a1 = start + j1 * 2, b1 = start + j1 * 2 + 1;
                AddOutward(t, a0, a1, b0, a, axis);
                AddOutward(t, a1, b1, b0, a, axis);
            }
        }

        // Añade el triangulo con el orden de vertices que mira hacia fuera del eje del cilindro.
        private void AddOutward(List<int> t, int i0, int i1, int i2, Vector3 axisPoint, Vector3 axis)
        {
            Vector3 p0 = verts[i0], p1 = verts[i1], p2 = verts[i2];
            Vector3 normal = Vector3.Cross(p1 - p0, p2 - p0);
            Vector3 centroid = (p0 + p1 + p2) / 3f - axisPoint;
            Vector3 radial = centroid - axis * Vector3.Dot(centroid, axis);

            if (Vector3.Dot(normal, radial) >= 0f) { t.Add(i0); t.Add(i1); t.Add(i2); }
            else { t.Add(i0); t.Add(i2); t.Add(i1); }
        }

        public Mesh ToMesh(int subMeshes, string meshName)
        {
            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.subMeshCount = subMeshes;
            for (int i = 0; i < subMeshes; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}