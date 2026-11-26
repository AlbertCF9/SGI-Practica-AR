using SGI.Shared;
using SGI.World;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B8 · Director de oleadas. Decide cuándo aparecen los zombis; los portales de A deciden por dónde.
    /// - Modo libre: aparecen GameSettings.zombiesPerSecond zombis por segundo (hasta maxZombies).
    /// - Modo oleadas: cada oleada dura waveDuration segundos y le sigue un descanso de waveBreak.
    ///   La dificultad (startDifficulty + oleada - 1) aumenta el ritmo, los portales activos, el máximo de
    ///   zombis, su velocidad y su vida. Al empezar cada oleada lanza GameEvents.WaveStarted y la anuncia.
    ///   (El jefe cada 5 oleadas llegará con A13.)
    /// La partida se empieza y se para desde el menú (Modo › Partida). Mientras el jugador está caído
    /// no aparecen zombis nuevos.
    /// </summary>
    public class WaveDirector : MonoBehaviour
    {
        public static WaveDirector Instance { get; private set; }

        [Header("Escalado por dificultad (por cada nivel por encima de 1)")]
        [SerializeField] float rateStep = 0.25f;
        [SerializeField] float speedStep = 0.08f;
        [SerializeField] float healthStep = 0.15f;
        [SerializeField] int maxZombiesStep = 1;
        [Tooltip("Cada cuántos niveles se abre un portal más.")]
        [SerializeField] int levelsPerPortal = 2;
        [SerializeField] float announceSeconds = 2.5f;

        public bool Running { get; private set; }
        public GameMode Mode { get; private set; }
        public int Wave { get; private set; }
        public bool InBreak { get; private set; }
        /// <summary>Segundos que quedan de la oleada o del descanso.</summary>
        public float TimeLeft { get; private set; }
        public int Difficulty => Mode == GameMode.Waves ? GameSettings.Instance.startDifficulty + Mathf.Max(0, Wave - 1) : 1;
        public int SpawnedThisWave { get; private set; }

        float m_Accum;

        /// <summary>Empieza una partida (modo).</summary>
        public event System.Action<GameMode> GameStarted;
        /// <summary>Se para la partida.</summary>
        public event System.Action GameStopped;
        TextMesh m_Announce;
        float m_AnnounceTime;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable() => GameEvents.ZombieSpawned += OnZombieSpawned;
        void OnDisable() => GameEvents.ZombieSpawned -= OnZombieSpawned;

        // ---------------------------------------------------------------- control

        public void StartGame()
        {
            Running = true;
            Mode = GameSettings.Instance.mode;
            Wave = 0;
            m_Accum = 0f;
            GameStarted?.Invoke(Mode);
            if (Mode == GameMode.Waves) BeginWave(1);
            else
            {
                ApplyDifficulty(1);
                Announce("¡A JUGAR!", "Modo libre");
            }
        }

        public void StopGame()
        {
            Running = false;
            InBreak = false;
            if (PortalManager.Instance != null) PortalManager.Instance.SetActiveOverride(-1);
            ZombieSpawner.KillAll();
            GameStopped?.Invoke();
        }

        public void SetRunning(bool run)
        {
            if (run && !Running) StartGame();
            else if (!run && Running) StopGame();
        }

        void BeginWave(int wave)
        {
            Wave = wave;
            InBreak = false;
            SpawnedThisWave = 0;
            TimeLeft = Mathf.Max(5f, GameSettings.Instance.waveDuration);
            m_Accum = 0.5f; // el primer zombi llega pronto
            ApplyDifficulty(Difficulty);
            GameEvents.RaiseWaveStarted(wave);
            Announce($"OLEADA {wave}", $"Dificultad {Difficulty}");
        }

        void ApplyDifficulty(int level)
        {
            if (PortalManager.Instance == null) return;
            var s = GameSettings.Instance;
            int extra = levelsPerPortal > 0 ? (level - 1) / levelsPerPortal : 0;
            PortalManager.Instance.SetActiveOverride(Mode == GameMode.Waves ? Mathf.Min(6, s.activePortals + extra) : -1);
        }

        /// <summary>Velocidad y vida de cada zombi según la dificultad de la oleada.</summary>
        void OnZombieSpawned(GameObject go)
        {
            if (!Running || Mode != GameMode.Waves) return;
            var z = go.GetComponent<Zombie>();
            int d = Difficulty - 1;
            if (z != null) z.ApplyDifficulty(1f + speedStep * d, 1f + healthStep * d);
        }

        // ---------------------------------------------------------------- bucle

        void Update()
        {
            UpdateAnnounce();
            if (!Running) return;
            var s = GameSettings.Instance;

            // Si se cambia el modo en el menú durante la partida, se empieza de nuevo.
            if (s.mode != Mode) { StopGame(); StartGame(); return; }

            var player = PlayerHealth.Instance;
            bool playerDown = player != null && !player.IsAlive;
            float dt = Time.deltaTime;

            if (Mode == GameMode.Waves)
            {
                TimeLeft -= dt;
                if (InBreak)
                {
                    if (TimeLeft <= 0f) BeginWave(Wave + 1);
                    return;
                }
                if (TimeLeft <= 0f)
                {
                    InBreak = true;
                    TimeLeft = Mathf.Max(1f, s.waveBreak);
                    Announce($"OLEADA {Wave} SUPERADA", $"Descanso de {Mathf.CeilToInt(TimeLeft)} s");
                    return;
                }
            }

            if (playerDown) return;

            int d = Difficulty - 1;
            float rate = s.zombiesPerSecond * (Mode == GameMode.Waves ? 1f + rateStep * d : 1f);
            int max = s.maxZombies + (Mode == GameMode.Waves ? maxZombiesStep * d : 0);

            m_Accum += rate * dt;
            while (m_Accum >= 1f)
            {
                if (!PortalManager.RequestSpawn(max)) { m_Accum = Mathf.Min(m_Accum, 1f); break; }
                m_Accum -= 1f;
                SpawnedThisWave++;
            }
        }

        // ---------------------------------------------------------------- anuncio

        void Announce(string title, string subtitle)
        {
            if (m_Announce == null)
            {
                var go = new GameObject("WaveAnnounce");
                go.transform.SetParent(transform, false);
                m_Announce = go.AddComponent<TextMesh>();
                m_Announce.font = UiText.Font;
                go.GetComponent<MeshRenderer>().sharedMaterial = m_Announce.font.material;
                m_Announce.fontSize = 96;
                m_Announce.characterSize = 0.006f;
                m_Announce.anchor = TextAnchor.MiddleCenter;
                m_Announce.alignment = TextAlignment.Center;
            }
            m_Announce.text = $"{title}\n<size=48>{subtitle}</size>";
            m_Announce.color = GameSettings.Instance.energyColor;
            m_AnnounceTime = announceSeconds;
            m_Announce.gameObject.SetActive(true);
            var head = PlayerRef.Head != null ? PlayerRef.Head : (Camera.main != null ? Camera.main.transform : null);
            if (head != null) ProceduralSfx.Play(ProceduralSfx.Horn, head.position, 0.45f);
            PlaceAnnounce(true);
        }

        void UpdateAnnounce()
        {
            if (m_Announce == null || !m_Announce.gameObject.activeSelf) return;
            m_AnnounceTime -= Time.deltaTime;
            Color c = m_Announce.color;
            c.a = Mathf.Clamp01(m_AnnounceTime / 0.5f);
            m_Announce.color = c;
            if (m_AnnounceTime <= 0f) m_Announce.gameObject.SetActive(false);
            else PlaceAnnounce(false);
        }

        void PlaceAnnounce(bool snap)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = cam.transform.forward;
            Vector3 target = cam.transform.position + fwd.normalized * 1.6f + Vector3.up * 0.25f;
            var t = m_Announce.transform;
            t.position = snap ? target : Vector3.Lerp(t.position, target, Time.deltaTime * 4f);
            t.rotation = Quaternion.LookRotation(t.position - cam.transform.position);
        }
    }
}
