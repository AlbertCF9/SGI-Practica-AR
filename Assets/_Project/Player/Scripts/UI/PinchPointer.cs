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
        const float PinchOn = 0.025f;   // m entre el pulgar y el índice para "clic"
        const float PinchOff = 0.045f;  // hay que separarlos más para soltar (evita dobles clics)
        const float HoverGrace = 0.25f; // el botón sigue apuntado un instante aunque el rayo tiemble
        const float RayRadius = 0.02f;  // rayo "gordo": más fácil acertar a botones pequeños
        const float SnapHandAngle = 30f; // en los paneles de inicio/resultados, el pellizco elige el botón más cercano
        const float SnapGazeAngle = 22f; //   al rayo de la mano o, si no, a la mirada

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
        bool m_LeftPinching;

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
                m_Pinching = m_Pinching ? r.pinchDistance < PinchOff : r.pinchDistance < PinchOn;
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
                // Con el dedo pegado al panel manda el toque directo: el rayo no hace falta
                if (target != null && hit.distance < 0.05f) target = null;
            }
            // Mientras se pellizca el botón queda fijado (al cerrar los dedos la mano se mueve un poco), y si el
            // rayo se sale un instante del botón, se mantiene
            if (target != null) { m_LostTime = 0f; m_LastHit = hitPoint; }
            else if (m_Hovered != null && m_Hovered.isActiveAndEnabled && (m_Pinching || m_LostTime < HoverGrace))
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

            // Pellizco con histéresis: un clic al juntar los dedos
            float pinch = r.pinchDistance;
            bool pinchNow = m_Pinching ? pinch < PinchOff : pinch < PinchOn;
            if (pinchNow && !m_Pinching && target != null) target.Press();
            m_Pinching = pinchNow;

            UpdateLeftHandPinch(det, cam.transform, yaw);

            if (target != null)
            {
                m_Line.enabled = true;
                m_Line.SetPosition(0, origin);
                m_Line.SetPosition(1, hitPoint);
                m_Dot.gameObject.SetActive(true);
                m_Dot.position = hitPoint - m_SmoothDir * 0.003f;
                m_Dot.localScale = Vector3.one * (m_Pinching ? 0.008f : 0.012f);
            }
            else Hide();
        }

        /// <summary>
        /// El botón de un panel visible más cercano (en ángulo) al rayo de la mano; si la mano apunta lejos,
        /// el más cercano a la mirada. null si ninguno está a menos del ángulo máximo.
        /// </summary>
        static MenuButton SnapTarget(Vector3 origin, Vector3 dir, Transform head, out Vector3 point)
        {
            MenuButton best = null;
            float bestScore = float.MaxValue;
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
                    float hand = Vector3.Angle(dir, pos - origin);
                    float gaze = Vector3.Angle(head.forward, pos - head.position);
                    float score = hand <= SnapHandAngle ? hand : (gaze <= SnapGazeAngle ? 100f + gaze : float.MaxValue);
                    if (score < bestScore) { bestScore = score; best = b; point = pos; }
                }
            }
            return best;
        }

        /// <summary>También se puede pellizcar con la mano izquierda para los paneles de inicio y resultados.</summary>
        void UpdateLeftHandPinch(GestureDetector det, Transform head, Quaternion yaw)
        {
            var l = det.GetState(HandSide.Left);
            if (l == null || !l.isTracked || PokePanel.VisiblePanels.Count == 0) { m_LeftPinching = false; return; }

            float pinch = l.pinchDistance;
            bool now = m_LeftPinching ? pinch < PinchOff : pinch < PinchOn;
            if (now && !m_LeftPinching)
            {
                Vector3 shoulder = head.position + yaw * new Vector3(-0.17f, -0.17f, -0.03f);
                Vector3 origin = l.indexKnuckle;
                var t = SnapTarget(origin, (origin - shoulder).normalized, head, out _);
                if (t != null) t.Press();
            }
            m_LeftPinching = now;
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
