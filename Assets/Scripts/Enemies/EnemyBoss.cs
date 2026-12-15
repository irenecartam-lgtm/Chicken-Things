using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// JEFE FINAL: EL POLLO.
// Cae del cielo y va alternando: perseguir -> un ataque -> descanso (cuando es mas facil darle).
// Ataques: SALTO APLASTANTE (cae donde estabas y hace daño en area),
//          EMBESTIDA (tiembla y carga en linea recta), BOLAS DE FUEGO (rafagas en abanico)
//          y CRIAS (saca fingers alrededor). Mientras persigue tambien escupe alguna bola suelta.
// Con menos de la mitad de vida se enfada: va mas rapido, descansa menos, salta dos veces
// y escupe mas bolas.
// Al morir: victoria.
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(EnemyHealth))]
public class EnemyBoss : MonoBehaviour
{
    [Header("Movimiento")]
    public float speed = 4.5f;
    public float acceleration = 15f;
    public float turnSpeed = 6f;
    [Tooltip("Segundos persiguiendo antes de cada ataque.")]
    public float chaseTime = 1.5f;
    [Tooltip("Segundos quieto despues de cada ataque.")]
    public float recoverTime = 0.8f;

    [Header("Salto aplastante")]
    public float stompWindup = 0.6f;
    [Tooltip("Segundos en el aire.")]
    public float stompAirTime = 0.9f;
    public float stompRadius = 4f;
    public int stompDamage = 2;
    public float stompPush = 10f;

    [Header("Embestida")]
    public float chargeWindup = 0.8f;
    public float chargeSpeed = 15f;
    public float chargeTime = 1.3f;
    public int chargeDamage = 3;
    public float chargeShake = 0.1f;

    [Header("Bolas de fuego")]
    public float fireballWindup = 0.5f;
    [Tooltip("Bolas por rafaga (en abanico). Enfadado saca 2 mas.")]
    public int fireballsPerVolley = 3;
    [Tooltip("Rafagas seguidas en cada ataque. Enfadado hace 1 mas.")]
    public int fireballVolleys = 2;
    [Tooltip("Angulo entre bola y bola del abanico.")]
    public float fireballSpread = 15f;
    public float fireballSpeed = 12f;
    public int fireballDamage = 1;
    public float fireballSize = 0.6f;
    [Tooltip("Mientras persigue escupe una bola suelta cada estos segundos. 0 = no.")]
    public float fireballWhileChasing = 1.5f;

    [Header("Crias")]
    [Tooltip("Enemigo que invoca (arrastra aqui el prefab del finger). Vacio = no invoca.")]
    public GameObject minionPrefab;
    public int minionsPerSummon = 3;
    public int maxMinions = 6;

    [Header("Fase 2 (enfadado)")]
    [Range(0f, 1f)] public float enrageAtHealth = 0.5f;
    public float enrageSpeedMultiplier = 1.4f;

    [Header("Daño por contacto")]
    public int contactDamage = 1;
    public float damageCooldown = 1f;

    [Header("Barra de vida")]
    public string bossName = "EL POLLO";

    [Header("Visual")]
    [Tooltip("Hijo con el modelo 3D. Si se deja vacio se usa el primer hijo.")]
    public Transform model;

    [Header("Diagnostico")]
    public string currentAction;
    public bool enraged;

    private static readonly WaitForFixedUpdate Fixed = new WaitForFixedUpdate();

    private Rigidbody rb;
    private Collider col;
    private EnemyHealth health;
    private Transform player;
    private Rigidbody playerRb;
    private float lastDamageTime = -999f;
    private Vector3 modelStartPos, modelStartScale;
    private readonly List<GameObject> minions = new List<GameObject>();
    private bool started, introDone, charging;
    private Vector3 chargeDir;
    private int lastAttack = -1;

    private GameObject barCanvas;
    private RectTransform barFill;

    private float Rage => enraged ? enrageSpeedMultiplier : 1f;

    // ------------------------------------------------------------ Ciclo de vida
    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        health = GetComponent<EnemyHealth>();

        rb.freezeRotation = true;
        rb.useGravity = true;
        rb.mass = Mathf.Max(rb.mass, 30f);   // pesado: los disparos casi no lo empujan

        if (col != null)
        {
            PhysicsMaterial slippery = new PhysicsMaterial("JefeSinRoce");
            slippery.dynamicFriction = 0f;
            slippery.staticFriction = 0f;
            slippery.frictionCombine = PhysicsMaterialCombine.Minimum;
            slippery.bounciness = 0f;
            slippery.bounceCombine = PhysicsMaterialCombine.Minimum;
            col.material = slippery;
        }

        if (model == null && transform.childCount > 0) model = transform.GetChild(0);
        if (model != null)
        {
            modelStartPos = model.localPosition;
            modelStartScale = model.localScale;
        }
    }

    private void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p != null)
        {
            player = p.transform;
            playerRb = p.GetComponent<Rigidbody>();
        }

        BuildBar();
        health.OnHealthChanged += HandleHealthChanged;
        health.OnDied += HandleDied;

        started = true;
        StartCoroutine(Brain());
    }

    // El queso lo apaga: se paran los ataques y al volver empieza otra vez a perseguir.
    private void OnEnable()
    {
        if (started) StartCoroutine(Brain());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        charging = false;
        ResetModel();
    }

    private void OnDestroy()
    {
        if (health != null)
        {
            health.OnHealthChanged -= HandleHealthChanged;
            health.OnDied -= HandleDied;
        }
        if (barCanvas != null) Destroy(barCanvas);
        KillMinions();
    }

    // ------------------------------------------------------------ Cerebro
    private IEnumerator Brain()
    {
        if (!introDone)
        {
            yield return Intro();
            introDone = true;
        }

        while (true)
        {
            if (player == null) { yield return null; continue; }

            yield return Chase(chaseTime / Rage);

            int attack = PickAttack();
            lastAttack = attack;

            if (attack == 0)
            {
                yield return Stomp();
                if (enraged) yield return Stomp();   // enfadado: doble salto
            }
            else if (attack == 1) yield return Charge();
            else if (attack == 2) yield return Summon();
            else yield return Fireballs();

            yield return Idle(recoverTime / Rage, "Descanso");
        }
    }

    // 0 = salto, 1 = embestida, 2 = crias, 3 = bolas de fuego. No repite el mismo ataque dos veces seguidas.
    private int PickAttack()
    {
        List<int> options = new List<int> { 0, 1, 3 };
        if (minionPrefab != null && AliveMinions() < maxMinions) options.Add(2);
        if (options.Count > 1) options.Remove(lastAttack);
        return options[Random.Range(0, options.Count)];
    }

    // Cae del cielo y aterriza con onda expansiva.
    private IEnumerator Intro()
    {
        currentAction = "Entrada";
        float t = 0f;
        yield return Fixed;
        while (t < 4f && !IsGrounded())
        {
            t += Time.fixedDeltaTime;
            yield return Fixed;
        }
        Land();
        yield return Idle(1f, "Entrada");
    }

    private IEnumerator Chase(float duration)
    {
        currentAction = "Perseguir";
        float t = 0f;
        float shootTimer = fireballWhileChasing * 0.5f;
        while (t < duration)
        {
            t += Time.fixedDeltaTime;
            Vector3 dir = DirToPlayer();
            MoveHorizontal(dir * speed * Rage);
            Face(dir);

            // Bola suelta de vez en cuando, para que no se pueda estar lejos tranquilo.
            if (fireballWhileChasing > 0f)
            {
                shootTimer -= Time.fixedDeltaTime * Rage;
                if (shootTimer <= 0f)
                {
                    shootTimer = fireballWhileChasing;
                    ShootFan(1);
                }
            }
            yield return Fixed;
        }
    }

    // Quieto mirando al jugador.
    private IEnumerator Idle(float duration, string label)
    {
        currentAction = label;
        float t = 0f;
        while (t < duration)
        {
            t += Time.fixedDeltaTime;
            MoveHorizontal(Vector3.zero);
            Face(DirToPlayer());
            yield return Fixed;
        }
    }

    // ------------------------------------------------------------ Ataques
    private IEnumerator Stomp()
    {
        currentAction = "Salto";

        // Se agacha (aviso).
        float wind = stompWindup / Rage;
        float t = 0f;
        while (t < wind)
        {
            t += Time.fixedDeltaTime;
            MoveHorizontal(Vector3.zero);
            Face(DirToPlayer());
            Squash(1f - 0.25f * (t / wind));
            yield return Fixed;
        }
        Squash(1f);

        // Salta hacia donde esta el jugador AHORA: si te mueves, te esquivas.
        Vector3 delta = player.position - transform.position;
        delta.y = 0f;
        float air = stompAirTime;
        float g = -Physics.gravity.y;
        rb.linearVelocity = new Vector3(delta.x / air, g * air * 0.5f, delta.z / air);

        t = 0f;
        yield return Fixed;
        while (t < air * 2f)
        {
            t += Time.fixedDeltaTime;
            if (t > air * 0.5f && IsGrounded()) break;
            yield return Fixed;
        }

        Land();
    }

    private IEnumerator Charge()
    {
        currentAction = "Embestida";

        // Tiembla (aviso).
        float wind = chargeWindup / Rage;
        float t = 0f;
        while (t < wind)
        {
            t += Time.fixedDeltaTime;
            MoveHorizontal(Vector3.zero);
            Face(DirToPlayer());
            if (model != null) model.localPosition = modelStartPos + Random.insideUnitSphere * chargeShake;
            yield return Fixed;
        }
        ResetModel();

        chargeDir = DirToPlayer();
        transform.rotation = Quaternion.LookRotation(chargeDir, Vector3.up);
        charging = true;

        t = 0f;
        while (charging && t < chargeTime)
        {
            t += Time.fixedDeltaTime;
            Vector3 v = rb.linearVelocity;
            float s = chargeSpeed * Rage;
            rb.linearVelocity = new Vector3(chargeDir.x * s, v.y, chargeDir.z * s);
            yield return Fixed;
        }
        charging = false;
    }

    private IEnumerator Fireballs()
    {
        currentAction = "Bolas de fuego";

        // Aviso: se infla un momento antes de escupir.
        float wind = fireballWindup / Rage;
        float t = 0f;
        while (t < wind)
        {
            t += Time.fixedDeltaTime;
            MoveHorizontal(Vector3.zero);
            Face(DirToPlayer());
            Squash(1f + 0.2f * (t / wind));
            yield return Fixed;
        }
        Squash(1f);

        int volleys = fireballVolleys + (enraged ? 1 : 0);
        int perVolley = fireballsPerVolley + (enraged ? 2 : 0);
        for (int v = 0; v < volleys; v++)
        {
            ShootFan(perVolley);
            yield return Idle(0.35f, "Bolas de fuego");
        }
    }

    // Abanico de bolas hacia el jugador, saliendo de la parte alta del pollo.
    private void ShootFan(int count)
    {
        if (player == null) return;

        Bounds b = col != null ? col.bounds : new Bounds(transform.position + Vector3.up, Vector3.one * 2f);
        Vector3 forward = DirToPlayer();
        Vector3 origin = new Vector3(b.center.x, b.center.y + b.extents.y * 0.4f, b.center.z)
                       + forward * (Mathf.Max(b.extents.x, b.extents.z) + 0.4f);

        Vector3 aim = (player.position + Vector3.up * 0.5f) - origin;
        if (aim.sqrMagnitude < 0.01f) aim = forward;

        for (int i = 0; i < count; i++)
        {
            float angle = (i - (count - 1) * 0.5f) * fireballSpread;
            Vector3 dir = Quaternion.AngleAxis(angle, Vector3.up) * aim.normalized;
            BossFireball.Spawn(origin, dir, fireballSpeed, fireballDamage, fireballSize, transform);
        }

        GameAudio.Play(Sfx.Ignite, origin);
    }

    private IEnumerator Summon()
    {
        currentAction = "Crias";

        // Saltito y salen los fingers alrededor.
        rb.linearVelocity = new Vector3(0f, 5f, 0f);
        yield return Idle(0.5f, "Crias");

        int toSpawn = Mathf.Min(minionsPerSummon, maxMinions - AliveMinions());
        for (int i = 0; i < toSpawn; i++)
        {
            float angle = (i * 360f / Mathf.Max(1, toSpawn) + Random.Range(-20f, 20f)) * Mathf.Deg2Rad;
            Vector3 pos = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 3f + Vector3.up;

            GameObject m = Instantiate(minionPrefab, pos, Quaternion.identity);
            minions.Add(m);

            // Las crias no bloquean al jefe cuando embiste.
            Collider mc = m.GetComponent<Collider>();
            if (mc != null && col != null) Physics.IgnoreCollision(col, mc);
        }

        GameAudio.Play(Sfx.Pickup, transform.position);
        yield return Idle(0.5f, "Crias");
    }

    // Aterrizaje: onda expansiva y daño en area.
    private void Land()
    {
        Vector3 v = rb.linearVelocity;
        rb.linearVelocity = new Vector3(0f, Mathf.Min(0f, v.y), 0f);

        GameAudio.Play(Sfx.Explosion, transform.position);
        StartCoroutine(Shockwave());

        if (player == null) return;

        Vector3 d = player.position - transform.position;
        d.y = 0f;
        if (d.magnitude > stompRadius) return;

        HitPlayer(stompDamage, true);
        if (playerRb != null)
        {
            Vector3 push = (d.sqrMagnitude > 0.01f ? d.normalized : transform.forward) + Vector3.up * 0.5f;
            playerRb.AddForce(push * stompPush, ForceMode.VelocityChange);
        }
    }

    // Disco plano que crece hasta el radio del golpe: asi el jugador ve hasta donde llega.
    private IEnumerator Shockwave()
    {
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "OndaJefe";
        Destroy(ring.GetComponent<Collider>());
        Destroy(ring, 0.5f);   // por si esta corrutina se corta

        float groundY = col != null ? col.bounds.min.y : transform.position.y;
        ring.transform.position = new Vector3(transform.position.x, groundY + 0.05f, transform.position.z);
        ring.GetComponent<Renderer>().material.color = new Color(1f, 0.8f, 0.4f);

        float t = 0f;
        const float duration = 0.3f;
        while (t < duration && ring != null)
        {
            t += Time.deltaTime;
            float size = Mathf.Lerp(0.5f, stompRadius * 2f, t / duration);
            ring.transform.localScale = new Vector3(size, 0.03f, size);
            yield return null;
        }
        if (ring != null) Destroy(ring);
    }

    // ------------------------------------------------------------ Colisiones
    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Player"))
        {
            HitPlayer(charging ? chargeDamage : contactDamage, charging);
            if (charging && playerRb != null)
                playerRb.AddForce((chargeDir + Vector3.up * 0.4f) * stompPush, ForceMode.VelocityChange);
            charging = false;
            return;
        }

        if (!charging) return;
        if (collision.collider.GetComponentInParent<EnemyHealth>() != null) return;   // atraviesa a otros enemigos

        // Choca contra una pared o una montaña: se para (y descansa, momento para darle).
        Vector3 normal = collision.GetContact(0).normal;
        if (Mathf.Abs(normal.y) < 0.5f)
        {
            charging = false;
            GameAudio.Play(Sfx.Hit, transform.position);
        }
    }

    private void OnCollisionStay(Collision collision)
    {
        if (collision.gameObject.CompareTag("Player")) HitPlayer(contactDamage, false);
    }

    private void HitPlayer(int amount, bool ignoreCooldown)
    {
        if (!ignoreCooldown && Time.time - lastDamageTime < damageCooldown) return;
        if (GameManager.instance == null) return;

        lastDamageTime = Time.time;
        GameManager.instance.TakeDamage(amount);
    }

    // ------------------------------------------------------------ Vida
    private void HandleHealthChanged(int current, int max)
    {
        if (barFill != null) barFill.anchorMax = new Vector2(Mathf.Clamp01((float)current / max), 1f);

        if (!enraged && current > 0 && current <= max * enrageAtHealth)
        {
            enraged = true;
            GameAudio.Play(Sfx.Alarm);
            WaveBanner.Show("¡EL POLLO SE HA ENFADADO!", "Ahora es más rápido");
        }
    }

    private void HandleDied(EnemyHealth h)
    {
        KillMinions();
        if (GameManager.instance != null) GameManager.instance.Victory();
    }

    private int AliveMinions()
    {
        minions.RemoveAll(m => m == null);
        return minions.Count;
    }

    private void KillMinions()
    {
        foreach (GameObject m in minions)
            if (m != null) Destroy(m);
        minions.Clear();
    }

    // ------------------------------------------------------------ Barra de vida (arriba en el centro)
    private void BuildBar()
    {
        barCanvas = new GameObject("BossBar_Canvas", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = barCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        CanvasScaler scaler = barCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Image bg = NewImage("Fondo", barCanvas.transform, new Color(0f, 0f, 0f, 0.75f));
        RectTransform bgRt = bg.rectTransform;
        bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 1f);
        bgRt.pivot = new Vector2(0.5f, 1f);
        bgRt.sizeDelta = new Vector2(900f, 34f);
        bgRt.anchoredPosition = new Vector2(0f, -120f);

        Image fill = NewImage("Vida", bg.transform, new Color(0.85f, 0.15f, 0.1f));
        barFill = fill.rectTransform;
        barFill.anchorMin = Vector2.zero;
        barFill.anchorMax = Vector2.one;
        barFill.offsetMin = new Vector2(4f, 4f);
        barFill.offsetMax = new Vector2(-4f, -4f);

        GameObject textGO = new GameObject("Nombre", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGO.transform.SetParent(bg.transform, false);
        Text label = textGO.GetComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 34;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.LowerCenter;
        label.color = Color.white;
        label.text = bossName;
        label.raycastTarget = false;
        RectTransform lrt = label.rectTransform;
        lrt.anchorMin = new Vector2(0f, 1f);
        lrt.anchorMax = new Vector2(1f, 1f);
        lrt.pivot = new Vector2(0.5f, 0f);
        lrt.sizeDelta = new Vector2(0f, 50f);
        lrt.anchoredPosition = new Vector2(0f, 4f);
    }

    private static Image NewImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    // ------------------------------------------------------------ Utilidades
    private Vector3 DirToPlayer()
    {
        if (player == null) return transform.forward;
        Vector3 d = player.position - transform.position;
        d.y = 0f;
        return d.sqrMagnitude > 0.01f ? d.normalized : transform.forward;
    }

    private void MoveHorizontal(Vector3 target)
    {
        Vector3 current = rb.linearVelocity;
        Vector3 horizontal = new Vector3(current.x, 0f, current.z);
        horizontal = Vector3.MoveTowards(horizontal, target, acceleration * Time.fixedDeltaTime);
        rb.linearVelocity = new Vector3(horizontal.x, current.y, horizontal.z);
    }

    private void Face(Vector3 dir)
    {
        Quaternion look = Quaternion.LookRotation(dir, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, turnSpeed * Time.fixedDeltaTime);
    }

    private bool IsGrounded()
    {
        if (col == null) return true;

        Bounds b = col.bounds;
        RaycastHit[] hits = Physics.RaycastAll(b.center, Vector3.down, b.extents.y + 0.25f, ~0,
                                               QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.CompareTag("Player")) continue;
            if (h.collider.GetComponentInParent<EnemyHealth>() != null) continue;
            return true;
        }
        return false;
    }

    // y = 1 normal, y < 1 aplastado (se agacha antes de saltar).
    private void Squash(float y)
    {
        if (model == null) return;
        float wide = 1f + (1f - y) * 0.5f;
        model.localScale = Vector3.Scale(modelStartScale, new Vector3(wide, y, wide));
    }

    private void ResetModel()
    {
        if (model == null) return;
        model.localPosition = modelStartPos;
        model.localScale = modelStartScale;
    }
}