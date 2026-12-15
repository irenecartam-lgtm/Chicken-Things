using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Oleadas con flujo continuo: los enemigos van saliendo a goteo desde puntos
// distintos mientras quede presupuesto en la oleada. La oleada termina cuando
// han salido todos Y todos han muerto.
public class WaveSpawner : MonoBehaviour
{
    [Header("Enemigos")]
    public GameObject enemyPrefab;

    [Tooltip("Enemigos totales en la primera oleada.")]
    public int enemiesPerWave = 8;

    [Tooltip("Cuantos enemigos mas trae cada oleada respecto a la anterior.")]
    public int enemiesAddedPerWave = 4;

    [Tooltip("Tope de enemigos vivos a la vez. Mientras se llega al tope, el goteo se pausa.")]
    public int maxAlive = 8;

    [Header("Tabla de oleadas")]
    [Tooltip("Si esta activo, cada oleada sale de la tabla fija del codigo (cantidad, mezcla, ritmo y velocidad) y se ignoran " +
             "los valores sueltos de abajo. Asi los valores guardados en la escena no la pisan.")]
    public bool useWaveTable = true;

    [Header("Enemigo volador (alita)")]
    [Tooltip("Prefab de la alita. Si se deja vacio solo salen enemigos de tierra.")]
    public GameObject flyerPrefab;

    [Tooltip("Proporcion de alitas sobre el total de la oleada.")]
    [Range(0f, 1f)] public float flyerChance = 0.3f;

    [Tooltip("Oleada a partir de la cual empiezan a aparecer alitas.")]
    public int flyerFromWave = 2;

    [Tooltip("Altura a la que aparecen las alitas sobre su punto de spawn.")]
    public float flyerSpawnHeight = 5f;

    [Header("Croqueta (rueda)")]
    [Tooltip("Prefab de la croqueta. Si se deja vacio no sale.")]
    public GameObject rollerPrefab;

    [Tooltip("Proporcion de croquetas sobre el total de la oleada.")]
    [Range(0f, 1f)] public float rollerChance = 0.25f;

    [Tooltip("Oleada a partir de la cual empiezan a aparecer croquetas.")]
    public int rollerFromWave = 3;   // la escena guarda su propio valor: se cambia en el Inspector del WaveSpawner

    [Header("Pollo al curry (zigzag)")]
    [Tooltip("Sale sin prefab: el modelo se construye por codigo.")]
    public bool curryEnabled = true;

    [Tooltip("Proporcion de pollos al curry sobre el total de la oleada.")]
    [Range(0f, 1f)] public float curryChance = 0.3f;

    [Tooltip("Oleada a partir de la cual empiezan a aparecer pollos al curry.")]
    public int curryFromWave = 5;

    [Header("Ritmo de aparicion")]
    [Tooltip("Segundos entre un enemigo y el siguiente, en la primera oleada.")]
    public float spawnInterval = 1.2f;

    [Tooltip("Cuanto se acorta ese intervalo en cada oleada.")]
    public float intervalReductionPerWave = 0.1f;

    [Tooltip("Suelo del intervalo: por rapido que vaya, nunca baja de aqui.")]
    public float minSpawnInterval = 0.25f;

    public float delayBeforeFirstWave = 2f;
    public float delayBetweenWaves = 4f;

    [Header("Evento: la sopa")]
    [Tooltip("En esta oleada no salen enemigos normales: el enemigo es la sopa que inunda el mapa.")]
    public bool soupEnabled = true;
    public int soupWave = 4;   

    [Header("Jefe final: El Pollo")]
    [Tooltip("Prefab del jefe. Si se deja vacio no hay jefe y las oleadas siguen sin fin.")]
    public GameObject bossPrefab;
    [Tooltip("En esta oleada sale el jefe (solo, sin enemigos normales). Al matarlo: victoria.")]
    public int bossWave = 6;
    [Tooltip("Altura desde la que cae el jefe al aparecer.")]
    public float bossSpawnHeight = 10f;

    [Tooltip("Cartel en pantalla al empezar y al terminar cada oleada.")]
    public bool showBanner = true;

    [Header("Puntos de aparicion")]
    [Tooltip("Empties colocados a mano. Opcional: se suman a los del anillo.")]
    public Transform[] spawnPoints;

    [Tooltip("Puntos generados automaticamente en circulo alrededor de este objeto. 0 = ninguno.")]
    public int ringPointCount = 8;
    public float ringRadius = 13f;

    [Tooltip("Dispersion alrededor del punto elegido, para que no salgan siempre en el mismo pixel.")]
    public float spawnSpread = 2.5f;

    [Tooltip("Separacion minima que se intenta mantener con los enemigos ya vivos.")]
    public float minEnemySeparation = 2.5f;

    [Tooltip("Ningun enemigo aparece mas cerca del jugador que esto. Evita que te salgan en la cara.")]
    public float minDistanceFromPlayer = 10f;

    [Header("Limites del mapa")]
    public bool clampToMap = true;
    public Vector2 mapCenter = Vector2.zero;
    [Tooltip("Mitad del lado del suelo. Un Plane con escala 3 mide 30, asi que 14 deja margen.")]
    public float mapHalfSize = 14f;

    [Header("Diagnostico")]
    public int currentWave = 0;
    public int spawnedThisWave = 0;
    public int totalThisWave = 0;

    public int EnemiesAlive => alive.Count;
    public int RemainingToSpawn => Mathf.Max(0, totalThisWave - spawnedThisWave);

    // Enemigos que faltan para acabar la oleada en curso (vivos + los que aun no han salido). 0 si no hay oleada en curso.
    public int EnemiesLeftInWave
    {
        get
        {
            if (!waveInProgress) return 0;
            Prune();
            return alive.Count + RemainingToSpawn;
        }
    }

    // Oleada que hay que guardar: la actual si esta en curso, o la siguiente si acabas de limpiar una.
    public int WaveToResume => waveInProgress ? currentWave : currentWave + 1;

    private readonly List<GameObject> alive = new List<GameObject>();
    private readonly List<Vector3> pool = new List<Vector3>();
    private readonly List<int> bag = new List<int>();
    private Transform player;
    private bool waveInProgress;
    private bool started;
    private int resumeCount;   // al cargar partida: enemigos que quedaban (0 = oleada entera)
    private SoupFlood activeSoup;

    // Receta de una oleada: cuantos, que mezcla (pesos), a que ritmo y cuanto mas rapidos que de normal.
    private struct WaveDef
    {
        public int count;
        public float interval;
        public float chicken, flyer, roller, curry;   // pesos relativos (no hace falta que sumen 100)
        public float speedMul;

        public WaveDef(int count, float interval, float chicken, float flyer, float roller, float curry, float speedMul)
        {
            this.count = count; this.interval = interval;
            this.chicken = chicken; this.flyer = flyer; this.roller = roller; this.curry = curry;
            this.speedMul = speedMul;
        }
    }

    // La 4 (sopa) y la del jefe no usan la tabla. La fila 4 solo vale si se desactiva la sopa.
    private WaveDef GetWaveDef(int wave)
    {
        switch (wave)
        {
            case 1:  return new WaveDef(12, 1.3f, 100,   0,  0,  0, 1.00f);
            case 2:  return new WaveDef(18, 1.0f,  75,  25,  0,  0, 1.00f);
            case 3:  return new WaveDef(24, 0.8f,  55,  25, 20,  0, 1.00f);
            case 4:  return new WaveDef(27, 0.75f, 45,  25, 15, 15, 1.05f);
            case 5:  return new WaveDef(30, 0.7f,  30,  20, 20, 30, 1.10f);
            default:
                // Si se sigue mas alla (sin jefe): la receta de la 5 y cada vez mas, mas rapido y mas veloz.
                int extra = wave - 5;
                return new WaveDef(30 + 6 * extra,
                                   Mathf.Max(minSpawnInterval, 0.7f - 0.05f * extra),
                                   30, 20, 20, 30,
                                   1.10f + 0.05f * extra);
        }
    }

    private WaveDef currentDef;

    private void Start()
    {
        if (enemyPrefab == null)
        {
            Debug.LogError("[WaveSpawner] Falta asignar el Enemy Prefab.", this);
            enabled = false;
            return;
        }

        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;

        BuildPool();

        if (pool.Count == 0)
        {
            Debug.LogError("[WaveSpawner] No hay ningun punto de aparicion. " +
                           "Pon Ring Point Count a 8 o arrastra empties a Spawn Points.", this);
            enabled = false;
            return;
        }

        started = true;
        Debug.Log($"[WaveSpawner] Arranca en la oleada {currentWave + 1}.");
        StartCoroutine(RunWaves());
    }

    // Para cargar partida: vuelve a empezar la oleada indicada, sin los enemigos que hubiera.
    public void RestartAtWave(int wave, int enemiesLeft = 0)
    {
        resumeCount = Mathf.Max(0, enemiesLeft);
        currentWave = Mathf.Max(1, wave) - 1;   // RunWaves() suma 1 antes de lanzar
        waveInProgress = false;
        spawnedThisWave = 0;
        totalThisWave = 0;

        if (!started) return;   // aun no ha arrancado: Start() arrancara desde currentWave

        StopAllCoroutines();
        if (activeSoup != null) Destroy(activeSoup.gameObject);
        activeSoup = null;
        foreach (GameObject e in alive)
            if (e != null) Destroy(e);
        alive.Clear();

        Debug.Log($"[WaveSpawner] Retomando la oleada {currentWave + 1}.");
        StartCoroutine(RunWaves());
    }

    // Junta los puntos manuales con los del anillo generado.
    private void BuildPool()
    {
        pool.Clear();

        if (spawnPoints != null)
            foreach (Transform t in spawnPoints)
                if (t != null) pool.Add(t.position);

        for (int i = 0; i < ringPointCount; i++)
        {
            float angle = i * Mathf.PI * 2f / ringPointCount;
            pool.Add(transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ringRadius);
        }
    }

    private IEnumerator RunWaves()
    {
        yield return new WaitForSeconds(delayBeforeFirstWave);

        while (true)
        {
            currentWave++;
            waveInProgress = true;
            yield return StartCoroutine(RunWave(currentWave));
            waveInProgress = false;

            // Despues del jefe no hay mas oleadas: la victoria la lanza el propio jefe al morir.
            if (IsBossWave(currentWave)) yield break;

            Debug.Log($"[WaveSpawner] Oleada {currentWave} limpiada.");

            GameAudio.Play(Sfx.WaveClear);

            if (showBanner)
                WaveBanner.Show($"OLEADA {currentWave} SUPERADA", "Preparate...");

            yield return new WaitForSeconds(delayBetweenWaves);
        }
    }

    // Oleada especial: sube una montaña de pure, cuenta atras de 15 s y se inunda de caldo. Todo lo que toca el caldo muere.
    private IEnumerator RunSoupWave(int wave)
    {
        totalThisWave = 1;      // el unico "enemigo" es la sopa (asi el contador de la pantalla marca 1)
        spawnedThisWave = 0;
        resumeCount = 0;

        Debug.Log($"[WaveSpawner] Oleada {wave}: LA SOPA.");
        GameAudio.Play(Sfx.WaveStart);

        if (showBanner)
            WaveBanner.Show($"OLEADA {wave}: LA SOPA", "¡Sube a la montaña de puré!");

        activeSoup = SoupFlood.Begin(player);
        while (activeSoup != null && !activeSoup.Finished) yield return null;

        activeSoup = null;
        spawnedThisWave = totalThisWave;
    }

    private bool IsBossWave(int wave) => bossPrefab != null && wave == bossWave;

    // Oleada final: solo el jefe. Cae del cielo y la oleada acaba cuando muere.
    private IEnumerator RunBossWave(int wave)
    {
        totalThisWave = 1;
        spawnedThisWave = 0;
        resumeCount = 0;

        Debug.Log($"[WaveSpawner] Oleada {wave}: EL POLLO.");
        GameAudio.Play(Sfx.Alarm);

        if (showBanner)
            WaveBanner.Show("EL POLLO", "El jefe final ha llegado");

        yield return new WaitForSeconds(1.5f);

        Vector3 position = PickPosition() + Vector3.up * bossSpawnHeight;
        alive.Add(Instantiate(bossPrefab, position, Quaternion.identity));
        spawnedThisWave = 1;

        while (true)
        {
            Prune();
            if (alive.Count == 0) yield break;
            yield return null;
        }
    }

    private IEnumerator RunWave(int wave)
    {
        if (IsBossWave(wave))
        {
            yield return StartCoroutine(RunBossWave(wave));
            yield break;
        }

        if (soupEnabled && wave == soupWave)
        {
            yield return StartCoroutine(RunSoupWave(wave));
            yield break;
        }

        currentDef = GetWaveDef(wave);

        int plannedTotal = useWaveTable ? currentDef.count : enemiesPerWave + enemiesAddedPerWave * (wave - 1);
        totalThisWave = resumeCount > 0 ? resumeCount : plannedTotal;
        resumeCount = 0;
        spawnedThisWave = 0;

        float interval = useWaveTable
            ? Mathf.Max(minSpawnInterval, currentDef.interval)
            : Mathf.Max(minSpawnInterval, spawnInterval - intervalReductionPerWave * (wave - 1));

        Debug.Log($"[WaveSpawner] Oleada {wave}: {totalThisWave} enemigos, uno cada {interval:0.00}s.");

        GameAudio.Play(Sfx.WaveStart);

        if (showBanner)
            WaveBanner.Show($"OLEADA {wave}", $"{totalThisWave} enemigos en camino");

        // Fase 1: goteo continuo hasta agotar el presupuesto de la oleada.
        while (spawnedThisWave < totalThisWave)
        {
            Prune();

            // Con el cupo lleno se espera: el flujo lo marca lo rapido que mate el jugador.
            if (alive.Count >= maxAlive)
            {
                yield return null;
                continue;
            }

            SpawnOne();
            spawnedThisWave++;

            yield return new WaitForSeconds(interval);
        }

        // Fase 2: la oleada no acaba hasta que cae el ultimo.
        while (true)
        {
            Prune();
            if (alive.Count == 0) yield break;
            yield return null;
        }
    }

    private void Prune() => alive.RemoveAll(e => e == null);

    private enum Kind { Chicken, Flyer, Roller, Curry }

    // Elige el tipo de enemigo: por pesos de la tabla, o por las probabilidades sueltas si la tabla esta apagada.
    private Kind PickKind()
    {
        if (useWaveTable)
        {
            float wF = flyerPrefab != null ? currentDef.flyer : 0f;
            float wR = rollerPrefab != null ? currentDef.roller : 0f;
            float wC = curryEnabled ? currentDef.curry : 0f;
            float wP = Mathf.Max(0.01f, currentDef.chicken);

            float roll = Random.value * (wP + wF + wR + wC);
            if (roll < wF) return Kind.Flyer;
            roll -= wF;
            if (roll < wR) return Kind.Roller;
            roll -= wR;
            if (roll < wC) return Kind.Curry;
            return Kind.Chicken;
        }

        if (flyerPrefab != null && currentWave >= flyerFromWave && Random.value < flyerChance) return Kind.Flyer;
        if (rollerPrefab != null && currentWave >= rollerFromWave && Random.value < rollerChance) return Kind.Roller;
        if (curryEnabled && currentWave >= curryFromWave && Random.value < curryChance) return Kind.Curry;
        return Kind.Chicken;
    }

    private void SpawnOne()
    {
        Vector3 position = PickPosition();
        Kind kind = PickKind();

        bool flyer = kind == Kind.Flyer;
        if (flyer) position += Vector3.up * flyerSpawnHeight;

        GameObject spawned;
        if (kind == Kind.Curry) spawned = CurryEnemy.Create(position);
        else spawned = Instantiate(flyer ? flyerPrefab : kind == Kind.Roller ? rollerPrefab : enemyPrefab, position, Quaternion.identity);

        // Mas rapidos segun la oleada. La croqueta se deja como esta (ya tiene su dificultad ajustada).
        if (useWaveTable && currentDef.speedMul > 1.001f)
        {
            EnemyChaser chaser = spawned.GetComponent<EnemyChaser>();
            if (chaser != null) chaser.speed *= currentDef.speedMul;

            EnemyFlyer fly = spawned.GetComponent<EnemyFlyer>();
            if (fly != null) fly.flySpeed *= currentDef.speedMul;
        }

        if (!flyer) spawned.AddComponent<StuckRescue>();   // desatasca a los enemigos de tierra
        alive.Add(spawned);
    }

    // Elige un punto de la bolsa barajada y lo dispersa un poco.
    private Vector3 PickPosition()
    {
        Vector3 chosen = transform.position;
        float bestPlayerDistance = -1f;
        bool found = false;

        // Se recorre la bolsa buscando un punto que no este encima del jugador.
        for (int attempt = 0; attempt < pool.Count; attempt++)
        {
            if (bag.Count == 0) RefillBag();

            int index = bag[bag.Count - 1];
            bag.RemoveAt(bag.Count - 1);
            Vector3 candidate = pool[index];

            float d = player == null ? float.MaxValue : Flat(candidate - player.position);

            if (d >= minDistanceFromPlayer)
            {
                chosen = candidate;
                found = true;
                break;
            }

            // Se guarda el mas lejano por si ninguno cumple.
            if (d > bestPlayerDistance)
            {
                bestPlayerDistance = d;
                chosen = candidate;
            }
        }

        if (!found && bestPlayerDistance < 0f) chosen = transform.position;

        return Scatter(chosen);
    }

    private void RefillBag()
    {
        bag.Clear();
        for (int i = 0; i < pool.Count; i++) bag.Add(i);

        // Barajado Fisher-Yates: se usan todos los puntos antes de repetir ninguno.
        for (int i = bag.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (bag[i], bag[j]) = (bag[j], bag[i]);
        }
    }

    // Busca un hueco cerca del punto que no pise a un enemigo ya vivo.
    private Vector3 Scatter(Vector3 basePosition)
    {
        Vector3 best = Clamp(basePosition);
        float bestDistance = NearestEnemyDistance(best);

        if (bestDistance >= minEnemySeparation) return best;

        for (int attempt = 0; attempt < 20; attempt++)
        {
            Vector2 offset = Random.insideUnitCircle * spawnSpread;
            Vector3 candidate = Clamp(basePosition + new Vector3(offset.x, 0f, offset.y));

            float d = NearestEnemyDistance(candidate);
            if (d >= minEnemySeparation) return candidate;

            if (d > bestDistance)
            {
                bestDistance = d;
                best = candidate;
            }
        }
        return best;
    }

    private float NearestEnemyDistance(Vector3 p)
    {
        float min = float.MaxValue;
        foreach (GameObject e in alive)
        {
            if (e == null) continue;
            min = Mathf.Min(min, Flat(p - e.transform.position));
        }
        return min;
    }

    private static float Flat(Vector3 v)
    {
        v.y = 0f;
        return v.magnitude;
    }

    private Vector3 Clamp(Vector3 p)
    {
        if (!clampToMap) return p;
        p.x = Mathf.Clamp(p.x, mapCenter.x - mapHalfSize, mapCenter.x + mapHalfSize);
        p.z = Mathf.Clamp(p.z, mapCenter.y - mapHalfSize, mapCenter.y + mapHalfSize);
        return p;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        for (int i = 0; i < ringPointCount; i++)
        {
            float angle = i * Mathf.PI * 2f / ringPointCount;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ringRadius;
            Gizmos.DrawWireSphere(p, 0.6f);
        }

        if (spawnPoints != null)
        {
            Gizmos.color = Color.green;
            foreach (Transform t in spawnPoints)
                if (t != null) Gizmos.DrawWireSphere(t.position, 0.8f);
        }

        if (clampToMap)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(new Vector3(mapCenter.x, transform.position.y, mapCenter.y),
                                new Vector3(mapHalfSize * 2f, 0.1f, mapHalfSize * 2f));
        }
    }
}