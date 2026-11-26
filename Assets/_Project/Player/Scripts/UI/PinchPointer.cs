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

        static PinchPointer s_Instance;

        /// <summary>El rayo de la mano está sobre un botón.</summary>
        public static bool IsPointing => s_Instance != null && s_Instance.m_Hovered != null;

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
            SetHover(target);

            // Pellizco con histéresis: un clic al juntar los dedos
            float pinch = r.pinchDistance;
            bool pinchNow = m_Pinching ? pinch < PinchOff : pinch < PinchOn;
            if (pinchNow && !m_Pinching && target != null) target.Press();
            m_Pinching = pinchNow;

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
