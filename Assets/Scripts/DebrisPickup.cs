using UnityEngine;

// Va en cada bolita (resto) que deja un enemigo al morir. Lo anade DeathDebris.Burst().
// Cuando el jugador se acerca, la bolita vuela hacia el y se recoge: suma al contador
// de SauceInventory. Los parametros (radios, velocidad...) se ajustan en SauceInventory.
public class DebrisPickup : MonoBehaviour
{
    [Tooltip("Cuantas bolitas suma al recogerlo (un bote de salsa vale varias).")]
    public int value = 1;

    private float age;
    private bool popping;
    private Vector3 popFrom, popTo;
    private const float PopTime = 0.45f;

    // El resto sale disparado desde donde murio el enemigo y cae en un arco hasta su sitio.
    public void Launch(Vector3 from, Vector3 to)
    {
        popping = true;
        popFrom = from;
        popTo = to;
        transform.position = from;
    }

    private void Update()
    {
        SauceInventory inv = SauceInventory.Instance;
        if (inv == null) return;

        // Una pausa corta antes de poder cogerla: asi no se aspiran en el mismo instante de morir el enemigo.
        age += Time.deltaTime;

        if (popping)
        {
            float k = Mathf.Clamp01(age / PopTime);
            Vector3 p = Vector3.Lerp(popFrom, popTo, k);
            p.y += Mathf.Sin(k * Mathf.PI) * 1.3f;
            transform.position = p;
            if (k >= 1f) popping = false;
        }

        if (age < inv.pickupDelay) return;

        Transform player = inv.PlayerTransform;
        if (player == null) return;

        Vector3 target = player.position + Vector3.up * inv.pickupHeight;
        Vector3 toPlayer = target - transform.position;
        float distance = toPlayer.magnitude;

        if (distance <= inv.collectRadius)
        {
            inv.Collect(value);
            Destroy(gameObject);
            return;
        }

        if (distance <= inv.magnetRadius)
        {
            // Cuanto mas cerca, mas rapido vuela hacia el jugador.
            float closeness = 1f - distance / inv.magnetRadius;
            float speed = Mathf.Lerp(inv.magnetMinSpeed, inv.magnetMaxSpeed, closeness);
            float step = Mathf.Min(speed * Time.deltaTime, distance);
            transform.position += toPlayer / distance * step;
        }
    }
}
