using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B4 · Escudo de energía.
    /// Gesto: cruzar los brazos delante del pecho con las palmas hacia fuera (la mano izquierda queda
    /// a la derecha de la derecha). Mientras se mantiene, aparece una barrera curva delante del jugador
    /// que bloquea los ataques que vienen de delante. Dura unos segundos y luego necesita recargarse.
    /// Se engancha a PlayerHealth.DamageFilter (no hace falta tocar a los zombis).
    /// </summary>
    public class EnergyShield : MonoBehaviour
    {
        [SerializeField] GestureDetector detector;
        [SerializeField] Material shieldMaterial;

        [Header("Gesto")]
        [Tooltip("Distancia máxima entre las palmas (m).")]
        [SerializeField] float maxHandsDistance = 0.4f;
        [Tooltip("Las manos deben estar al menos a esta distancia delante de la cabeza (m).")]
        [SerializeField] float minForward = 0.12f;
        [SerializeField] float palmsOutDot = 0.0f;
        [SerializeField] float confirmTime = 0.15f;

        [Header("Duración")]
        [SerializeField] float maxDuration = 4f;
        [SerializeField] float cooldown = 5f;
        [Tooltip("Fracción del daño que se bloquea si el golpe viene de delante.")]
        [SerializeField, Range(0f, 1f)] float blockFraction = 1f;
        [Tooltip("Ángulo del cono que protege (grados desde la vista).")]
        [SerializeField] float coverAngle = 75f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        PlayerHealth m_Health;
        Transform m_Visual;
        Renderer m_Renderer;
        MaterialPropertyBlock m_Mpb;
        float m_PoseTime, m_ActiveTime, m_Cooldown, m_HitFlash, m_Appear;

        public bool IsActive { get; private set; }
        /// <summary>0..1: tiempo de escudo que queda (1 = lleno) o recarga.</summary>
        public float Energy => IsActive ? 1f - m_ActiveTime / maxDuration : (m_Cooldown > 0f ? 1f - m_Cooldown / cooldown : 1f);
        public bool Ready => !IsActive && m_Cooldown <= 0f;
        public int BlockedHits { get; private set; }

        void Reset() => detector = GetComponent<GestureDetector>();

        void Awake()
        {
            m_Mpb = new MaterialPropertyBlock();
            // Arco curvo delante del jugador con una rejilla hexagonal de energía
            var go = new GameObject("EnergyShield");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = FxTextures.ShieldMesh();
            m_Visual = go.transform;
            m_Renderer = go.AddComponent<MeshRenderer>();
            m_Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (shieldMaterial) m_Renderer.sharedMaterial = shieldMaterial;
            m_Mpb.SetTexture("_BaseMap", FxTextures.Hex);
            int layer = Layers.Index(Layers.Power);
            if (layer >= 0) go.layer = layer;
            go.SetActive(false);
        }

        void OnEnable() => Hook();

        void OnDisable()
        {
            if (m_Health != null && m_Health.DamageFilter == Filter) m_Health.DamageFilter = null;
        }

        void Hook()
        {
            if (m_Health == null) m_Health = PlayerHealth.Instance;
            if (m_Health != null && m_Health.DamageFilter == null) m_Health.DamageFilter = Filter;
        }

        DamageInfo Filter(DamageInfo info)
        {
            if (!IsActive || PlayerRef.Head == null) return info;
            // ¿El golpe viene de delante? (dirección del golpe apunta hacia el jugador)
            Vector3 fromAttacker = -info.direction;
            Vector3 fwd = Vector3.ProjectOnPlane(PlayerRef.Head.forward, Vector3.up).normalized;
            Vector3 flat = Vector3.ProjectOnPlane(fromAttacker, Vector3.up).normalized;
            if (flat.sqrMagnitude > 0.01f && Vector3.Angle(fwd, flat) > coverAngle) return info;

            info.amount *= 1f - blockFraction;
            BlockedHits++;
            m_HitFlash = 1f;
            ProceduralSfx.Play(ProceduralSfx.Impact, m_Visual.position, 0.5f);
            ProceduralSfx.Play(ProceduralSfx.Ding, m_Visual.position, 0.4f, 0.7f); // "clang" metálico
            // Aviso claro de que el escudo ha parado el golpe, entre el jugador y el atacante
            var hud = GameHud.Instance;
            if (hud != null)
                hud.ShowPopup(PlayerRef.Head.position + fwd * 0.7f + Vector3.up * 0.05f, "¡BLOQUEADO!", new Color(0.5f, 0.95f, 1f), 1.3f);
            return info;
        }

        void Update()
        {
            if (detector == null) detector = GestureDetector.Instance;
            if (m_Health == null || m_Health.DamageFilter == null) Hook();
            var cam = Camera.main;
            if (detector == null || cam == null) return;
            float dt = Time.deltaTime;

            bool pose = GameFlow.PowersEnabled && IsShieldPose(detector.GetState(HandSide.Left), detector.GetState(HandSide.Right), cam.transform);
            m_PoseTime = pose ? m_PoseTime + dt : 0f;
            if (m_Cooldown > 0f) m_Cooldown -= dt;

            if (!IsActive)
            {
                if (m_PoseTime >= confirmTime && m_Cooldown <= 0f) Activate();
            }
            else
            {
                m_ActiveTime += dt;
                if (!pose || m_ActiveTime >= maxDuration) Deactivate();
            }

            UpdateVisual(cam.transform, dt);
        }

        bool IsShieldPose(HandState L, HandState R, Transform head)
        {
            if (L == null || R == null || !L.isTracked || !R.isTracked) return false;
            // Puños cerrados y brazos cruzados delante del pecho (como un boxeador que se cubre).
            // En el editor también vale con las manos abiertas (el simulador cruza los brazos con la tecla G).
            bool fists = detector.GetPose(HandSide.Left) == HandPose.Fist && detector.GetPose(HandSide.Right) == HandPose.Fist;
            if (!fists && !Application.isEditor) return false;

            Vector3 l = head.InverseTransformPoint(L.palmPosition);
            Vector3 r = head.InverseTransformPoint(R.palmPosition);
            // Más permisivo que en el editor: en las gafas cuesta cruzar los brazos con las palmas bien hacia fuera.
            // Vale con cruzar las muñecas (o casi: hasta 2 cm sin cruzar) por delante del pecho.
            Vector3 lw = head.InverseTransformPoint(L.wristPosition);
            Vector3 rw = head.InverseTransformPoint(R.wristPosition);
            bool crossed = l.x > r.x - 0.02f || lw.x > rw.x;            // brazos cruzados
            bool inFront = l.z > minForward * 0.7f && r.z > minForward * 0.7f;
            bool close = Vector3.Distance(L.palmPosition, R.palmPosition) < Mathf.Max(maxHandsDistance, 0.5f);
            float sens = GameSettings.Instance.gestureSensitivity;
            float dotMin = Mathf.Min(palmsOutDot, -0.25f) - sens * 0.3f;
            bool palmsOut = fists || (Vector3.Dot(L.palmNormal, head.forward) > dotMin && Vector3.Dot(R.palmNormal, head.forward) > dotMin);
            return crossed && inFront && close && palmsOut;
        }

        void Activate()
        {
            IsActive = true;
            m_ActiveTime = 0f;
            m_Appear = 0f;
            m_Visual.gameObject.SetActive(true);
            m_HitFlash = 1f; // destello al aparecer: que se note que el escudo está puesto
            var hud = GameHud.Instance;
            var cam = Camera.main;
            if (hud != null && cam != null)
            {
                Vector3 f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                hud.ShowPopup(cam.transform.position + f * 0.8f + Vector3.up * 0.15f, "ESCUDO", new Color(0.5f, 0.95f, 1f), 1.2f);
            }
            ProceduralSfx.Play(ProceduralSfx.Respawn, m_Visual.position, 0.45f);
            ProceduralSfx.Play(ProceduralSfx.Hum, m_Visual.position, 0.25f, 1.6f);
        }

        void Deactivate()
        {
            IsActive = false;
            // La recarga es proporcional a lo que se ha usado (mínimo 1 s).
            m_Cooldown = Mathf.Max(1f, cooldown * Mathf.Clamp01(m_ActiveTime / maxDuration));
            m_PoseTime = 0f;
        }

        void UpdateVisual(Transform head, float dt)
        {
            m_Appear = Mathf.MoveTowards(m_Appear, IsActive ? 1f : 0f, dt * 6f);
            m_HitFlash = Mathf.MoveTowards(m_HitFlash, 0f, dt * 4f);
            bool show = m_Appear > 0.01f;
            m_Visual.gameObject.SetActive(show);
            if (!show) return;

            // Arco centrado en la cabeza, a la altura del pecho, que se despliega de los lados al centro
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = head.forward;
            m_Visual.position = head.position - Vector3.up * 0.3f;
            m_Visual.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            float pulse = 1f + Mathf.Sin(Time.time * 10f) * 0.015f + m_HitFlash * 0.05f;
            m_Visual.localScale = new Vector3(m_Appear, Mathf.Lerp(0.2f, 1f, m_Appear), 1f) * pulse;

            Color c = GameSettings.Instance.energyColor;
            float fade = IsActive && m_ActiveTime > maxDuration - 1f ? 0.5f + 0.5f * Mathf.Sin(Time.time * 25f) : 1f; // parpadea al final
            // Más visible en las gafas (sobre el passthrough lo tenue no se ve), con un brillo que respira
            float breath = 0.06f * Mathf.Sin(Time.time * 4f);
            float alpha = (0.4f + breath + m_HitFlash * 0.6f) * m_Appear * fade;
            m_Mpb.SetColor(BaseColor, new Color(c.r, c.g, c.b, alpha));
            m_Renderer.SetPropertyBlock(m_Mpb);
        }
    }
}
