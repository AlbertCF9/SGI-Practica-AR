using System;
using System.Collections.Generic;
using SGI.Shared;
using SGI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SGI.Player
{
    /// <summary>
    /// B7a · Menú en la muñeca izquierda.
    /// Se abre mirándose la palma izquierda y se pulsa con un pellizco de la mano derecha (pulgar + índice):
    /// el botón más cercano a los dedos se ilumina y crece, y un punto marca dónde se pulsa. Con el menú fijado
    /// y lejos, también vale apuntar con el rayo de la mano (PinchPointer) y pellizcar.
    /// El botón "Fijar" lo deja flotando en el sitio para usarlo con calma.
    /// En el editor: Q (mantener) lo abre, M lo fija/suelta y se pulsa con el clic izquierdo del ratón.
    /// Todas las opciones escriben en GameSettings (contrato con A).
    /// Pestañas: Modo, Zombis, Gore, Poderes y Depurar.
    /// </summary>
    public class WristMenu : MonoBehaviour
    {
        [SerializeField] GestureDetector detector;
        [SerializeField] Material panelMaterial;
        [SerializeField] Material buttonMaterial;
        [SerializeField] float openDelay = 0.3f;
        [SerializeField] float closeDelay = 0.6f;
        [SerializeField] float followSpeed = 14f;
        [Tooltip("Separación del panel respecto a la palma izquierda (arriba, en metros).")]
        [SerializeField] float heightAbovePalm = 0.15f;
        [Tooltip("Pulsar también tocando con la punta del índice (además del pellizco). Apagado: al acercar la mano " +
                 "para pellizcar se pulsaban botones sin querer.")]
        [SerializeField] bool pokeToo = false;

        // Pellizco: mismas reglas que PinchPointer (PinchPointer.Pinched / FingersOpen)
        const float PinchReach = 0.12f;   // distancia máxima de los dedos al plano del menú (hacia el usuario)
        const float PinchBehind = 0.04f;  // los dedos pueden atravesar el panel hasta 4 cm
        const float PinchMagnet = 0.035f; // los dedos pueden quedarse hasta 3,5 cm fuera del botón
        const float PinchGrace = 0.4f;    // el botón elegido se mantiene un instante si la mano tiembla
        MenuButton m_PinchTarget;
        bool m_Pinching, m_PinchValid, m_PinchDone;
        float m_LastOpenTime = -10f, m_PinchStart;
        const float PinchArmWindow = PinchPointer.PinchArmWindow, PinchHold = PinchPointer.PinchHold;
        float m_PinchLost;
        Transform m_Cursor;

        const float Width = 0.31f;
        const float RowH = 0.03f;
        const float Pad = 0.008f;
        const int FontSize = 48;
        const float CharSize = 0.0022f;

        public bool IsOpen { get; private set; }
        public bool Pinned { get; private set; }

        /// <summary>Cierra el menú (aunque esté fijado).</summary>
        public void Close() => SetOpen(false);
        public event Action<bool> OpenChanged;

        // ---------------------------------------------------------------- modelo de páginas
        abstract class Row { public string label; }
        class ToggleRow : Row { public Func<bool> get; public Action<bool> set; }
        class CycleRow : Row { public string[] options; public Func<int> get; public Action<int> set; }
        class StepRow : Row { public Func<float> get; public Action<float> set; public float min, max, step; public Func<float, string> format; }
        class ActionRow : Row { public string button; public Action action; }
        class Page { public string name; public List<Row> rows = new List<Row>(); }

        readonly List<Page> m_Pages = new List<Page>();
        int m_PageIndex;

        Transform m_Panel, m_Content;
        Transform m_Bg;
        TextMesh m_Title;
        readonly List<MenuButton> m_Buttons = new List<MenuButton>();
        readonly List<MenuButton> m_ContentButtons = new List<MenuButton>();
        Font m_Font;
        float m_OpenTimer, m_CloseTimer, m_SincePalm;
        const float FingerKeepOpen = 1.2f; // s que el dedo cerca del panel lo mantiene abierto tras girar la palma
        bool m_Paused;

        static readonly Color[] EnergyColors =
        {
            new Color(0.2f, 0.8f, 2.5f), new Color(2.5f, 0.35f, 0.2f), new Color(1.6f, 0.3f, 2.5f),
            new Color(0.3f, 2.4f, 0.6f), new Color(2.5f, 1.8f, 0.3f),
        };
        static readonly string[] EnergyNames = { "Azul", "Roja", "Morada", "Verde", "Dorada" };

        void Reset() => detector = GetComponent<GestureDetector>();

        void Start()
        {
            m_Font = UiText.Font;
            DefinePages();
            BuildPanel();
            SetOpen(false, force: true);
        }

        // ================================================================ páginas

        GameSettings S => GameSettings.Instance;

        void DefinePages()
        {
            var modo = new Page { name = "Modo" };
            modo.rows.Add(new ToggleRow { label = "Partida en marcha",
                get = () => WaveDirector.Instance != null && WaveDirector.Instance.Running,
                set = v => { if (WaveDirector.Instance != null) WaveDirector.Instance.SetRunning(v); } });
            modo.rows.Add(new CycleRow { label = "Modo de juego", options = new[] { "Libre", "Oleadas" },
                get = () => (int)S.mode, set = v => { S.mode = (GameMode)v; Changed(); } });
            modo.rows.Add(new StepRow { label = "Duración oleada", min = 15, max = 180, step = 15,
                get = () => S.waveDuration, set = v => { S.waveDuration = v; Changed(); }, format = v => $"{v:0} s" });
            modo.rows.Add(new StepRow { label = "Descanso", min = 5, max = 30, step = 5,
                get = () => S.waveBreak, set = v => { S.waveBreak = v; Changed(); }, format = v => $"{v:0} s" });
            modo.rows.Add(new StepRow { label = "Volumen", min = 0f, max = 1f, step = 0.1f,
                get = () => S.sfxVolume, set = v => { S.sfxVolume = v; Changed(); }, format = v => $"{v * 100:0} %" });
            modo.rows.Add(new ActionRow { label = "Sala", button = "Escanear (Meta)", action = MetaRoomSetup.Request });
            modo.rows.Add(new StepRow { label = "Dificultad inicial", min = 1, max = 10, step = 1,
                get = () => S.startDifficulty, set = v => { S.startDifficulty = Mathf.RoundToInt(v); Changed(); }, format = v => $"{v:0}" });

            var zombis = new Page { name = "Zombis" };
            zombis.rows.Add(new StepRow { label = "Zombis por segundo", min = 0.1f, max = 3f, step = 0.1f,
                get = () => S.zombiesPerSecond, set = v => { S.zombiesPerSecond = v; Changed(); }, format = v => $"{v:0.0}/s" });
            zombis.rows.Add(new StepRow { label = "Portales activos", min = 1, max = 6, step = 1,
                get = () => S.activePortals, set = v => { S.activePortals = Mathf.RoundToInt(v); Changed(); }, format = v => $"{v:0}" });
            zombis.rows.Add(new ToggleRow { label = "Entran por la puerta",
                get = () => S.doorActive, set = v => { S.doorActive = v; Changed(); } });
            zombis.rows.Add(new StepRow { label = "Máximo a la vez", min = 1, max = 30, step = 1,
                get = () => S.maxZombies, set = v => { S.maxZombies = Mathf.RoundToInt(v); Changed(); }, format = v => $"{v:0}" });
            zombis.rows.Add(new CycleRow { label = "Tipos", options = TypePresetNames,
                get = TypePresetIndex, set = v => { S.allowedTypes = TypePresets[v]; Changed(); } });
            zombis.rows.Add(new ActionRow { label = "Jefe final", button = "Hacer aparecer", action = () => ZombieSpawner.SpawnBossInFront() });
            zombis.rows.Add(new StepRow { label = "Tamaño", min = 0.6f, max = 1.2f, step = 0.05f,
                get = () => S.zombieScale, set = v => { S.zombieScale = v; Changed(); }, format = v => $"{v * 100:0} %" });
            zombis.rows.Add(new StepRow { label = "Velocidad", min = 0.5f, max = 2f, step = 0.1f,
                get = () => S.zombieSpeed, set = v => { S.zombieSpeed = v; Changed(); }, format = v => $"x{v:0.0}" });
            zombis.rows.Add(new ActionRow { label = "Prueba", button = "Aparecer zombi", action = SpawnZombieInFront });
            zombis.rows.Add(new ActionRow { label = "Prueba", button = "Eliminar zombis", action = ZombieSpawner.KillAll });

            var gore = new Page { name = "Gore" };
            gore.rows.Add(new StepRow { label = "Nivel de gore", min = 0, max = 3, step = 1,
                get = () => S.goreLevel, set = v => { S.goreLevel = Mathf.RoundToInt(v); Changed(); },
                format = v => new[] { "0 Sin gore", "1 Bajo", "2 Medio", "3 Alto" }[Mathf.Clamp(Mathf.RoundToInt(v), 0, 3)] });
            gore.rows.Add(new CycleRow { label = "Color de la sangre", options = new[] { "Roja", "Verde", "Morada" },
                get = () => (int)S.bloodColor, set = v => { S.bloodColor = (BloodColor)v; Changed(); } });
            gore.rows.Add(new StepRow { label = "Límite de manchas", min = 30, max = 300, step = 30,
                get = () => S.maxDecals, set = v => { S.maxDecals = Mathf.RoundToInt(v); Changed(); }, format = v => $"{v:0}" });
            gore.rows.Add(new ActionRow { label = "Manchas", button = "Limpiar sala",
                action = () => { if (GoreSystem.Instance) GoreSystem.Instance.ClearRoom(); } });

            var poderes = new Page { name = "Poderes" };
            poderes.rows.Add(new CycleRow { label = "Color de la energía", options = EnergyNames,
                get = ClosestEnergyColor, set = v => { S.energyColor = EnergyColors[v]; Changed(); } });
            poderes.rows.Add(new ToggleRow { label = "Ayuda para apuntar",
                get = () => S.aimAssist, set = v => { S.aimAssist = v; Changed(); } });
            poderes.rows.Add(new StepRow { label = "Sensibilidad gestos", min = 0, max = 1, step = 0.1f,
                get = () => S.gestureSensitivity, set = v => { S.gestureSensitivity = v; Changed(); }, format = v => $"{v * 100:0} %" });
            poderes.rows.Add(new ToggleRow { label = "Disparo con pulgar",
                get = () => S.quickShotThumbTrigger, set = v => { S.quickShotThumbTrigger = v; Changed(); } });
            poderes.rows.Add(new ToggleRow { label = "Disparo automático",
                get = () => S.quickShotAutoFire, set = v => { S.quickShotAutoFire = v; Changed(); } });
            poderes.rows.Add(new CycleRow { label = "Carga del definitivo", options = new[] { "Tiempo", "Eliminaciones", "Mixta" },
                get = () => (int)S.ultimateChargeMode, set = v => { S.ultimateChargeMode = (UltimateChargeMode)v; Changed(); } });
            poderes.rows.Add(new ActionRow { label = "Ataque definitivo", button = "Cargar al 100 %",
                action = () => { var u = FindFirstObjectByType<UltimateAttack>(); if (u != null) u.FillCharge(); } });

            var debug = new Page { name = "Depurar" };
            debug.rows.Add(new ToggleRow { label = "Ver manos",
                get = () => S.showHandDebug, set = v => { S.showHandDebug = v; Changed(); } });
            debug.rows.Add(new ToggleRow { label = "Ver malla y planos",
                get = () => S.showSceneDebug, set = v => { S.showSceneDebug = v; Changed(); } });
            debug.rows.Add(new CycleRow { label = "Oclusión", options = new[] { "Sin oclusión", "Profundidad", "Malla", "Híbrida" },
                get = () => (int)S.occlusionMode, set = v => { S.occlusionMode = (OcclusionMode)v; Changed(); } });
            debug.rows.Add(new ToggleRow { label = "Ver rendimiento",
                get = () => S.showPerformance, set = v => { S.showPerformance = v; Changed(); } });
            debug.rows.Add(new ToggleRow { label = "Rendimiento adaptativo",
                get = () => S.adaptivePerformance, set = v => { S.adaptivePerformance = v; Changed(); } });
            debug.rows.Add(new ToggleRow { label = "Colocar portales (pellizco)",
                get = () => PortalManager.PlacementMode, set = v => PortalManager.PlacementMode = v });
            debug.rows.Add(new ActionRow { label = "Portales a mano", button = "Quitar", action = PortalManager.ClearManual });
            debug.rows.Add(new ToggleRow { label = "Pausa",
                get = () => m_Paused, set = SetPaused });
            debug.rows.Add(new ActionRow { label = "Partida", button = "Reiniciar", action = Restart });

            m_Pages.Add(modo);
            m_Pages.Add(zombis);
            m_Pages.Add(gore);
            m_Pages.Add(poderes);
            m_Pages.Add(debug);
        }

        void Changed() => S.NotifyChanged();

        int ClosestEnergyColor()
        {
            int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i < EnergyColors.Length; i++)
            {
                Color a = EnergyColors[i], b = S.energyColor;
                float d = (a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        static readonly ZombieTypes[] TypePresets =
        {
            ZombieTypes.All, ZombieTypes.Walker, ZombieTypes.Walker | ZombieTypes.Jumper,
            ZombieTypes.Walker | ZombieTypes.Crawler, ZombieTypes.Walker | ZombieTypes.Climber,
        };
        static readonly string[] TypePresetNames = { "Todos", "Caminantes", "+ Saltadores", "+ Reptantes", "+ Trepadores" };

        int TypePresetIndex()
        {
            int i = Array.IndexOf(TypePresets, S.allowedTypes);
            return i >= 0 ? i : 0;
        }

        /// <summary>Hace aparecer un zombi delante del jugador, sin meterlo dentro de una pared (para probar en las gafas).</summary>
        static void SpawnZombieInFront()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            float dist = 2.5f;
            int mask = Layers.PowerHitMask & ~(1 << Mathf.Max(0, LayerMask.NameToLayer(Layers.Zombie)));
            if (Physics.SphereCast(cam.transform.position, 0.25f, fwd, out RaycastHit hit, dist, mask, QueryTriggerInteraction.Ignore))
                dist = Mathf.Max(1.2f, hit.distance - 0.4f);
            ZombieSpawner.Spawn(cam.transform.position + fwd * dist);
        }

        void SetPaused(bool paused)
        {
            m_Paused = paused;
            ApplyTimeScale();
        }

        /// <summary>Hay algún menú de muñeca abierto (los poderes no disparan mientras tanto).</summary>
        public static bool AnyOpen { get; private set; }

        /// <summary>
        /// Los poderes están bloqueados: con el menú abierto y durante un instante después de cerrarlo, para que
        /// el pellizco que pulsa un botón (o el pulgar que sigue junto al índice) no se tome como un disparo.
        /// </summary>
        public static bool BlocksPowers => AnyOpen || Time.unscaledTime - s_ClosedAt < PowersGraceAfterClose;
        const float PowersGraceAfterClose = 0.5f;
        static float s_ClosedAt = -10f;

        // Con el menú abierto el juego se detiene: los zombis no se mueven ni atacan mientras se eligen opciones
        void ApplyTimeScale() => Time.timeScale = m_Paused || IsOpen ? 0f : 1f;

        void Restart()
        {
            SetPaused(false);
            bool wasRunning = WaveDirector.Instance != null && WaveDirector.Instance.Running;
            if (wasRunning) WaveDirector.Instance.StopGame();
            ZombieSpawner.KillAll();
            if (GoreSystem.Instance) GoreSystem.Instance.ClearRoom();
            var ph = PlayerHealth.Instance;
            if (ph != null) ph.Respawn();
            if (wasRunning) WaveDirector.Instance.StartGame();
        }

        // ================================================================ construcción

        void BuildPanel()
        {
            m_Panel = new GameObject("WristMenuPanel").transform;
            m_Panel.SetParent(transform, false);

            var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bg.name = "Background";
            Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(m_Panel, false);
            var r = bg.GetComponent<Renderer>();
            r.sharedMaterial = panelMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Bg = bg.transform;

            float top = 0f;
            // Título + botón Fijar
            var titleGo = new GameObject("Title");
            titleGo.transform.SetParent(m_Panel, false);
            m_Title = MakeText(titleGo, TextAnchor.MiddleLeft, FontSize + 4);
            m_Title.text = "AULA ZERO";
            m_Title.color = new Color(0.55f, 0.9f, 1f);
            titleGo.transform.localPosition = new Vector3(-Width / 2 + Pad, top - RowH / 2 - Pad, -0.002f);

            var pin = MenuButton.Create(m_Panel, "Pin", new Vector3(Width / 2 - Pad - 0.03f, top - RowH / 2 - Pad, -0.003f),
                new Vector2(0.06f, RowH * 0.8f), buttonMaterial, m_Font, FontSize - 6, CharSize);
            pin.getLabel = () => Pinned ? "Soltar" : "Fijar";
            pin.isSelected = () => Pinned;
            pin.onPress = () => Pinned = !Pinned;
            m_Buttons.Add(pin);
            top -= RowH + Pad;

            // Pestañas
            float tabW = (Width - Pad * (m_Pages.Count + 1)) / m_Pages.Count;
            for (int i = 0; i < m_Pages.Count; i++)
            {
                int idx = i;
                float x = -Width / 2 + Pad + tabW / 2 + i * (tabW + Pad);
                var tab = MenuButton.Create(m_Panel, "Tab_" + m_Pages[i].name, new Vector3(x, top - RowH / 2, -0.003f),
                    new Vector2(tabW, RowH * 0.85f), buttonMaterial, m_Font, FontSize - 4, CharSize);
                tab.getLabel = () => m_Pages[idx].name;
                tab.isSelected = () => m_PageIndex == idx;
                tab.onPress = () => ShowPage(idx);
                m_Buttons.Add(tab);
            }
            top -= RowH + Pad;

            m_Content = new GameObject("Content").transform;
            m_Content.SetParent(m_Panel, false);
            m_Content.localPosition = new Vector3(0f, top, 0f);
            ShowPage(0);
        }

        void ShowPage(int index)
        {
            m_PageIndex = index;
            foreach (var b in m_ContentButtons) { m_Buttons.Remove(b); }
            m_ContentButtons.Clear();
            for (int i = m_Content.childCount - 1; i >= 0; i--) Destroy(m_Content.GetChild(i).gameObject);

            var page = m_Pages[index];
            float y = 0f;
            foreach (var row in page.rows)
            {
                BuildRow(row, y - RowH / 2);
                y -= RowH + Pad * 0.5f;
            }

            // Ajustar el fondo al contenido
            float height = -(m_Content.localPosition.y + y) + Pad;
            m_Bg.localScale = new Vector3(Width, height, 1f);
            m_Bg.localPosition = new Vector3(0f, -height / 2f, 0f);
        }

        void BuildRow(Row row, float y)
        {
            var labelGo = new GameObject("Label_" + row.label);
            labelGo.transform.SetParent(m_Content, false);
            labelGo.transform.localPosition = new Vector3(-Width / 2 + Pad, y, -0.002f);
            var label = MakeText(labelGo, TextAnchor.MiddleLeft, FontSize);
            label.text = row.label;

            float ctrlW = 0.11f;
            float cx = Width / 2 - Pad - ctrlW / 2;
            var size = new Vector2(ctrlW, RowH * 0.85f);

            switch (row)
            {
                case ToggleRow t:
                {
                    var b = AddContentButton("Toggle", new Vector3(cx, y, -0.003f), size);
                    b.getLabel = () => t.get() ? "SÍ" : "NO";
                    b.isSelected = t.get;
                    b.onPress = () => t.set(!t.get());
                    break;
                }
                case CycleRow c:
                {
                    var b = AddContentButton("Cycle", new Vector3(cx, y, -0.003f), size);
                    b.getLabel = () => c.options[Mathf.Clamp(c.get(), 0, c.options.Length - 1)];
                    b.onPress = () => c.set((c.get() + 1) % c.options.Length);
                    break;
                }
                case StepRow s:
                {
                    float bw = 0.032f; // + y − más anchos: más fáciles de elegir
                    var minus = AddContentButton("Minus", new Vector3(cx - ctrlW / 2 + bw / 2, y, -0.003f), new Vector2(bw, size.y));
                    minus.getLabel = () => "−";
                    minus.onPress = () => s.set(Mathf.Clamp(Snap(s.get() - s.step, s.step), s.min, s.max));
                    var plus = AddContentButton("Plus", new Vector3(cx + ctrlW / 2 - bw / 2, y, -0.003f), new Vector2(bw, size.y));
                    plus.getLabel = () => "+";
                    plus.onPress = () => s.set(Mathf.Clamp(Snap(s.get() + s.step, s.step), s.min, s.max));

                    var valGo = new GameObject("Value");
                    valGo.transform.SetParent(m_Content, false);
                    valGo.transform.localPosition = new Vector3(cx, y, -0.002f);
                    var val = MakeText(valGo, TextAnchor.MiddleCenter, FontSize - 6);
                    var updater = valGo.AddComponent<TextBinding>();
                    updater.text = val;
                    updater.get = () => s.format(s.get());
                    break;
                }
                case ActionRow a:
                {
                    var b = AddContentButton("Action", new Vector3(cx, y, -0.003f), size);
                    b.getLabel = () => a.button;
                    b.onPress = a.action;
                    break;
                }
            }
        }

        static float Snap(float v, float step) => step > 0f ? Mathf.Round(v / step) * step : v;

        MenuButton AddContentButton(string name, Vector3 pos, Vector2 size)
        {
            var b = MenuButton.Create(m_Content, name, pos, size, buttonMaterial, m_Font, FontSize - 4, CharSize);
            m_ContentButtons.Add(b);
            m_Buttons.Add(b);
            return b;
        }

        TextMesh MakeText(GameObject go, TextAnchor anchor, int fontSize)
        {
            int ui = LayerMask.NameToLayer("UI");
            if (ui >= 0) go.layer = ui;
            var tm = go.AddComponent<TextMesh>();
            tm.font = m_Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = m_Font.material;
            tm.fontSize = fontSize;
            tm.characterSize = CharSize;
            tm.anchor = anchor;
            tm.color = Color.white;
            return tm;
        }

        // ================================================================ abrir, seguir y pulsar

        void SetOpen(bool open, bool force = false)
        {
            if (!force && open == IsOpen) return;
            IsOpen = open;
            AnyOpen = open;
            ApplyTimeScale();
            if (m_Panel != null) m_Panel.gameObject.SetActive(open);
            if (open) PlaceAtHand(snap: true);
            else
            {
                Pinned = false;
                s_ClosedAt = Time.unscaledTime;
                SetPinchTarget(null);
                m_Pinching = false;
            }
            OpenChanged?.Invoke(open);
        }

        void Update()
        {
            if (detector == null) detector = GestureDetector.Instance;
            if (detector == null || m_Panel == null) return;
            float dt = Time.unscaledDeltaTime;

            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame)
            {
                if (!IsOpen) SetOpen(true);
                Pinned = !Pinned;
            }

            // Palma izquierda abierta hacia la cara (con el puño cerrado es el escudo, no el menú)
            bool palmToFace = detector.IsPalmTowardHead(HandSide.Left) && detector.GetPose(HandSide.Left) != HandPose.Fist;
            if (!IsOpen)
            {
                m_OpenTimer = palmToFace ? m_OpenTimer + dt : 0f;
                if (m_OpenTimer >= openDelay) { SetOpen(true); m_CloseTimer = 0f; m_SincePalm = 0f; }
                return;
            }

            bool fingerNear = FingerNearPanel(out Vector3 tipInPanel, out bool hasTip);
            m_SincePalm = palmToFace ? 0f : m_SincePalm + dt;
            if (!Pinned)
            {
                // El dedo derecho cerca del panel lo mantiene abierto solo un momento tras girar la palma
                // (para terminar de pulsar). Antes lo mantenía sin límite y, con la mano derecha delante, el menú
                // se quedaba pegado aunque ya no se mirase la muñeca.
                bool finishing = fingerNear && m_SincePalm < FingerKeepOpen;
                m_CloseTimer = palmToFace || finishing ? 0f : m_CloseTimer + dt;
                if (m_CloseTimer >= closeDelay) { SetOpen(false); return; }
                if (palmToFace && !fingerNear) PlaceAtHand(snap: false);
            }

            UpdatePinch(fingerNear);
            if (pokeToo)   // tocar con el dedo pulsaba sin querer: solo pellizco deliberado (y ratón en el editor)
                foreach (var b in m_Buttons.ToArray())
                {
                    if (b == null) continue;
                    Vector3 tipLocal = hasTip ? m_Panel.InverseTransformPoint(detector.GetState(HandSide.Right).indexTip) : Vector3.zero;
                    Vector3 btnLocal = b.transform.parent == m_Panel ? Vector3.zero : m_Content.localPosition;
                    if (b.UpdateTouch(tipLocal - btnLocal, hasTip)) break; // un botón por frame
                }

            HandleMouse();
        }

        /// <summary>
        /// Pellizco directo: el botón más cercano al punto entre el pulgar y el índice queda elegido (se ilumina y
        /// crece) y al juntar los dedos se pulsa. Se elige antes de cerrar los dedos y queda fijado mientras se
        /// pellizca, porque al cerrar la mano los dedos se mueven un poco.
        /// </summary>
        void UpdatePinch(bool handNear)
        {
            var r = detector.GetState(HandSide.Right);
            if (r == null || !r.isTracked) { SetPinchTarget(null); m_Pinching = false; ShowCursor(false, Vector3.zero); return; }

            Vector3 p = (r.thumbTip + r.indexTip) * 0.5f;
            bool pinchNow = PinchPointer.Pinched(r, m_Pinching);
            if (!m_Pinching)
            {
                var best = NearestButton(p);
                if (best != null) { SetPinchTarget(best); m_PinchLost = 0f; }
                else if (m_PinchTarget != null && (m_PinchLost += Time.unscaledDeltaTime) > PinchGrace) SetPinchTarget(null);
            }
            // Pellizco deliberado (como en el menú de inicio): los dedos tienen que venir de estar abiertos y
            // quedarse juntos un instante; una mano relajada con el pulgar cerca del índice no pulsa nada.
            float now = Time.unscaledTime;
            if (PinchPointer.FingersOpen(r)) m_LastOpenTime = now;
            if (pinchNow && !m_Pinching)
            {
                m_PinchStart = now;
                m_PinchValid = now - m_LastOpenTime <= PinchArmWindow;
                m_PinchDone = false;
            }
            if (pinchNow && m_PinchValid && !m_PinchDone && now - m_PinchStart >= PinchHold && m_PinchTarget != null)
            {
                m_PinchDone = true;
                m_PinchTarget.Press();
            }
            m_Pinching = pinchNow;

            // La mano derecha está trabajando en el menú: el rayo de la mano cede
            if (handNear || m_PinchTarget != null) PinchPointer.Suppress();

            if (m_PinchTarget != null)
            {
                // Punto sobre el botón: dónde cae el pellizco (dentro del botón, aunque los dedos estén al lado)
                Vector3 local = m_PinchTarget.transform.InverseTransformPoint(p);
                Vector2 half = m_PinchTarget.size * 0.5f;
                local.x = Mathf.Clamp(local.x, -half.x, half.x);
                local.y = Mathf.Clamp(local.y, -half.y, half.y);
                local.z = -0.006f;
                ShowCursor(true, m_PinchTarget.transform.TransformPoint(local));
            }
            else ShowCursor(false, Vector3.zero);
        }

        MenuButton NearestButton(Vector3 p)
        {
            MenuButton best = null;
            float bestScore = float.MaxValue;
            foreach (var b in m_Buttons)
            {
                if (b == null || !b.isActiveAndEnabled) continue;
                Vector3 l = b.transform.InverseTransformPoint(p);
                if (l.z > PinchBehind || l.z < -PinchReach) continue;       // delante del botón (z negativa = hacia el usuario)
                float dx = Mathf.Max(0f, Mathf.Abs(l.x) - b.size.x * 0.5f);
                float dy = Mathf.Max(0f, Mathf.Abs(l.y) - b.size.y * 0.5f);
                float planar = Mathf.Sqrt(dx * dx + dy * dy);
                if (planar > PinchMagnet) continue;
                // Dentro del botón gana el más centrado; fuera, el más cercano
                float center = new Vector2(l.x / Mathf.Max(0.01f, b.size.x), l.y / Mathf.Max(0.01f, b.size.y)).magnitude * 0.01f;
                float score = planar + center + Mathf.Abs(l.z) * 0.2f;
                if (score < bestScore) { bestScore = score; best = b; }
            }
            return best;
        }

        void SetPinchTarget(MenuButton b)
        {
            if (m_PinchTarget == b) return;
            if (m_PinchTarget != null) m_PinchTarget.PinchHover = false;
            m_PinchTarget = b;
            if (b != null) b.PinchHover = true;
        }

        void ShowCursor(bool show, Vector3 pos)
        {
            if (m_Cursor == null)
            {
                if (!show) return;
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "PinchCursor";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(m_Panel, false);
                var mat = new Material(Shader.Find("Sprites/Default")) { renderQueue = 3103, color = new Color(1f, 1f, 1f, 0.9f) };
                var cr = go.GetComponent<Renderer>();
                cr.sharedMaterial = mat;
                cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_Cursor = go.transform;
            }
            m_Cursor.gameObject.SetActive(show);
            if (!show) return;
            m_Cursor.position = pos;
            float s = m_Pinching ? 0.006f : 0.01f;
            m_Cursor.localScale = Vector3.one * s;
        }

        bool FingerNearPanel(out Vector3 tipInPanel, out bool hasTip)
        {
            tipInPanel = Vector3.zero;
            var r = detector.GetState(HandSide.Right);
            hasTip = r != null && r.isTracked && detector.GetPose(HandSide.Right) != HandPose.Fist;
            if (!hasTip) return false;
            tipInPanel = m_Panel.InverseTransformPoint(r.indexTip);
            return Mathf.Abs(tipInPanel.x) < Width && tipInPanel.y < 0.05f && tipInPanel.y > -0.3f && Mathf.Abs(tipInPanel.z) < 0.12f;
        }

        void PlaceAtHand(bool snap)
        {
            var cam = Camera.main;
            var L = detector.GetState(HandSide.Left);
            if (cam == null || L == null || !L.isTracked) return;

            Vector3 target = L.palmPosition + Vector3.up * heightAbovePalm;
            Quaternion rot = Quaternion.LookRotation(target - cam.transform.position, Vector3.up);
            float k = snap ? 1f : 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime);
            m_Panel.position = Vector3.Lerp(m_Panel.position, target, k);
            m_Panel.rotation = Quaternion.Slerp(m_Panel.rotation, rot, k);
        }

        void HandleMouse()
        {
            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || cam == null || !mouse.leftButton.wasPressedThisFrame) return;
            int ui = LayerMask.NameToLayer("UI");
            int mask = ui >= 0 ? 1 << ui : ~0;
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit, 5f, mask, QueryTriggerInteraction.Collide))
            {
                var b = hit.collider.GetComponent<MenuButton>();
                if (b != null && m_Buttons.Contains(b)) b.Press(); // solo los botones de este menú
            }
        }
    }
}
