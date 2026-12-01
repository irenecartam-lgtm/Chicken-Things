using UnityEngine;

// Desatasca a un enemigo de tierra: si lleva un rato sin avanzar y el jugador esta lejos,
// primero le da un salto hacia el jugador y, si sigue igual, lo recoloca a medio camino.
// Lo anade WaveSpawner a cada enemigo de tierra que crea (no hace falta tocar los prefabs).
public class StuckRescue : MonoBehaviour
{
    [Tooltip("Cada cuantos segundos se mira si se ha movido.")]
    public float checkInterval = 0.5f;
    [Tooltip("Segundos sin avanzar antes de actuar.")]
    public float stuckAfter = 2.5f;
    [Tooltip("Metros que tiene que haberse movido en cada comprobacion para no contar como atascado.")]
    public float minMove = 0.2f;
    [Tooltip("Cerca del jugador no se actua (esta atacando, no atascado).")]
    public float minPlayerDistance = 5f;

    private Rigidbody rb;
    private Transform player;
    private Vector3 lastPos;
    private float nextCheck;
    private float stuckTime;
    private int attempts;

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        lastPos = transform.position;
        nextCheck = Time.time + checkInterval;
    }

    private void Update()
    {
        if (rb == null || rb.isKinematic || Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;

        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p == null) return;
            player = p.transform;
        }

        Vector3 pos = transform.position;
        Vector3 moved = pos - lastPos;
        moved.y = 0f;
        lastPos = pos;

        Vector3 toPlayer = player.position - pos;
        toPlayer.y = 0f;
        float dist = toPlayer.magnitude;

        // Pegado al suelo por el queso (X congelada) o cerca del jugador: no cuenta como atascado.
        bool rooted = (rb.constraints & RigidbodyConstraints.FreezePositionX) != 0;
        if (rooted || dist < minPlayerDistance)
        {
            stuckTime = 0f;
            return;
        }

        if (moved.magnitude >= minMove)
        {
            stuckTime = 0f;
            attempts = 0;
            return;
        }

        stuckTime += checkInterval;
        if (stuckTime < stuckAfter) return;
        stuckTime = 0f;
        attempts++;

        Vector3 dir = toPlayer / dist;
        if (attempts == 1 || dist < 10f) Jump(dir);
        else Teleport(pos, dir, dist);
    }

    private void Jump(Vector3 dir)
    {
        rb.AddForce(dir * 3f + Vector3.up * 6f, ForceMode.VelocityChange);
    }

    // Lo coloca sobre el suelo a medio camino del jugador (como mucho 8 m mas alla).
    private void Teleport(Vector3 pos, Vector3 dir, float dist)
    {
        Vector3 target = pos + dir * Mathf.Min(dist * 0.5f, 8f);
        Vector3 from = new Vector3(target.x, pos.y + 25f, target.z);

        RaycastHit best = default;
        float bestDistance = float.MaxValue;
        bool found = false;

        foreach (RaycastHit hit in Physics.RaycastAll(from, Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.CompareTag("Player")) continue;
            if (hit.collider.GetComponentInParent<EnemyHealth>() != null) continue;
            if (hit.distance < bestDistance)
            {
                bestDistance = hit.distance;
                best = hit;
                found = true;
            }
        }

        if (!found) return;

        Vector3 p = best.point + Vector3.up * 1.1f;
        rb.position = p;
        transform.position = p;
        rb.linearVelocity = Vector3.zero;
        lastPos = p;
        attempts = 0;
    }
}
