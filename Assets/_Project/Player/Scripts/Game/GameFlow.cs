using SGI.Shared;
using SGI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SGI.Player
{
    /// <summary>
    /// B10 · Flujo de juego.
    /// - Inicio: panel con el título, el estado de la sala (detectada o cómo configurarla), los gestos básicos
    ///   y dos botones: Modo libre y Oleadas.
    /// - Partida: la lleva WaveDirector. En el modo libre, al caer se reaparece a los 3 s; en el modo oleadas,
    ///   caer acaba la partida.
    /// - Fin de partida (oleadas): resultados (oleada, puntos, récord, eliminaciones, precisión) con
    ///   Reintentar e Inicio.
    /// La pausa está en el menú de la muñeca. En el editor, Intro pulsa el primer botón del panel visible.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public enum Phase { Start, Playing, GameOver }

        public static GameFlow Instance { get; private set; }

        [SerializeField] Material panelMaterial;
        [SerializeField] Material buttonMaterial;
        [Tooltip("Segundos que se espera a la sala antes de mostrar el aviso de configurarla.")]
        [SerializeField] float roomWait = 4f;

        public Phase Current { get; private set; } = Phase.Start;

        /// <summary>
        /// Poderes activos. Con el panel de inicio o de resultados delante, los gestos de poder no hacen nada:
        /// la mano solo sirve para apuntar y pellizcar (clic) en los botones. Lo mismo con el menú de la muñeca
        /// abierto y durante 0,5 s después de cerrarlo.
        /// </summary>
        public static bool PowersEnabled
        {
            get
            {
                var f = Instance;
                if (WristMenu.BlocksPowers) return false; // con el menú de la muñeca la mano derecha solo pellizca
                if (f == null) return true;
                return !(f.StartPanel != null && f.StartPanel.Visible) && !(f.ResultsPanel != null && f.ResultsPanel.Visible);
            }
        }
        public PokePanel StartPanel { get; private set; }
        public PokePanel ResultsPanel { get; private set; }
        public MenuButton FreeButton { get; private set; }
        public MenuButton WavesButton { get; private set; }
        public MenuButton RetryButton { get; private set; }
        public MenuButton HomeButton { get; private set; }
        public string RoomStatus => m_RoomText != null ? m_RoomText.text : "";
        public string ResultsText => m_ResultsText != null ? m_ResultsText.text : "";

        TextMesh m_RoomText, m_ResultsTitle, m_ResultsText;
        float m_StartTime;
        bool m_EndingGame;
        float m_BlockedUntil;   // se pulsó empezar sin sala: el aviso sale en rojo unos segundos
        WaveDirector m_Director;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            BuildStartPanel();
            BuildResultsPanel();
            m_StartTime = Time.time;
            ShowStart();
        }

        void OnEnable()
        {
            GameEvents.PlayerDied += OnPlayerDied;
            GameEvents.PlayerRespawned += OnPlayerRespawned;
        }

        void OnDisable()
        {
            GameEvents.PlayerDied -= OnPlayerDied;
            GameEvents.PlayerRespawned -= OnPlayerRespawned;
            if (m_Director != null) { m_Director.GameStarted -= OnGameStarted; m_Director.GameStopped -= OnGameStopped; }
        }

        void HookDirector()
        {
            if (m_Director != null || WaveDirector.Instance == null) return;
            m_Director = WaveDirector.Instance;
            m_Director.GameStarted += OnGameStarted;
            m_Director.GameStopped += OnGameStopped;
        }

        // ================================================================ paneles

        void BuildStartPanel()
        {
            var p = PokePanel.Create("StartPanel", transform, panelMaterial, buttonMaterial, 0.76f, 0.56f);
            p.AddText("AULA ZERO", 0.205f, 1.6f, new Color(0.55f, 0.9f, 1f));
            p.AddText("INVASIÓN", 0.15f, 0.9f, new Color(1f, 0.35f, 0.3f));
            m_RoomText = p.AddText("Buscando la sala...", 0.095f, 0.55f, Color.white);
            p.AddText("Pistola: índice estirado y baja el pulgar · Rayo: junta las manos y empuja\n" +
                      "Escudo: puño izquierdo levantado · Menú: mírate la palma izquierda", 0.025f, 0.48f, new Color(0.8f, 0.85f, 0.9f));
            FreeButton = p.AddButton("Modo libre", -0.17f, -0.09f, 0.3f, 0.08f, () => Begin(GameMode.Sandbox));
            WavesButton = p.AddButton("Oleadas", 0.17f, -0.09f, 0.3f, 0.08f, () => Begin(GameMode.Waves));
            p.AddText("Apunta a una opción con la mano derecha (se ilumina) y pellizca para elegirla", -0.245f, 0.42f, new Color(0.6f, 0.65f, 0.7f));
            StartPanel = p;
        }

        void BuildResultsPanel()
        {
            var p = PokePanel.Create("ResultsPanel", transform, panelMaterial, buttonMaterial, 0.7f, 0.52f);
            m_ResultsTitle = p.AddText("FIN DE LA PARTIDA", 0.19f, 1.2f, new Color(1f, 0.35f, 0.3f));
            m_ResultsText = p.AddText("", 0.05f, 0.62f, Color.white);
            RetryButton = p.AddButton("Reintentar", -0.16f, -0.17f, 0.28f, 0.085f, Retry);
            HomeButton = p.AddButton("Inicio", 0.16f, -0.17f, 0.28f, 0.085f, GoHome);
            ResultsPanel = p;
        }

        // ================================================================ acciones

        void Begin(GameMode mode)
        {
            if (!Application.isEditor && !RoomNavMesh.CanPlay)
            {
                // El clic ha llegado, pero falta la sala de Meta: se avisa en vez de no hacer nada
                m_BlockedUntil = Time.time + 4f;
                UpdateRoomStatus();
                var head = PlayerRef.Head;
                if (head != null) ProceduralSfx.Play(ProceduralSfx.Hurt, head.position, 0.25f, 1.6f);
                return;
            }
            HookDirector();
            var s = GameSettings.Instance;
            if (s.mode != mode) { s.mode = mode; s.NotifyChanged(); }
            var ph = PlayerHealth.Instance;
            if (ph != null && !ph.IsAlive) ph.Respawn();
            if (GoreSystem.Instance) GoreSystem.Instance.ClearRoom();
            if (m_Director != null) m_Director.StartGame(); // OnGameStarted esconde los paneles
        }

        void Retry() => Begin(GameSettings.Instance.mode);

        void GoHome()
        {
            var ph = PlayerHealth.Instance;
            if (ph != null) ph.AutoRespawn = true;
            if (ph != null && !ph.IsAlive) ph.Respawn();
            if (GoreSystem.Instance) GoreSystem.Instance.ClearRoom();
            ShowStart();
        }

        void ShowStart()
        {
            Current = Phase.Start;
            if (ResultsPanel) ResultsPanel.Hide();
            if (StartPanel) StartPanel.Show(1.1f);
        }

        // ================================================================ eventos

        void OnGameStarted(GameMode mode)
        {
            Current = Phase.Playing;
            if (StartPanel) StartPanel.Hide();
            if (ResultsPanel) ResultsPanel.Hide();
            var ph = PlayerHealth.Instance;
            if (ph != null) ph.AutoRespawn = mode != GameMode.Waves;
            if (ScoreKeeper.Instance) ScoreKeeper.Instance.ResetStats();
        }

        void OnGameStopped()
        {
            if (m_EndingGame) return; // fin de partida: el jugador sigue caído hasta Reintentar o Inicio
            var ph = PlayerHealth.Instance;
            if (ph != null) ph.AutoRespawn = true;
            // Parada desde el menú (no por caer): volver al inicio
            if (Current == Phase.Playing) ShowStart();
        }

        void OnPlayerDied()
        {
            HookDirector();
            if (Current != Phase.Playing || m_Director == null || !m_Director.Running) return;
            if (m_Director.Mode == GameMode.Waves) { EndGame(); return; }

            // Modo libre: desaparecen los zombis y las manchas, y al reaparecer la partida empieza de nuevo
            m_EndingGame = true;           // que OnGameStopped no vuelva al panel de inicio
            m_Director.StopGame();         // elimina a los zombis
            m_EndingGame = false;
            if (GoreSystem.Instance) GoreSystem.Instance.ClearRoom();
            m_RestartOnRespawn = true;
        }

        bool m_RestartOnRespawn;

        void OnPlayerRespawned()
        {
            if (!m_RestartOnRespawn) return;
            m_RestartOnRespawn = false;
            HookDirector();
            if (Current == Phase.Playing && m_Director != null && !m_Director.Running) m_Director.StartGame();
        }

        void EndGame()
        {
            var sk = ScoreKeeper.Instance;
            int wave = m_Director.Wave;
            m_EndingGame = true;
            m_Director.StopGame();
            m_EndingGame = false;
            Current = Phase.GameOver;

            bool record = sk != null && sk.CommitBest();
            int score = sk != null ? sk.Score : 0;
            m_ResultsTitle.text = record ? "¡NUEVO RÉCORD!" : "FIN DE LA PARTIDA";
            m_ResultsTitle.color = record ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.35f, 0.3f);
            m_ResultsText.text =
                $"Has caído en la oleada {wave}\n" +
                $"Puntos: {score:N0}   (récord: {(sk != null ? sk.BestScore : 0):N0})\n" +
                $"Zombis eliminados: {(sk != null ? sk.Kills : 0)}\n" +
                $"Precisión del disparo: {(sk != null ? sk.Accuracy * 100f : 0f):0} %";
            var head = PlayerRef.Head;
            if (head != null) ProceduralSfx.Play(ProceduralSfx.GameOver, head.position, 0.55f);
            ResultsPanel.Show(1.0f);
        }

        // ================================================================ bucle

        void Update()
        {
            HookDirector();
            if (Current == Phase.Start) UpdateRoomStatus();
            // En el panel de inicio se ven los puntos que mide el sensor, para saber qué falta por mirar
            FallbackRoom.ShowScan = Current == Phase.Start;

            // Editor: Intro pulsa el primer botón del panel visible
            var kb = Keyboard.current;
            if (kb != null && kb.enterKey.wasPressedThisFrame)
            {
                if (Current == Phase.Start && StartPanel.Visible) FreeButton.Press();
                else if (Current == Phase.GameOver && ResultsPanel.Visible) RetryButton.Press();
            }
        }

        /// <summary>Qué falta exactamente para poder jugar: suelo, paredes o la NavMesh.</summary>
        static string MissingRoomText()
        {
            RoomModel.RealLayoutStats(out float floor, out int walls);
            string floorTxt = floor > 0.5f ? $"suelo sí ({floor:0.0} m2)" : (floor > 0f ? $"suelo pequeño ({floor:0.0} m2, mín. 0,5)" : "suelo NO");
            string wallTxt = $"paredes {walls}/3";
            string navTxt;
            if (floor <= 0.5f || walls < 3) navTxt = "rutas: esperando la sala";
            else if (RoomNavMesh.LastWalkable < 0f) navTxt = "rutas: calculando...";
            else if (RoomNavMesh.LastWalkable <= 0.1f) navTxt = $"rutas NO ({RoomNavMesh.LastWalkable:0.0} m2 caminables)";
            else navTxt = $"rutas: {RoomNavMesh.LastWalkable:0.0} m2, ajustando...";
            // Play con Link: las gafas no escanean, solo mandan al PC la sala ya guardada (si Link lo permite)
            bool link = Application.isEditor && UnityEngine.XR.XRSettings.isDeviceActive;
            string hint = floor <= 0.5f || walls < 3
                ? (link
                    ? "Play con Link: en la app Meta Horizon Link del PC › Ajustes › Beta, activa \"Spatial Data over Meta Quest Link\"\ny vuelve a dar Play. La sala tiene que estar ya escaneada en las gafas (Entorno físico › Configuración del espacio)."
                    : "Ajustes › Entorno físico › Configuración del espacio: marca suelo y 3+ paredes\nSi ya lo hiciste, revisa el permiso de datos espaciales.")
                : "La sala está, pero las rutas aún no están listas: espera unos segundos.";
            return $"Sala de Meta: {floorTxt} · {wallTxt} · {navTxt}\n{hint}";
        }

        string m_LastDimensions = "";
        float m_NextDimensions;

        /// <summary>
        /// Medidas de la sala que da el visor (se recalculan cada 0,5 s). Cada vez que cambian se escriben en el log
        /// ("[SGI] Medidas ..."), para comprobarlas con adb logcat aunque no se mire el panel.
        /// </summary>
        string Dimensions()
        {
            if (Time.unscaledTime < m_NextDimensions) return m_LastDimensions;
            m_NextDimensions = Time.unscaledTime + 0.5f;
            string text = RoomModel.DimensionsText();
            if (text != m_LastDimensions) Debug.Log("[SGI] " + text);
            m_LastDimensions = text;
            return text;
        }

        void UpdateRoomStatus()
        {
            if (m_RoomText == null) return;
            if (FallbackRoom.IsActive)
            {
                string floor = FallbackRoom.FloorMeasured ? "suelo medido" : "mira al suelo";
                string meta = MetaRoomSetup.LastMessage;
                m_RoomText.text = $"Midiendo la sala con el sensor: {floor}, {FallbackRoom.MeasuredWalls}/4 paredes, {FallbackRoom.FurnitureFound} muebles\n" +
                                  (string.IsNullOrEmpty(meta)
                                      ? "Gira despacio mirando suelo, paredes y muebles: se dibujan en verde, azul y naranja."
                                      : meta);
                m_RoomText.color = new Color(1f, 0.85f, 0.4f);
            }
            else if (RoomNavMesh.CanPlay)
            {
                int surfaces = RoomModel.Surfaces.Count, furniture = 0;
                foreach (var _ in RoomModel.Furniture()) furniture++;
                bool door = RoomModel.MainDoor() != null;
                m_RoomText.text = $"Sala Meta: {RoomModel.FloorArea:0.0} m2; {surfaces} superficies, {furniture} muebles" + (door ? " y la puerta" : " (sin puerta: portales a mano)") + "\n" + Dimensions();
                m_RoomText.color = new Color(0.45f, 1f, 0.55f);
            }
            else if (Time.time < m_BlockedUntil)
            {
                m_RoomText.text = "NO SE PUEDE EMPEZAR TODAVÍA. " + MissingRoomText() + "\n" + Dimensions();
                m_RoomText.color = new Color(1f, 0.35f, 0.3f);
            }
            else if (Time.time - m_StartTime > roomWait)
            {
                m_RoomText.text = MissingRoomText() + "\n" + Dimensions();
                m_RoomText.color = new Color(1f, 0.75f, 0.3f);
            }
        }
    }
}
