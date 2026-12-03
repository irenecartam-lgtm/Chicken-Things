using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// EVENTO DE LA OLEADA 4: LA SOPA.
// No sale ningun enemigo normal: el enemigo es el caldo. Sube del suelo una montaña de pure de patata con una
// pella de mantequilla arriba, empieza una cuenta atras de 15 segundos y entonces el mapa se inunda de caldo
// de pollo. TODO lo que toque el caldo muere (enemigos y jugador). Solo se salva quien este en lo alto del pure.
// Cuando el caldo baja, la oleada se da por superada.
// Lo lanza WaveSpawner (SoupFlood.Begin). Todo cuelga de un objeto "SopaEvento" que se destruye al acabar.
public class SoupFlood : MonoBehaviour
{
    [Header("Tiempos (segundos)")]
    public float countdown = 15f;     // cuenta atras antes de que suba el caldo
    public float riseTime = 22f;      // lo que tarda el caldo en llegar a su nivel maximo
    public float holdTime = 12f;      // lo que aguanta arriba
    public float recedeTime = 8f;     // lo que tarda en bajar

    [Header("Montaña de pure")]
    public float mountainRadius = 24f;
    public float mountainHeight = 12f;

    [Header("Caldo")]
    [Tooltip("Altura maxima del caldo sobre el suelo. Tiene que ser menor que la altura de la montaña.")]
    public float maxLevel = 4.5f;

    public bool Finished { get; private set; }

    private Transform player;
    private Collider playerCol;
    private GameObject ground;
    private Bounds groundBounds;
    private float top;

    private Transform water;
    private Material waterMat;
    private float level;
    private bool flooding;

    private Mesh domeMesh;
    private GameObject mountainObj;
    private bool loggedDeath;
    private Text titleText, bigText;
    private ParticleSystem steam, bubbles;

    private readonly List<GameObject> hiddenDecor = new List<GameObject>();
    private readonly List<Floater> floaters = new List<Floater>();
    private readonly Collider[] overlapBuffer = new Collider[64];

    private struct Floater
    {
        public Transform t;
        public Vector2 xz;
        public float phase, drift;
    }

    public static SoupFlood Begin(Transform player)
    {
        GameObject go = new GameObject("SopaEvento");
        SoupFlood soup = go.AddComponent<SoupFlood>();
        soup.player = player;
        return soup;
    }

    private void Start()
    {
        StartCoroutine(Sequence());
    }

    private void OnDestroy()
    {
        // Lo que se habia escondido para hacer sitio a la montaña vuelve a su sitio.
        foreach (GameObject g in hiddenDecor)
            if (g != null) g.SetActive(true);
    }

    // ------------------------------------------------------------------ Guion del evento

    private IEnumerator Sequence()
    {
        ground = GameObject.Find("Plane");
        Renderer groundRenderer = ground != null ? ground.GetComponent<Renderer>() : null;

        if (groundRenderer == null || player == null)
        {
            Debug.LogWarning("[SoupFlood] Falta el suelo (Plane) o el jugador: se salta el evento.");
            Finished = true;
            yield break;
        }

        groundBounds = groundRenderer.bounds;
        top = groundBounds.max.y;
        playerCol = player.GetComponent<Collider>();

        BuildHud();

        // 1) La montaña sube del suelo mientras empieza la cuenta atras.
        Vector3 spot = PickMountainSpot();
        GameObject mountain = BuildMountain(spot);
        mountainObj = mountain;
        HideDecorUnder(spot, mountainRadius * 1.05f);
        GameAudio.Play(Sfx.Rumble);
        StartCoroutine(ScaleY(mountain.transform, 0.02f, 1f, 2.5f, true));

        // 2) Cuenta atras.
        float remaining = countdown;
        int lastSecond = -1;
        while (remaining > 0f)
        {
            remaining -= Time.deltaTime;
            int sec = Mathf.CeilToInt(Mathf.Max(remaining, 0f));

            if (sec != lastSecond)
            {
                lastSecond = sec;
                GameAudio.Play(Sfx.MenuTick, sec <= 5 ? 1f : 0.6f, sec <= 5 ? 1.5f : 1f);
            }

            bool urgent = sec <= 5;
            titleText.text = "¡LA SOPA LLEGA! SUBE A LA MONTAÑA DE PURÉ";
            bigText.text = sec.ToString();
            bigText.color = urgent
                ? Color.Lerp(new Color(1f, 0.25f, 0.15f), Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 14f))
                : Color.white;
            yield return null;
        }

        // 3) El caldo sube.
        BuildWater();
        GameAudio.Play(Sfx.Alarm);

        float bottom = top - 0.6f;     // empieza escondido bajo el suelo
        float peak = top + maxLevel;
        level = bottom;
        flooding = true;

        titleText.text = "¡LA SOPA SUBE! QUÉDATE EN LO ALTO";
        bigText.color = new Color(1f, 0.8f, 0.2f);

        float t = 0f;
        while (t < riseTime)
        {
            t += Time.deltaTime;
            level = Mathf.Lerp(bottom, peak, Mathf.SmoothStep(0f, 1f, t / riseTime));
            bigText.text = "";
            yield return null;
        }

        // 4) Aguanta arriba.
        level = peak;
        t = 0f;
        while (t < holdTime)
        {
            t += Time.deltaTime;
            titleText.text = "AGUANTA...";
            bigText.text = Mathf.CeilToInt(holdTime - t).ToString();
            yield return null;
        }

        // 5) Baja.
        titleText.text = "LA SOPA BAJA";
        bigText.text = "";
        t = 0f;
        while (t < recedeTime)
        {
            t += Time.deltaTime;
            level = Mathf.Lerp(peak, bottom, Mathf.SmoothStep(0f, 1f, t / recedeTime));
            yield return null;
        }

        flooding = false;
        if (water != null) Destroy(water.gameObject);
        if (steam != null) Destroy(steam.gameObject);
        if (bubbles != null) Destroy(bubbles.gameObject);
        foreach (Floater f in floaters) if (f.t != null) Destroy(f.t.gameObject);
        floaters.Clear();

        titleText.text = "";

        // La montaña se hunde de nuevo.
        yield return ScaleY(mountain.transform, 1f, 0.02f, 2f, false);
        Destroy(mountain);

        Finished = true;
        yield return new WaitForSeconds(0.2f);
        Destroy(gameObject);
    }

    private IEnumerator ScaleY(Transform target, float from, float to, float time, bool addColliderAtEnd)
    {
        float t = 0f;
        while (t < time && target != null)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(from, to, Mathf.Clamp01(t / time));
            target.localScale = new Vector3(1f, Mathf.Max(0.02f, k), 1f);
            yield return null;
        }

        if (target == null) yield break;
        target.localScale = new Vector3(1f, Mathf.Max(0.02f, to), 1f);

        // El collider se pone cuando ya ha terminado de subir, para que no empuje a nadie mientras crece.
        if (addColliderAtEnd)
        {
            MeshCollider mc = target.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = domeMesh;
        }
    }

    // ------------------------------------------------------------------ Efectos por frame

    private void Update()
    {
        if (!flooding || water == null) return;

        water.position = new Vector3(groundBounds.center.x, level, groundBounds.center.z);

        Vector2 offset = waterMat.mainTextureOffset;
        offset += new Vector2(0.012f, 0.008f) * Time.deltaTime;
        waterMat.mainTextureOffset = offset;

        bool above = level > top + 0.05f;
        UpdateFloaters();
        UpdateParticles(above);

        if (above) KillTouched();
    }

    // Todo lo que toca el caldo muere.
    private void KillTouched()
    {
        for (int i = EnemyHealth.All.Count - 1; i >= 0; i--)
        {
            EnemyHealth e = EnemyHealth.All[i];
            if (e == null || e.IsDead) continue;

            Collider c = e.GetComponent<Collider>();
            float feet = c != null ? c.bounds.min.y : e.transform.position.y;
            if (feet >= level) continue;

            SauceFX.SmokePuff(e.transform.position, 0.8f);
            e.TakeBurnDamage(100000);
        }

        if (GameManager.instance != null && playerCol != null && playerCol.bounds.min.y + 0.15f < level && !PlayerOnDryGround())
        {
            if (!loggedDeath)
            {
                loggedDeath = true;
                Debug.Log($"[SoupFlood] Jugador tocado por la sopa: pies y={playerCol.bounds.min.y:0.00}, nivel sopa y={level:0.00}, montaña pos={(mountainObj != null ? mountainObj.transform.position.ToString() : "-")}");
            }
            GameManager.instance.TakeDamage(9999);
        }
    }

    // El jugador esta a salvo si esta pisando la montaña en un punto que queda por encima del caldo.
    private bool PlayerOnDryGround()
    {
        if (mountainObj == null) return false;
        Vector3 origin = new Vector3(playerCol.bounds.center.x, playerCol.bounds.min.y + 0.6f, playerCol.bounds.center.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hits)
            if (h.collider.transform.IsChildOf(mountainObj.transform) && h.point.y > level + 0.1f)
                return true;
        return false;
    }

    private void UpdateFloaters()
    {
        float time = Time.time;
        for (int i = 0; i < floaters.Count; i++)
        {
            Floater f = floaters[i];
            if (f.t == null) continue;

            float x = f.xz.x + Mathf.Sin(time * 0.15f + f.phase) * f.drift;
            float z = f.xz.y + Mathf.Cos(time * 0.12f + f.phase) * f.drift;
            float y = level + 0.03f + Mathf.Sin(time * 1.6f + f.phase) * 0.05f;

            f.t.position = new Vector3(x, y, z);
            f.t.rotation = Quaternion.Euler(Mathf.Sin(time + f.phase) * 6f, f.phase * 57f + time * 8f, Mathf.Cos(time * 0.9f + f.phase) * 6f);
        }
    }

    private void UpdateParticles(bool on)
    {
        // Vapor y burbujas alrededor del jugador (alli es donde se ven).
        Vector3 p = player != null ? player.position : groundBounds.center;

        if (steam != null)
        {
            steam.transform.position = new Vector3(p.x, level + 0.2f, p.z);
            ParticleSystem.EmissionModule e = steam.emission;
            e.enabled = on;
        }

        if (bubbles != null)
        {
            bubbles.transform.position = new Vector3(p.x, level + 0.05f, p.z);
            ParticleSystem.EmissionModule e = bubbles.emission;
            e.enabled = on;
        }
    }

    // ------------------------------------------------------------------ Montaña de pure

    // Elige un sitio llano a unos 30-42 m del jugador (lejos de su huella, pero a un paseo corto) con pocos obstaculos.
    private Vector3 PickMountainSpot()
    {
        Vector3 playerPos = player.position;
        float margin = mountainRadius + 6f;
        Vector3 best = new Vector3(groundBounds.center.x, top, groundBounds.center.z);
        int bestScore = int.MaxValue;

        for (int i = 0; i < 40; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(30f, 42f);
            Vector3 c = playerPos + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;

            if (c.x < groundBounds.min.x + margin || c.x > groundBounds.max.x - margin) continue;
            if (c.z < groundBounds.min.z + margin || c.z > groundBounds.max.z - margin) continue;

            if (!Physics.Raycast(new Vector3(c.x, top + 60f, c.z), Vector3.down, out RaycastHit hit, 140f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (hit.collider.gameObject != ground) continue;

            int n = Physics.OverlapSphereNonAlloc(hit.point + Vector3.up * 3f, mountainRadius * 0.8f, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            int score = 0;
            for (int k = 0; k < n; k++)
                if (overlapBuffer[k].gameObject != ground) score++;

            if (score < bestScore)
            {
                bestScore = score;
                best = hit.point;
                if (score == 0) break;
            }
        }

        return best;
    }

    private GameObject BuildMountain(Vector3 center)
    {
        GameObject go = new GameObject("MontañaPure", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.transform.position = center;

        domeMesh = BuildDome(mountainRadius, mountainHeight);
        go.GetComponent<MeshFilter>().sharedMesh = domeMesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = MakeLit(new Color(0.97f, 0.89f, 0.62f), 0.4f);

        // Pella de mantequilla en la cima.
        GameObject butter = GameObject.CreatePrimitive(PrimitiveType.Cube);
        butter.name = "Mantequilla";
        Destroy(butter.GetComponent<Collider>());
        butter.transform.SetParent(go.transform, false);
        butter.transform.localPosition = new Vector3(0f, mountainHeight + 0.45f, 0f);
        butter.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
        butter.transform.localScale = new Vector3(3.2f, 1.3f, 2.2f);
        butter.GetComponent<Renderer>().sharedMaterial = MakeLit(new Color(1f, 0.9f, 0.35f), 0.7f);

        return go;
    }

    // Domo de pure: una parabola (suave en la cima, pendiente moderada en el borde) con bultos de ruido y falda hundida.
    private static Mesh BuildDome(float radius, float height)
    {
        const int rings = 28, segments = 56;
        List<Vector3> verts = new List<Vector3>();

        verts.Add(new Vector3(0f, height, 0f));
        for (int i = 1; i <= rings; i++)
        {
            float s = i / (float)rings;
            for (int j = 0; j < segments; j++)
            {
                float a = Mathf.PI * 2f * j / segments;
                float x = Mathf.Cos(a) * s * radius, z = Mathf.Sin(a) * s * radius;
                float bump = (Mathf.PerlinNoise(x * 0.13f + 50f, z * 0.13f + 50f) - 0.5f) * 1.4f * (1f - s);
                verts.Add(new Vector3(x, height * (1f - s * s) + bump, z));
            }
        }

        // Falda por debajo del suelo para que no se vea el borde.
        for (int j = 0; j < segments; j++)
        {
            float a = Mathf.PI * 2f * j / segments;
            verts.Add(new Vector3(Mathf.Cos(a) * radius * 1.04f, -1.5f, Mathf.Sin(a) * radius * 1.04f));
        }

        List<int> tris = new List<int>();
        for (int j = 0; j < segments; j++)
        {
            int j1 = (j + 1) % segments;
            tris.Add(0); tris.Add(1 + j1); tris.Add(1 + j);
        }

        for (int i = 1; i <= rings; i++)
        {
            int r0 = 1 + (i - 1) * segments;
            int r1 = 1 + i * segments;   // el ultimo "anillo" es la falda
            for (int j = 0; j < segments; j++)
            {
                int j1 = (j + 1) % segments;
                tris.Add(r0 + j); tris.Add(r1 + j1); tris.Add(r1 + j);
                tris.Add(r0 + j); tris.Add(r0 + j1); tris.Add(r1 + j1);
            }
        }

        // Si el orden de los vertices saliera hacia dentro, se da la vuelta a todos los triangulos.
        Vector3 n = Vector3.Cross(verts[tris[1]] - verts[tris[0]], verts[tris[2]] - verts[tris[0]]);
        if (n.y < 0f)
            for (int k = 0; k < tris.Count; k += 3) { int tmp = tris[k + 1]; tris[k + 1] = tris[k + 2]; tris[k + 2] = tmp; }

        Mesh mesh = new Mesh { name = "DomoPure" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Los arboles y rocas de MapDecorator que quedarian dentro de la montaña se esconden (vuelven al terminar).
    private void HideDecorUnder(Vector3 center, float radius)
    {
        GameObject decor = GameObject.Find("Decoracion");
        if (decor == null) return;

        float r2 = radius * radius;
        foreach (Transform child in decor.transform)
        {
            if (!child.gameObject.activeSelf) continue;

            float dx = child.position.x - center.x, dz = child.position.z - center.z;
            if (dx * dx + dz * dz < r2)
            {
                child.gameObject.SetActive(false);
                hiddenDecor.Add(child.gameObject);
            }
        }
    }

    // ------------------------------------------------------------------------- Caldo

    private void BuildWater()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Plane);
        go.name = "CaldoPollo";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localScale = new Vector3((groundBounds.size.x + 200f) / 10f, 1f, (groundBounds.size.z + 200f) / 10f);
        go.transform.position = new Vector3(groundBounds.center.x, top - 0.6f, groundBounds.center.z);

        Renderer r = go.GetComponent<Renderer>();
        waterMat = MakeWaterMaterial();
        r.sharedMaterial = waterMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        water = go.transform;

        BuildFloaters();
        BuildParticles();
    }

    private Material MakeWaterMaterial()
    {
        Texture2D tex = MakeBrothTexture();
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        Material m;

        if (shader != null)
        {
            m = new Material(shader);
            m.SetFloat("_Surface", 1f);                 // transparente
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", 5f);                // SrcAlpha
            m.SetFloat("_DstBlend", 10f);               // OneMinusSrcAlpha
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", 1f);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", 10f);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            m.SetFloat("_Smoothness", 0.92f);
            m.SetFloat("_Metallic", 0f);
        }
        else
        {
            m = new Material(Shader.Find("Sprites/Default"));
        }

        Color tint = new Color(1f, 1f, 1f, 0.85f);
        m.color = tint;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
        m.mainTexture = tex;
        m.mainTextureScale = new Vector2(45f, 45f);
        return m;
    }

    // Caldo de pollo: dorado con remolinos y manchitas de grasa.
    private static Texture2D MakeBrothTexture()
    {
        const int res = 256;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGB24, true);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        tex.anisoLevel = 4;

        Color deep = new Color(0.86f, 0.58f, 0.14f);
        Color light = new Color(0.99f, 0.82f, 0.38f);
        Color fat = new Color(1f, 0.93f, 0.62f);

        Color[] px = new Color[res * res];
        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float u = x / (float)res, v = y / (float)res;
                float big = Seamless(u, v, 4f, 13f);
                float mid = Seamless(u, v, 12f, 41f);
                float spot = Seamless(u, v, 26f, 67f);

                Color c = Color.Lerp(deep, light, Mathf.Clamp01(big * 0.65f + mid * 0.35f));
                if (spot > 0.64f) c = Color.Lerp(c, fat, Mathf.Clamp01((spot - 0.64f) * 7f));   // ojos de grasa
                px[y * res + x] = c;
            }
        }

        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    private static float Seamless(float u, float v, float freq, float offset)
    {
        float x = u * freq, y = v * freq;
        float a = Mathf.PerlinNoise(x + offset, y + offset);
        float b = Mathf.PerlinNoise(x - freq + offset, y + offset);
        float c = Mathf.PerlinNoise(x + offset, y - freq + offset);
        float d = Mathf.PerlinNoise(x - freq + offset, y - freq + offset);
        return a * (1f - u) * (1f - v) + b * u * (1f - v) + c * (1f - u) * v + d * u * v;
    }

    // Rodajas de zanahoria y guisantes flotando en el caldo.
    private void BuildFloaters()
    {
        Material carrot = MakeLit(new Color(0.95f, 0.5f, 0.1f), 0.5f);
        Material pea = MakeLit(new Color(0.38f, 0.72f, 0.2f), 0.6f);

        for (int i = 0; i < 130; i++)
        {
            bool isCarrot = i < 70;
            GameObject go = new GameObject(isCarrot ? "Zanahoria" : "Guisante", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);

            go.GetComponent<MeshFilter>().sharedMesh = isCarrot ? SauceFX.CylinderMesh() : SauceFX.SphereMesh();
            go.GetComponent<MeshRenderer>().sharedMaterial = isCarrot ? carrot : pea;
            go.transform.localScale = isCarrot ? new Vector3(0.8f, 0.05f, 0.8f) : Vector3.one * 0.3f;

            Floater f = new Floater
            {
                t = go.transform,
                xz = new Vector2(Random.Range(groundBounds.min.x, groundBounds.max.x), Random.Range(groundBounds.min.z, groundBounds.max.z)),
                phase = Random.Range(0f, 6.28f),
                drift = Random.Range(1f, 4f)
            };
            floaters.Add(f);
        }
    }

    private void BuildParticles()
    {
        // Vapor: nubes suaves que suben despacio.
        steam = SauceFX.NewSystem("Vapor", transform, player.position, SauceFX.SoftMaterial());
        steam.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);   // la caja emite hacia arriba

        ParticleSystem.MainModule m = steam.main;
        m.loop = true;
        m.startLifetime = new ParticleSystem.MinMaxCurve(4f, 6f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
        m.startSize = new ParticleSystem.MinMaxCurve(5f, 9f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = Color.white;
        m.maxParticles = 300;

        ParticleSystem.EmissionModule e = steam.emission;
        e.rateOverTime = 25f;

        ParticleSystem.ShapeModule s = steam.shape;
        s.shapeType = ParticleSystemShapeType.Box;
        s.scale = new Vector3(70f, 70f, 0.1f);

        ParticleSystem.ColorOverLifetimeModule c = steam.colorOverLifetime;
        c.enabled = true;
        c.color = SauceFX.MakeGradient(
            new Color(1f, 0.97f, 0.9f, 0f),
            new Color(1f, 0.97f, 0.9f, 0.14f),
            new Color(1f, 0.97f, 0.9f, 0.09f),
            new Color(1f, 0.97f, 0.9f, 0f));

        steam.Play();

        // Burbujas: aros que aparecen y se abren en la superficie.
        bubbles = SauceFX.NewSystem("Burbujas", transform, player.position, SauceFX.RingMaterial());

        ParticleSystem.MainModule bm = bubbles.main;
        bm.loop = true;
        bm.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
        bm.startSpeed = 0f;
        bm.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
        bm.startColor = Color.white;
        bm.maxParticles = 300;

        ParticleSystem.EmissionModule be = bubbles.emission;
        be.rateOverTime = 90f;

        ParticleSystem.ShapeModule bs = bubbles.shape;
        bs.shapeType = ParticleSystemShapeType.Box;
        bs.scale = new Vector3(40f, 0.05f, 40f);

        ParticleSystem.ColorOverLifetimeModule bc = bubbles.colorOverLifetime;
        bc.enabled = true;
        bc.color = SauceFX.MakeGradient(
            new Color(1f, 0.9f, 0.5f, 0.9f),
            new Color(1f, 0.9f, 0.5f, 0.7f),
            new Color(1f, 0.9f, 0.5f, 0.3f),
            new Color(1f, 0.9f, 0.5f, 0f));

        ParticleSystem.SizeOverLifetimeModule bz = bubbles.sizeOverLifetime;
        bz.enabled = true;
        bz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.3f, 1f, 1f));

        bubbles.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        bubbles.Play();
    }

    // ----------------------------------------------------------------------------- HUD

    private void BuildHud()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 4000;

        titleText = NewText("Titulo", 40, -80f);
        bigText = NewText("Numero", 130, -190f);
    }

    private Text NewText(string objName, int size, float y)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform));
        go.transform.SetParent(transform, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(1600f, size * 1.4f);
        rt.anchoredPosition = new Vector2(0f, y);

        Text t = go.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.UpperCenter;
        t.color = Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;

        Outline o = go.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.9f);
        o.effectDistance = new Vector2(3f, -3f);
        return t;
    }

    // ----------------------------------------------------------------------- Materiales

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
}
