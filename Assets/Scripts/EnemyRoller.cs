using UnityEngine;

// CROQUETA: se acerca despacio, se para a apuntar (tiembla) y sale rodando en linea recta
// hacia donde estaba el jugador. Rebota contra paredes y enemigos y, al acabar la carga,
// se queda mareada un momento (es cuando es mas facil darle).
[DefaultExecutionOrder(-100)]   // su Awake va antes que el de EnemyHealth, que guarda el color original
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(EnemyHealth))]
public class EnemyRoller : MonoBehaviour
{
    public enum State { Approach, Aim, Charge, Dizzy }

    [Header("Acercarse")]
    public float speed = 2f;
    public float acceleration = 15f;
    public float turnSpeed = 8f;
    [Tooltip("Distancia a la que se para y empieza a apuntar.")]
    public float chargeRange = 9f;

    [Header("Apuntar")]
    public float aimTime = 1.2f;
    [Tooltip("Cuanto tiembla el modelo mientras apunta (aviso para el jugador).")]
    public float shakeAmount = 0.08f;

    [Header("Carga rodando")]
    public float chargeSpeed = 9f;
    public float maxChargeTime = 1.8f;
    [Tooltip("Rebotes contra paredes antes de pararse.")]
    public int maxBounces = 1;
    [Tooltip("Radio de la croqueta: decide lo rapido que gira el modelo al rodar.")]
    public float rollRadius = 0.4f;

    [Header("Mareada")]
    public float dizzyTime = 2f;

    [Header("Daño")]
    public int contactDamage = 1;
    public int chargeDamage = 2;
    public float damageCooldown = 1f;

    [Header("Visual")]
    [Tooltip("Hijo con el modelo 3D. Si se deja vacio se usa el primer hijo.")]
    public Transform model;

    [Header("Diagnostico")]
    public State state = State.Approach;

    private Rigidbody rb;
    private Transform player;
    private float stateTimer;
    private Vector3 chargeDir;
    private int bounces;
    private float lastDamageTime = -999f;
    private Vector3 modelStartPos;
    private Quaternion modelStartRot;

    // Pose "tumbada": el modelo es un cilindro largo (una croqueta). Se tumba para que su eje largo quede horizontal
    // y de lado respecto a la direccion de avance, y rueda girando SOBRE ESE EJE, como un rodillo, no de punta.
    private bool hasPose;
    private Quaternion poseLay = Quaternion.identity;
    private Vector3 posePivot;
    private Vector3 poseDrop;
    private float rollAngle;

    [Header("Color de reserva")]
    [Tooltip("Si el modelo llega sin textura (aparece blanco), se pinta de este color de rebozado dorado.")]
    public Color fallbackColor = new Color(0.80f, 0.52f, 0.20f);

    // El modelo del FBX referencia sus texturas por una ruta de otro ordenador: si no estan en el proyecto, sale blanco.
    private void FixUntexturedMaterials()
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            foreach (Material m in r.materials)   // instancias propias de esta croqueta
            {
                if (m == null || m.mainTexture != null) continue;

                m.color = fallbackColor;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", fallbackColor);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            }
        }
    }

    // Ajuste de dificultad hecho por codigo: el prefab guarda los valores viejos (mas rapidos) y mandarian sobre los de arriba.
    // Asi la croqueta nunca es mas rapida ni mas agresiva que esto, aunque el prefab diga otra cosa.
    private const float MaxChargeSpeed = 9f;
    private const float MinAimTime = 1.2f;
    private const float MaxChargeDuration = 1.8f;
    private const int MaxBouncesAllowed = 1;
    private const float MinDizzyTime = 2f;

    private void Awake()
    {
        chargeSpeed = Mathf.Min(chargeSpeed, MaxChargeSpeed);
        aimTime = Mathf.Max(aimTime, MinAimTime);
        maxChargeTime = Mathf.Min(maxChargeTime, MaxChargeDuration);
        maxBounces = Mathf.Min(maxBounces, MaxBouncesAllowed);
        dizzyTime = Mathf.Max(dizzyTime, MinDizzyTime);

        FixUntexturedMaterials();
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;

        // Sin rozamiento, igual que el chaser, para que no se enganche al rodar.
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            PhysicsMaterial slippery = new PhysicsMaterial("CroquetaSinRoce");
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
            modelStartRot = model.localRotation;
            SetupLayPose();
            ApplyPose(Vector3.zero);
        }

        if (GetComponent<EnemyHealthBar>() == null)
            gameObject.AddComponent<EnemyHealthBar>();
    }

    // Mira cual es el eje largo de la malla y calcula como tumbarla sobre el suelo (sin importar como venga orientado el FBX).
    private void SetupLayPose()
    {
        MeshFilter mf = model.GetComponentInChildren<MeshFilter>();
        Transform parent = model.parent;
        if (mf == null || mf.sharedMesh == null || parent == null) return;

        Bounds b = mf.sharedMesh.bounds;
        Vector3 s = mf.transform.lossyScale;
        Vector3 ext = new Vector3(b.extents.x * Mathf.Abs(s.x), b.extents.y * Mathf.Abs(s.y), b.extents.z * Mathf.Abs(s.z));

        int longest = ext.x >= ext.y && ext.x >= ext.z ? 0 : (ext.y >= ext.z ? 1 : 2);
        Vector3 axisLocal = longest == 0 ? Vector3.right : (longest == 1 ? Vector3.up : Vector3.forward);
        float radius = (ext.x + ext.y + ext.z - ext[longest]) * 0.5f;   // media de los dos ejes cortos

        Vector3 longInParent = parent.InverseTransformDirection(mf.transform.TransformDirection(axisLocal)).normalized;
        poseLay = Quaternion.FromToRotation(longInParent, Vector3.right);
        posePivot = parent.InverseTransformPoint(mf.transform.TransformPoint(b.center));

        // Tumbada, la croqueta es mas baja que el collider: se baja para que toque el suelo.
        Collider col = GetComponent<Collider>();
        float bottom = col != null ? col.bounds.extents.y : radius;
        poseDrop = Vector3.down * Mathf.Max(0f, bottom - radius);

        rollRadius = Mathf.Max(0.05f, radius);   // asi el giro coincide con la velocidad del suelo
        hasPose = true;
    }

    private void ApplyPose(Vector3 shake)
    {
        if (!hasPose || model == null) return;

        Quaternion rel = Quaternion.AngleAxis(rollAngle, Vector3.right) * poseLay;
        model.localRotation = rel * modelStartRot;
        model.localPosition = posePivot + rel * (modelStartPos - posePivot) + poseDrop + shake;
    }

    private void Start()
    {
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null) player = playerObj.transform;
        else Debug.LogWarning("[EnemyRoller] No hay objeto con tag Player en la escena.");
    }

    // Si el queso lo desactiva a media carga, al volver empieza de cero.
    private void OnDisable()
    {
        ResetModel();
        state = State.Approach;
    }

    private void FixedUpdate()
    {
        if (player == null) return;

        float dt = Time.fixedDeltaTime;
        stateTimer += dt;

        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        Vector3 dirToPlayer = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : transform.forward;

        switch (state)
        {
            case State.Approach:
                MoveHorizontal(dirToPlayer * speed);
                Face(dirToPlayer);
                if (toPlayer.magnitude <= chargeRange) SetState(State.Aim);
                break;

            case State.Aim:
                MoveHorizontal(Vector3.zero);
                Face(dirToPlayer);
                if (model != null)
                {
                    if (hasPose) ApplyPose(Random.insideUnitSphere * shakeAmount);
                    else model.localPosition = modelStartPos + Random.insideUnitSphere * shakeAmount;
                }

                if (stateTimer >= aimTime)
                {
                    chargeDir = dirToPlayer;
                    bounces = 0;
                    ResetModel();
                    SetState(State.Charge);
                }
                break;

            case State.Charge:
                // Velocidad fija: los disparos no la frenan mientras rueda.
                Vector3 v = rb.linearVelocity;
                rb.linearVelocity = new Vector3(chargeDir.x * chargeSpeed, v.y, chargeDir.z * chargeSpeed);
                transform.rotation = Quaternion.LookRotation(chargeDir, Vector3.up);

                if (model != null)
                {
                    float degrees = chargeSpeed / Mathf.Max(0.05f, rollRadius) * Mathf.Rad2Deg * dt;
                    if (hasPose)
                    {
                        rollAngle += degrees;
                        ApplyPose(Vector3.zero);
                    }
                    else
                    {
                        model.Rotate(transform.right, degrees, Space.World);
                    }
                }

                if (stateTimer >= maxChargeTime) SetState(State.Dizzy);
                break;

            case State.Dizzy:
                MoveHorizontal(Vector3.zero);
                if (model != null)
                {
                    if (hasPose) ApplyPose(Vector3.zero);   // se queda tumbada, parada
                    else model.localRotation = Quaternion.Slerp(model.localRotation, modelStartRot, 5f * dt);
                }

                if (stateTimer >= dizzyTime)
                {
                    ResetModel();
                    SetState(State.Approach);
                }
                break;
        }
    }

    private void SetState(State next)
    {
        state = next;
        stateTimer = 0f;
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

    private void ResetModel()
    {
        if (model == null) return;
        rollAngle = 0f;
        if (hasPose) { ApplyPose(Vector3.zero); return; }
        model.localPosition = modelStartPos;
        model.localRotation = modelStartRot;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Player"))
        {
            HitPlayer(state == State.Charge ? chargeDamage : contactDamage);
            if (state == State.Charge) SetState(State.Dizzy);
            return;
        }

        if (state != State.Charge) return;

        // Solo cuentan los choques laterales (paredes, rocas, otros enemigos), no el suelo.
        Vector3 normal = collision.GetContact(0).normal;
        if (Mathf.Abs(normal.y) > 0.5f) return;

        if (bounces >= maxBounces)
        {
            SetState(State.Dizzy);
            return;
        }

        normal.y = 0f;
        chargeDir = Vector3.Reflect(chargeDir, normal.normalized);
        chargeDir.y = 0f;
        chargeDir.Normalize();
        bounces++;
    }

    private void OnCollisionStay(Collision collision)
    {
        if (collision.gameObject.CompareTag("Player")) HitPlayer(contactDamage);
    }

    private void HitPlayer(int amount)
    {
        if (Time.time - lastDamageTime < damageCooldown) return;
        if (GameManager.instance == null) return;

        lastDamageTime = Time.time;
        GameManager.instance.TakeDamage(amount);
    }
}