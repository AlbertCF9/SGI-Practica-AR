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
    ///   Las primeras oleadas son suaves: menos zombis a la vez, un ritmo más lento, un solo portal en la
    ///   primera, zombis algo más lentos y, al empezar cada oleada, el ritmo sube poco a poco (rampWarmup).
    ///   A13 · Cada bossEvery oleadas el primer zombi que aparece es el jefe (Zombie.MakeBoss). La oleada no
    ///   termina mientras el jefe siga vivo, y matarlo da bossBonus puntos.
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

        [Header("Comienzo suave (por nivel de dificultad 1, 2, 3...)")]
        [Tooltip("Parte del ritmo de aparición en los primeros niveles; desde el último valor ya es el ritmo completo.")]
        [SerializeField] float[] earlyRate = { 0.45f, 0.65f, 0.85f };
        [Tooltip("Zombis a la vez como máximo en los primeros niveles (después, maxZombies).")]
        [SerializeField] int[] earlyMax = { 3, 5, 7 };
        [Tooltip("Velocidad de los zombis en los primeros niveles.")]
        [SerializeField] float[] earlySpeed = { 0.85f, 0.92f };
        [Tooltip("Segundos en los que el ritmo sube del 25 % al 100 % al empezar cada oleada.")]
        [SerializeField] float rampWarmup = 10f;

        [Header("Jefe final (A13)")]
        [Tooltip("Cada cuántas oleadas llega el jefe (0 = nunca).")]
        [SerializeField] int bossEvery = 3;
        [Tooltip("Oleada a partir de la cual los zombis saltan los muebles (antes solo los rodean). 0: siempre.")]
        [SerializeField] int jumpFromWave = 4;
        [SerializeField] float bossHealth = 10f;
        [SerializeField] float bossDamage = 2.5f;
        [SerializeField] int bossBonus = 1000;

        /// <summary>El jefe de esta oleada (null si no hay o ya ha muerto).</summary>
        public Zombie Boss => m_Boss != null && m_Boss.IsBoss && m_Boss.IsAlive ? m_Boss : null;
        /// <summary>En esta oleada sale el jefe.</summary>
        public bool IsBossWave => Mode == GameMode.Waves && bossEvery > 0 && Wave > 0 && Wave % bossEvery == 0;
        Zombie m_Boss;
        bool m_BossPending, m_BossHoldShown;

        public bool Running { get; private set; }
        public GameMode Mode { get; private set; }
        public int Wave { get; private set; }
        public bool InBreak { get; private set; }
        /// <summary>Segundos que quedan de la oleada o del descanso.</summary>
        public float TimeLeft { get; private set; }
        public int Difficulty => Mode == GameMode.Waves ? GameSettings.Instance.startDifficulty + Mathf.Max(0, Wave - 1) : 1;
        public int SpawnedThisWave { get; private set; }

        float m_Accum, m_WaveTime;

        static float Early(float[] values, int level, float full) =>
            values != null && level >= 1 && level <= values.Length ? values[level - 1] : full;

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

        void OnEnable()
        {
            GameEvents.ZombieSpawned += OnZombieSpawned;
            Zombie.BossDefeated += OnBossDefeated;
        }

        void OnDisable()
        {
            GameEvents.ZombieSpawned -= OnZombieSpawned;
            Zombie.BossDefeated -= OnBossDefeated;
        }

        void OnBossDefeated(Vector3 chest)
        {
            if (!Running) return;
            m_Boss = null;
            if (ScoreKeeper.Instance != null) ScoreKeeper.Instance.AddBonus(chest, bossBonus);
            Announce("¡JEFE DERROTADO!", $"+{bossBonus} puntos");
        }

        // ---------------------------------------------------------------- control

        public void StartGame()
        {
            if (!Application.isEditor && !RoomNavMesh.CanPlay) return;
            Running = true;
            Mode = GameSettings.Instance.mode;
            Wave = 0;
            m_Accum = 0f;
            GameStarted?.Invoke(Mode);
            if (Mode == GameMode.Waves) BeginWave(1);
            else
            {
                ApplyDifficulty(1);
                Zombie.JumpingAllowed = true;
                Announce("¡A JUGAR!", "Modo libre");
            }
        }

        public void StopGame()
        {
            Running = false;
            Zombie.JumpingAllowed = true; // fuera de una partida de oleadas (pruebas, menú) se comportan como siempre
            InBreak = false;
            m_BossPending = false;
            m_Boss = null;
            if (PortalManager.Instance != null) PortalManager.Instance.SetActiveOverride(-1);
            PortalManager.CancelPending(); // un portal que ya avisaba no debe soltar su zombi tras parar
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
            m_Accum = 0.8f; // el primer zombi llega pronto, el resto poco a poco
            m_WaveTime = 0f;
            ApplyDifficulty(Difficulty);
            m_BossPending = IsBossWave;
            m_BossHoldShown = false;
            m_Boss = null;
            GameEvents.RaiseWaveStarted(wave);
            // Al principio los zombis solo rodean los muebles; en las oleadas altas también los saltan
            Zombie.JumpingAllowed = jumpFromWave <= 0 || wave >= jumpFromWave;
            string sub = m_BossPending ? "¡Llega el JEFE!"
                       : wave == jumpFromWave ? "¡Ahora saltan los muebles!"
                       : $"Dificultad {Difficulty}";
            Announce($"OLEADA {wave}", sub);
        }

        void ApplyDifficulty(int level)
        {
            if (PortalManager.Instance == null) return;
            var s = GameSettings.Instance;
            int extra = levelsPerPortal > 0 ? (level - 1) / levelsPerPortal : 0;
            // La primera oleada sale por un solo portal: se aprende a disparar sin que lleguen por todos lados
            int portals = level <= 1 ? 1 : Mathf.Min(6, s.activePortals + extra);
            PortalManager.Instance.SetActiveOverride(Mode == GameMode.Waves ? portals : -1);
        }

        /// <summary>Velocidad y vida de cada zombi según la dificultad de la oleada.</summary>
        void OnZombieSpawned(GameObject go)
        {
            if (!Running || Mode != GameMode.Waves) return;
            var z = go.GetComponent<Zombie>();
            int d = Difficulty - 1;
            if (z != null) z.ApplyDifficulty(Early(earlySpeed, Difficulty, 1f) * (1f + speedStep * d), 1f + healthStep * d);
            if (z != null && m_BossPending)
            {
                m_BossPending = false;
                z.MakeBoss(bossHealth, bossDamage);
                m_Boss = z;
            }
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
                // La oleada del jefe no termina hasta matarlo (siguen llegando zombis mientras tanto)
                if (TimeLeft <= 0f && (Boss != null || m_BossPending))
                {
                    if (!m_BossHoldShown) { m_BossHoldShown = true; Announce("¡ACABA CON EL JEFE!", "La oleada sigue hasta que caiga"); }
                    TimeLeft = -dt; // se queda en 0 en el HUD
                }
                else if (TimeLeft <= 0f)
                {
                    InBreak = true;
                    TimeLeft = Mathf.Max(1f, s.waveBreak);
                    Announce($"OLEADA {Wave} SUPERADA", $"Descanso de {Mathf.CeilToInt(TimeLeft)} s");
                    return;
                }
            }

            if (playerDown) return;

            int d = Difficulty - 1;
            float rate = s.zombiesPerSecond;
            int max = s.maxZombies;
            if (Mode == GameMode.Waves)
            {
                m_WaveTime += dt;
                rate *= (1f + rateStep * d) * Early(earlyRate, Difficulty, 1f);
                // Al empezar la oleada el ritmo sube poco a poco (no llegan todos de golpe)
                // (en oleadas cortas la subida dura como mucho una quinta parte de la oleada)
                float warm = Mathf.Min(rampWarmup, s.waveDuration * 0.2f);
                if (warm > 0f) rate *= Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(m_WaveTime / warm));
                max += maxZombiesStep * d;
                if (earlyMax != null && Difficulty >= 1 && Difficulty <= earlyMax.Length) max = Mathf.Min(max, earlyMax[Difficulty - 1]);
            }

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
