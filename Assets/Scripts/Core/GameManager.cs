using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;
// GAMEMANAGER: el "director" de la partida. Guarda puntos y vida, gestiona la pausa, el Game Over,
// la victoria, y el guardar / cargar partida. Los demas scripts le hablan a traves de GameManager.instance
// (por ejemplo los enemigos llaman a TakeDamage / AddScore).
// Crea solo el HUD de vida (PlayerHealthHUD) y lee las teclas: Esc/P pausa, K guarda, L carga,
// R reinicia, M menu, Q salir. Va en un objeto de la escena.
public class GameManager : MonoBehaviour
{
    public static GameManager instance;   // acceso rapido desde cualquier script: GameManager.instance

    [Header("Estado")]
    public int score = 0;
    [Tooltip("Vida actual. Al empezar se rellena con Max Life.")]
    public int life = 10;
    public int maxLife = 10;
    [Tooltip("Segundos de inmunidad tras recibir un golpe (evita que varios enemigos te maten de golpe).")]
    public float invulnerableTime = 0.5f;

    [Header("HUD de vida (esquina inferior izquierda)")]
    [Tooltip("Foto del personaje que sale dentro del circulo. Si lo dejas vacio sale un circulo naranja.")]
    public Sprite playerPortrait;

    [Header("Guardado")]
    public Key saveKey = Key.K;
    public Key loadKey = Key.L;

    [Header("Pausa")]
    public Key pauseKey = Key.Escape;   // tambien funciona la tecla P

    [Header("Salir")]
    [Tooltip("Nombre de la escena del menu principal (debe estar en Build Settings).")]
    public string menuSceneName = "MainMenu";

    [Header("UI (opcional)")]
    public TextMeshProUGUI scoreText;
    public TextMeshProUGUI lifeText;

    public bool IsGameOver => isGameOver;
    public bool IsPaused => isPaused;
    public bool IsVictory => isVictory;

    private bool isGameOver = false;
    private bool isPaused = false;
    private bool isVictory = false;
    private float invulnerableUntil = 0f;
    private PlayerHealthHUD hud;

    // Solo puede haber un GameManager: si ya existe otro, este se descarta.
    private void Awake()
    {
        if (instance == null) instance = this;
        else { Destroy(this); return; }

        Time.timeScale = 1f;
        life = maxLife;
    }

    private void Start()
    {
        // El HUD se crea solo: no hace falta Canvas ni objetos en la escena.
        hud = new GameObject("PlayerHealthHUD").AddComponent<PlayerHealthHUD>();
        hud.Build(playerPortrait, life, maxLife);
        UpdateUI();

        // Si se entro desde el menu con "Cargar partida", se aplica aqui.
        if (GameBoot.loadSaveOnStart)
        {
            GameBoot.loadSaveOnStart = false;
            LoadGame();
        }
    }

    // Cada frame lee las teclas: pausa, guardar, cargar, reiniciar, menu y salir.
    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb[pauseKey].wasPressedThisFrame || kb.pKey.wasPressedThisFrame) TogglePause();

        if (kb[saveKey].wasPressedThisFrame) SaveGame();
        if (kb[loadKey].wasPressedThisFrame) LoadGame();

        // R reinicia la partida desde la pausa o desde el Game Over.
        if ((isPaused || isGameOver) && kb.rKey.wasPressedThisFrame) RestartGame();

        // M = menu principal, Q = salir (lo que dicen los carteles de pausa y Game Over).
        if (isPaused || isGameOver)
        {
            if (kb.mKey.wasPressedThisFrame) GoToMenu();
            if (kb.qKey.wasPressedThisFrame) QuitGame();
        }
    }

    // ------------------------------------------- Acciones (teclas y botones)
    public void ResumeGame()
    {
        if (isPaused) SetPaused(false);
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    public void GoToMenu()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(menuSceneName);
    }

    // En el juego compilado cierra la ventana por completo.
    // Dentro del editor de Unity solo puede parar el modo Play.
    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // Activa o desactiva todo lo que lee el raton y el teclado durante la partida.
    // Al apagar la camara el cursor queda libre y visible, y se puede pulsar un boton.
    private void SetGameplayEnabled(bool on)
    {
        PlayerController pc = FindFirstObjectByType<PlayerController>();
        if (pc != null) pc.enabled = on;
        PlayerShooting ps = FindFirstObjectByType<PlayerShooting>();
        if (ps != null) ps.enabled = on;
        CameraController cam = FindFirstObjectByType<CameraController>();
        if (cam != null) cam.enabled = on;
    }

    // Reanuda un fotograma despues y espera a que se suelte el clic:
    // asi ni el Esc ni el clic del boton CONTINUAR se leen tambien como camara o disparo.
    private IEnumerator ResumeGameplay()
    {
        yield return null;
        while (Mouse.current != null && Mouse.current.leftButton.isPressed) yield return null;

        if (isPaused || isGameOver) yield break;   // por si se volvio a pausar mientras tanto
        SetGameplayEnabled(true);
    }

    // --------------------------------------------------------------- Pausa
    public void TogglePause()
    {
        if (isGameOver) return;
        SetPaused(!isPaused);
    }

    private void SetPaused(bool paused)
    {
        isPaused = paused;
        Time.timeScale = paused ? 0f : 1f;

        if (paused)
        {
            // Con el tiempo a 0 el input seguiria activo (se podria disparar), asi que se bloquea.
            SetGameplayEnabled(false);
            if (hud != null) hud.ShowPause();
        }
        else
        {
            if (hud != null) hud.HidePause();
            StartCoroutine(ResumeGameplay());
        }
    }

    // Suma puntos (los enemigos la llaman al morir).
    public void AddScore(int amount)
    {
        if (isGameOver) return;
        score += amount;
        UpdateUI();
    }

    // El jugador recibe dano. Tras un golpe hay una inmunidad corta; si la vida llega a 0, Game Over.
    public void TakeDamage(int amount)
    {
        if (isGameOver || isVictory) return;
        if (Time.time < invulnerableUntil) return;   // inmunidad corta tras un golpe

        invulnerableUntil = Time.time + invulnerableTime;
        life = Mathf.Max(0, life - amount);
        GameAudio.Play(Sfx.Hurt);

        UpdateUI();
        if (hud != null) hud.SetLife(life, maxLife, true);

        if (life <= 0) GameOver();
    }

    // Cura vida (salsa de mayonesa). Devuelve cuanta vida se ha curado de verdad (0 si ya estaba al maximo).
    public int Heal(int amount)
    {
        if (isGameOver || amount <= 0) return 0;

        int before = life;
        life = Mathf.Min(maxLife, life + amount);
        int healed = life - before;

        if (healed > 0)
        {
            UpdateUI();
            if (hud != null) hud.HealFlash();
            GameAudio.Play(Sfx.Heal);
            HealEffect.Play();   // cruces blancas que suben alrededor del jugador
        }
        return healed;
    }

    // Refresca los textos y la barra de vida de la pantalla.
    void UpdateUI()
    {
        if (scoreText != null) scoreText.text = "Puntos: " + score;
        if (lifeText != null) lifeText.text = "Vidas: " + life;
        if (hud != null) hud.SetLife(life, maxLife, false);
    }

    // Fin de partida: bloquea los controles, congela el tiempo y muestra el cartel de Game Over.
    void GameOver()
    {
        isGameOver = true;
        GameAudio.Play(Sfx.GameOver);
        Debug.Log("GAME OVER");

        // Bloquea movimiento, disparo y camara (deja el cursor libre) y congela el juego.
        SetGameplayEnabled(false);

        Time.timeScale = 0f;
        if (hud != null) hud.ShowGameOver();
    }

    // Victoria (la llama el jefe al morir). Espera un momento para que se vea la explosion y luego congela.
    public void Victory(float delay = 1.5f)
    {
        if (isGameOver || isVictory) return;
        isVictory = true;
        StartCoroutine(VictoryRoutine(delay));
    }

    private IEnumerator VictoryRoutine(float delay)
    {
        yield return new WaitForSeconds(delay);

        isGameOver = true;   // asi R / M / Q funcionan igual que en el Game Over
        GameAudio.Play(Sfx.WaveClear);
        Debug.Log("VICTORIA");

        SetGameplayEnabled(false);
        Time.timeScale = 0f;
        if (hud != null) hud.ShowVictory(score);
    }

    // ------------------------------------------------------------ Guardado
    public void SaveGame()
    {
        if (isGameOver)
        {
            if (hud != null) hud.ShowMessage("No puedes guardar estando muerto");
            return;
        }

        PlayerController pc = FindFirstObjectByType<PlayerController>();
        if (pc == null)
        {
            Debug.LogWarning("[GameManager] No se encontro al jugador, no se puede guardar.");
            return;
        }

        WaveSpawner spawner = FindFirstObjectByType<WaveSpawner>();
        int wave = spawner != null ? spawner.WaveToResume : 1;

        SaveData data = new SaveData
        {
            score = score,
            life = life,
            playerPosition = pc.transform.position,
            bolitas = SauceInventory.Instance != null ? SauceInventory.Instance.bolitas : 0,
            enemiesLeft = spawner != null ? spawner.EnemiesLeftInWave : 0,
            wave = wave
        };
        SaveSystem.Save(data);

        if (hud != null) hud.ShowMessage("Partida guardada - Oleada " + wave);
    }

    public void LoadGame()
    {
        SaveData data = SaveSystem.Load();
        if (data == null)
        {
            if (hud != null) hud.ShowMessage("No hay partida guardada");
            return;
        }

        score = data.score;
        life = Mathf.Clamp(data.life, 1, maxLife);
        if (SauceInventory.Instance != null) SauceInventory.Instance.bolitas = data.bolitas;

        // Recoloca al jugador y le quita cualquier velocidad que llevase.
        PlayerController pc = FindFirstObjectByType<PlayerController>();
        if (pc != null)
        {
            pc.transform.position = data.playerPosition;
            Rigidbody rb = pc.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = data.playerPosition;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            pc.enabled = true;
        }
        PlayerShooting ps = FindFirstObjectByType<PlayerShooting>();
        if (ps != null) ps.enabled = true;
        SetGameplayEnabled(true);

        // Retoma la oleada guardada (las partidas antiguas no traen oleada: se deja como esta).
        if (data.wave > 0)
        {
            WaveSpawner spawner = FindFirstObjectByType<WaveSpawner>();
            if (spawner != null) spawner.RestartAtWave(data.wave, data.enemiesLeft);
        }

        // Si estabas en Game Over o en pausa, la partida vuelve a estar en marcha.
        isGameOver = false;
        isPaused = false;
        isVictory = false;
        Time.timeScale = 1f;
        invulnerableUntil = Time.time + 1f;

        UpdateUI();
        if (hud != null)
        {
            hud.HideGameOver();
            hud.HideVictory();
            hud.HidePause();
            hud.ShowMessage(data.wave > 0 ? "Partida cargada - Oleada " + data.wave : "Partida cargada");
        }
    }
}