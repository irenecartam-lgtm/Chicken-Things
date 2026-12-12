using UnityEngine;

// Bola de fuego del jefe (El Pollo). La lanza EnemyBoss con BossFireball.Spawn(...).
// Vuela recta; si toca al jugador le quita vida, y si toca el suelo o una pared se apaga.
// Ni el jefe ni los demas enemigos la detienen.
public class BossFireball : MonoBehaviour
{
    private Vector3 direction;
    private float speed;
    private int damage;
    private float radius;
    private Transform owner;
    private float age;

    private const float Lifetime = 6f;

    public static BossFireball Spawn(Vector3 position, Vector3 direction, float speed, int damage, float size, Transform owner)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "BolaDeFuego";
        Destroy(go.GetComponent<Collider>());   // el impacto se calcula con un rayo en Update, no con fisica
        go.transform.position = position;
        go.transform.localScale = Vector3.one * Mathf.Max(0.1f, size);

        Renderer r = go.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.sharedMaterial = MakeFireMaterial();

        // Estela de fuego.
        TrailRenderer trail = go.AddComponent<TrailRenderer>();
        trail.time = 0.35f;
        trail.startWidth = size * 0.9f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.1f;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.sharedMaterial = MakeTrailMaterial();
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.85f, 0.2f), 0f), new GradientColorKey(new Color(1f, 0.25f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = g;

        BossFireball fb = go.AddComponent<BossFireball>();
        fb.direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        fb.speed = speed;
        fb.damage = damage;
        fb.radius = Mathf.Max(0.1f, size * 0.5f);
        fb.owner = owner;
        return fb;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= Lifetime) { Destroy(gameObject); return; }

        float step = speed * Time.deltaTime;

        RaycastHit[] hits = Physics.SphereCastAll(transform.position, radius * 0.8f, direction, step,
                                                  ~0, QueryTriggerInteraction.Ignore);

        // El impacto valido mas cercano.
        float best = float.MaxValue;
        RaycastHit bestHit = default;
        bool found = false;

        foreach (RaycastHit h in hits)
        {
            Transform t = h.collider.transform;
            if (owner != null && (t == owner || t.IsChildOf(owner))) continue;
            if (h.collider.GetComponentInParent<EnemyHealth>() != null) continue;   // los enemigos no la frenan
            if (h.collider.GetComponentInParent<BossFireball>() != null) continue;
            if (h.distance < best) { best = h.distance; bestHit = h; found = true; }
        }

        if (found)
        {
            if (bestHit.collider.CompareTag("Player") || bestHit.collider.GetComponentInParent<PlayerController>() != null)
            {
                if (GameManager.instance != null) GameManager.instance.TakeDamage(damage);
            }

            SauceFX.SmokePuff(bestHit.point, 0.6f);
            Destroy(gameObject);
            return;
        }

        transform.position += direction * step;
    }

    private static Material fireMat, trailMat;

    private static Material MakeFireMaterial()
    {
        if (fireMat != null) return fireMat;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        fireMat = new Material(shader);
        Color c = new Color(1f, 0.45f, 0.05f);
        fireMat.color = c;
        if (fireMat.HasProperty("_BaseColor")) fireMat.SetColor("_BaseColor", c);
        if (fireMat.HasProperty("_EmissionColor"))
        {
            fireMat.EnableKeyword("_EMISSION");
            fireMat.SetColor("_EmissionColor", new Color(1f, 0.5f, 0.1f) * 2.5f);
        }
        return fireMat;
    }

    private static Material MakeTrailMaterial()
    {
        if (trailMat != null) return trailMat;

        Shader shader = Shader.Find("Sprites/Default");
        trailMat = new Material(shader);
        return trailMat;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        fireMat = null;
        trailMat = null;
    }
}
