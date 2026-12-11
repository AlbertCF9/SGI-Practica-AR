using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// Pulsar botones a distancia con un pellizco, como en el menú de las gafas: de la mano derecha sale un rayo
    /// (del hombro estimado a los nudillos, que se mueven poco al pellizcar) y, si apunta a un botón del menú o
    /// de un panel, este se ilumina y se ve una línea con un punto. Juntar el índice y el pulgar lo pulsa.
    /// Convive con tocar los botones con la punta del dedo. Solo actúa sobre la capa UI.
    /// </summary>
    public class PinchPointer : MonoBehaviour
    {
        const float MaxDistance = 3f;
        const float PinchOpen = 0.09f;  // dedos abiertos: tamaño máximo del punto

        // ------------------------------------------------------------ pellizco (común con WristMenu)
        // Distancia entre las puntas del pulgar y el índice. Con el seguimiento de Quest las puntas casi nunca bajan
        // de 2 cm aunque los dedos se toquen: 3,5 cm ya es un pellizco claro.
        public const float PinchOn = 0.035f;   // "clic"
        public const float PinchOff = 0.05f;   // hay que separarlos algo más para soltar (evita dobles clics)
        // Pellizco deliberado: los dedos vienen de estar algo abiertos (no vale una mano relajada que ya tiene el
        // pulgar pegado al índice) y se mantienen juntos un instante.
        public const float PinchArmOpen = 0.045f, PinchArmWindow = 1.5f, PinchHold = 0.05f;
        // Pellizco del sistema de Meta (0–1), el mismo que usan los menús de las gafas: más fiable que la distancia.
        const float SystemOn = 0.9f, SystemOff = 0.6f, SystemOpen = 0.5f;

        /// <summary>
        /// ¿Está pellizcando? Vale el pellizco del sistema de Meta o la distancia entre las puntas (lo que llegue
        /// antes). Para soltar hay que abrir más que para cerrar, así un temblor no da dos clics.
        /// </summary>
        public static bool Pinched(HandState h, bool wasPinching)
        {
            bool dist = wasPinching ? h.pinchDistance < PinchOff : h.pinchDistance < PinchOn;
            if (h.systemPinch < 0f) return dist;
            // Con el pellizco del sistema, el sistema decide cuándo se suelta: antes también había que separar
            // los dedos más de PinchOff y, si no se abrían tanto, la pinza se quedaba "pegada" y el siguiente
            // clic no contaba. La distancia solo ayuda a empezar el pellizco.
            if (wasPinching) return h.systemPinch > SystemOff;
            return h.systemPinch >= SystemOn || dist;
        }

        /// <summary>Dedos separados: arma el siguiente pellizco.</summary>
        public static bool FingersOpen(HandState h) =>
            h.systemPinch >= 0f ? h.systemPinch < SystemOpen : h.pinchDistance > PinchArmOpen;
        // Al cerrar la pinza la mano se mueve y el rayo puede irse a otro botón (o a ninguno) justo en el clic:
        // se pulsa el botón que se apuntaba un instante antes de cerrar los dedos
        const float ClickLookBack = 0.15f;
        readonly MenuButton[] m_HoverHistory = new MenuButton[32];
        readonly float[] m_HoverTimes = new float[32];
        int m_HoverHead;

        void RecordHover(MenuButton b)
        {
            m_HoverHead = (m_HoverHead + 1) % m_HoverHistory.Length;
            m_HoverHistory[m_HoverHead] = b;
            m_HoverTimes[m_HoverHead] = Time.unscaledTime;
        }

        /// <summary>El botón apuntado hace ClickLookBack segundos (o el más reciente que haya).</summary>
        MenuButton StableHover(MenuButton current)
        {
            float t = Time.unscaledTime - ClickLookBack;
            for (int k = 0; k < m_HoverHistory.Length; k++)
            {
                int i = (m_HoverHead - k + m_HoverHistory.Length) % m_HoverHistory.Length;
                if (m_HoverTimes[i] <= t)
                {
                    var b = m_HoverHistory[i];
                    return b != null && b.isActiveAndEnabled ? b : current;
                }
            }
            return current;
        }
        const float HoverGrace = 0.25f; // el botón sigue apuntado un instante aunque el rayo tiemble
        const float RayRadius = 0.02f;  // rayo "gordo": más fácil acertar a botones pequeños
        // Paneles de inicio/resultados (solo dos opciones): se elige la opción más cercana al rayo de la mano aunque
        // no la toque, así un pellizco hacia una opción la elige aunque el rayo pase por el hueco o el borde.
        // Sin selección por la mirada (en las gafas elegía opciones sin querer). 20° cubre las dos opciones del panel.
        const float SnapHandAngle = 20f;
        float m_LastOpenTime = -10f, m_PinchStart;
        bool m_PinchValid, m_PinchDone;
        MenuButton m_PinchTarget;

        static PinchPointer s_Instance;

        /// <summary>El rayo de la mano está sobre un botón.</summary>
        public static bool IsPointing => s_Instance != null && s_Instance.m_Hovered != null;

        static int s_SuppressFrame = -10;
        /// <summary>
        /// El menú de la muñeca tiene la mano derecha cerca y gestiona él el pellizco: el rayo no se dibuja ni pulsa
        /// (si no, un pellizco pulsaría dos botones). Hay que llamarlo cada frame.
        /// </summary>
        public static void Suppress() => s_SuppressFrame = Time.frameCount;

        LineRenderer m_Line;
        Transform m_Dot;
        MenuButton m_Hovered;
        bool m_Pinching;
        int m_UiMask;
        Vector3 m_SmoothDir;
        float m_LostTime;
        Vector3 m_LastHit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (s_Instance != null) return;
            var go = new GameObject("PinchPointer");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<PinchPointer>();
        }

        void Awake()
        {
            int ui = LayerMask.NameToLayer("UI");
            m_UiMask = ui >= 0 ? 1 << ui : 0;

            // Sprites/Default siempre va incluido en la build (no lo quita el stripping) y es transparente
            var mat = new Material(Shader.Find("Sprites/Default"));
            mat.renderQueue = 3103; // por encima de los paneles y los textos
            mat.color = new Color(0.7f, 0.9f, 1f, 0.6f);

            m_Line = gameObject.AddComponent<LineRenderer>();
            m_Line.sharedMaterial = mat;
            m_Line.positionCount = 2;
            m_Line.startWidth = 0.004f;
            m_Line.endWidth = 0.0015f;
            m_Line.useWorldSpace = true;
            m_Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Line.enabled = false;

            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "PointerDot";
            Destroy(dot.GetComponent<Collider>());
            dot.transform.SetParent(transform, false);
            dot.transform.localScale = Vector3.one * 0.012f;
            var dr = dot.GetComponent<Renderer>();
            dr.sharedMaterial = mat;
            dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Dot = dot.transform;
            m_Dot.gameObject.SetActive(false);
        }

        void Update()
        {
            var det = GestureDetector.Instance;
            var cam = Camera.main;
            var r = det != null ? det.GetState(HandSide.Right) : null;
            if (r == null || !r.isTracked || cam == null || m_UiMask == 0) { SetHover(null); Hide(); m_Pinching = false; return; }
            if (Time.frameCount - s_SuppressFrame <= 1)
            {
                // Se sigue el estado del pellizco: al dejar de ceder no debe contar como un clic nuevo
                m_Pinching = Pinched(r, m_Pinching);
                m_PinchValid = false;
                SetHover(null); Hide();
                return;
            }

            // Hombro derecho aproximado: un poco por debajo y a la derecha de la cabeza (solo con el giro horizontal)
            Transform head = cam.transform;
            Vector3 flatFwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
            Quaternion yaw = Quaternion.LookRotation(flatFwd.normalized, Vector3.up);
            Vector3 shoulder = head.position + yaw * new Vector3(0.17f, -0.17f, -0.03f);
            Vector3 origin = r.indexKnuckle;
            Vector3 dir = (origin - shoulder).normalized;
            m_SmoothDir = m_SmoothDir == Vector3.zero ? dir : Vector3.Slerp(m_SmoothDir, dir, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));

            MenuButton target = null;
            Vector3 hitPoint = Vector3.zero;
            if (Physics.SphereCast(origin, RayRadius, m_SmoothDir, out RaycastHit hit, MaxDistance, m_UiMask, QueryTriggerInteraction.Collide))
            {
                target = hit.collider.GetComponent<MenuButton>();
                hitPoint = hit.point;
                // Con el dedo pegado al panel manda el toque directo (si los paneles lo admiten): el rayo no hace falta
                if (target != null && hit.distance < 0.05f && PokePanel.PokeEnabled) target = null;
            }
            // Mientras se pellizca el botón queda fijado (al cerrar los dedos la mano se mueve un poco), y si el
            // rayo se sale un instante del botón, se mantiene
            float pinch = r.pinchDistance;
            if (m_Pinching && m_Hovered != null && m_Hovered.isActiveAndEnabled)
            {
                target = m_Hovered;
                hitPoint = m_LastHit;
            }
            else if (target != null) { m_LostTime = 0f; m_LastHit = hitPoint; }
            else if (m_Hovered != null && m_Hovered.isActiveAndEnabled && m_LostTime < HoverGrace)
            {
                m_LostTime += Time.unscaledDeltaTime;
                target = m_Hovered;
                hitPoint = m_LastHit;
            }

            // Paneles de inicio y resultados: aunque el rayo no dé justo en el botón, se elige el más cercano
            // a donde apunta la mano (o a donde mira el jugador). Así basta con pellizcar hacia el botón.
            if (target == null && PokePanel.VisiblePanels.Count > 0)
            {
                target = SnapTarget(origin, m_SmoothDir, cam.transform, out hitPoint);
                if (target != null) { m_LostTime = 0f; m_LastHit = hitPoint; }
            }
            SetHover(target);

            // Pellizco deliberado: los dedos tienen que venir de estar abiertos (no vale una mano relajada que ya
            // tiene el pulgar cerca del índice) y quedarse juntos un instante. El clic va al botón de justo antes de
            // cerrarlos.
            float now = Time.unscaledTime;
            if (FingersOpen(r)) m_LastOpenTime = now;
            bool pinchNow = Pinched(r, m_Pinching);
            if (pinchNow && !m_Pinching)
            {
                m_PinchStart = now;
                m_PinchValid = now - m_LastOpenTime <= PinchArmWindow;
                m_PinchDone = false;
                m_PinchTarget = StableHover(target);
            }
            if (pinchNow && m_PinchValid && !m_PinchDone && now - m_PinchStart >= PinchHold)
            {
                m_PinchDone = true;
                var click = m_PinchTarget != null && m_PinchTarget.isActiveAndEnabled ? m_PinchTarget : target;
                if (click != null)
                {
                    if (click != target) { SetHover(click); target = click; hitPoint = click.transform.position; m_LastHit = hitPoint; }
                    click.Press();
                }
            }
            else if (!pinchNow) RecordHover(target);
            m_Pinching = pinchNow;

            if (target != null)
            {
                m_Line.enabled = true;
                m_Line.SetPosition(0, origin);
                m_Line.SetPosition(1, hitPoint);
                m_Dot.gameObject.SetActive(true);
                m_Dot.position = hitPoint - m_SmoothDir * 0.003f;
                // El punto se encoge al cerrar la pinza: se ve cuánto falta para el clic
                float k = Mathf.InverseLerp(PinchOn, PinchOpen, pinch);
                m_Dot.localScale = Vector3.one * (m_Pinching ? 0.007f : Mathf.Lerp(0.009f, 0.02f, k));
            }
            else Hide();
        }

        /// <summary>
        /// El botón de un panel visible más cercano (en ángulo) al rayo de la mano. null si ninguno está a menos
        /// del ángulo máximo.
        /// </summary>
        static MenuButton SnapTarget(Vector3 origin, Vector3 dir, Transform head, out Vector3 point) =>
            Closest(origin, dir, SnapHandAngle, out point);

        static MenuButton Closest(Vector3 origin, Vector3 dir, float maxAngle, out Vector3 point)
        {
            MenuButton best = null;
            float bestAngle = maxAngle;
            point = Vector3.zero;
            var panels = PokePanel.VisiblePanels;
            for (int i = 0; i < panels.Count; i++)
            {
                var buttons = panels[i].Buttons;
                for (int j = 0; j < buttons.Count; j++)
                {
                    var b = buttons[j];
                    if (b == null || !b.isActiveAndEnabled) continue;
                    Vector3 pos = b.transform.position;
                    float a = Vector3.Angle(dir, pos - origin);
                    if (a <= bestAngle) { bestAngle = a; best = b; point = pos; }
                }
            }
            return best;
        }

        void SetHover(MenuButton b)
        {
            if (m_Hovered == b) return;
            if (m_Hovered != null) m_Hovered.RayHover = false;
            m_Hovered = b;
            if (m_Hovered != null) m_Hovered.RayHover = true;
        }

        void Hide()
        {
            if (m_Line != null) m_Line.enabled = false;
            if (m_Dot != null) m_Dot.gameObject.SetActive(false);
        }
    }
}
